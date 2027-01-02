using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Shortcuts;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Shortcuts;
using AllInFavorish.Local.Shortcuts;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Shortcuts;

/// <summary>Shortcuts on a real DynamoDB Local. Each test invents its own people, so that none sees another's choices.</summary>
public sealed class ShortcutTests(LocalServer server)
{
    private readonly Caller _host = Invent("Alex");
    private readonly Caller _kim = Invent("Kim");
    private readonly Caller _lee = Invent("Lee");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ShortcutStore Store => server.Services.GetRequiredService<ShortcutStore>();

    [Fact]
    public async Task OnlyTheOwnChoice_PutsSomebodyIntoGuysOrGirls()
    {
        var group = await CreateGroupAsync();
        await Store.SaveChoiceAsync(_kim, ShortcutChoice.Guys, Token);
        await Store.SaveChoiceAsync(_lee, ShortcutChoice.Girls, Token);

        var shortcuts = await FindAsync(_host, group);

        Assert.Equal(["Kim"], Names(shortcuts, shortcuts.Guys));
        Assert.Equal(["Lee"], Names(shortcuts, shortcuts.Girls));
        Assert.Equal(["Alex", "Kim", "Lee"], shortcuts.Members.Select(member => member.DisplayName));
        Assert.Equal(ShortcutChoice.None, await Store.ReadChoiceAsync(_host, Token));
    }

    [Fact]
    public async Task Choice_CanBeCorrectedAndTakenBackWithoutTouchingOtherSettings()
    {
        var group = await CreateGroupAsync();
        var friends = server.Services.GetRequiredService<FriendStore>();
        await friends.SaveSettingsAsync(_kim, new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: true), Token);
        await Store.SaveChoiceAsync(_kim, ShortcutChoice.Girls, Token);
        await Store.SaveChoiceAsync(_kim, ShortcutChoice.Guys, Token);
        var corrected = await FindAsync(_host, group);
        Assert.Single(corrected.Guys);
        Assert.Empty(corrected.Girls);

        await Store.SaveChoiceAsync(_kim, ShortcutChoice.None, Token);

        Assert.Empty((await FindAsync(_host, group)).Guys);
        Assert.False((await friends.ReadSettingsAsync(_kim, Token)).ShowInFriendsLists);
        var kept = await server.Database.GetItemAsync(server.Table, TableKeys.Settings(_kim.AccountId), Token);
        Assert.DoesNotContain("shortcut", kept.Item.Keys);
    }

    [Fact]
    public async Task OwnShortcuts_CanShareAPersonAndBeRenamedAndDeleted()
    {
        var group = await CreateGroupAsync();
        var members = (await FindAsync(_host, group)).Members;
        var (alex, kim, lee) = (members[0].MembershipId, members[1].MembershipId, members[2].MembershipId);
        var (comedy, games) = (Guid.NewGuid(), Guid.NewGuid());
        await SaveAsync(_host, group, comedy, "Comedy Crew", alex, kim);
        await SaveAsync(_host, group, games, "Board games", kim, lee);

        // A lost answer makes the phone send the same again.
        await SaveAsync(_host, group, comedy, "Stand-up", alex, kim);
        await SaveAsync(_host, group, comedy, "Stand-up", alex, kim);

        var shortcuts = await FindAsync(_host, group);
        Assert.Equal(["Board games", "Stand-up"], shortcuts.Custom.Select(shortcut => shortcut.Name));
        Assert.Equal(["Kim", "Lee"], Names(shortcuts, shortcuts.Custom[0].MembershipIds));
        Assert.Equal(["Alex", "Kim"], Names(shortcuts, shortcuts.Custom[1].MembershipIds));

        await Store.DeleteAsync(_host, group, comedy, Token);
        await Store.DeleteAsync(_host, group, comedy, Token);
        Assert.Equal(games, Assert.Single((await FindAsync(_host, group)).Custom).ShortcutId);
    }

    [Fact]
    public async Task OwnShortcuts_AreInvisibleToOthersAndInOtherGroups()
    {
        var group = await CreateGroupAsync();
        var other = await CreateGroupAsync();
        var id = Guid.NewGuid();
        await SaveAsync(_host, group, id, "Surprise party", (await FindAsync(_host, group)).Members[2].MembershipId);

        // Somebody who guesses the identifier changes only their own shortcuts.
        await Store.DeleteAsync(_kim, group, id, Token);

        Assert.Empty((await FindAsync(_kim, group)).Custom);
        Assert.Empty((await FindAsync(_host, other)).Custom);
        Assert.Single((await FindAsync(_host, group)).Custom);
    }

    [Fact]
    public async Task SomebodyWhoLeaves_IsInNoShortcutAndDoesNotComeBackIntoOne()
    {
        var group = await CreateGroupAsync();
        await Store.SaveChoiceAsync(_kim, ShortcutChoice.Guys, Token);
        var before = await FindAsync(_host, group);
        var kim = before.Members[1].MembershipId;
        await SaveAsync(_host, group, Guid.NewGuid(), "Board games", kim, before.Members[2].MembershipId);
        await SaveAsync(_kim, group, Guid.NewGuid(), "Kim's own", kim);

        await PutMemberAsync(group, _kim, "removed");

        var after = await FindAsync(_host, group);
        Assert.Empty(after.Guys);
        Assert.Equal(["Lee"], Names(after, Assert.Single(after.Custom).MembershipIds));
        Assert.Null(await Store.FindAsync(_kim, group, Token));
        Assert.Equal(
            SaveShortcutResult.MembersChanged,
            await Store.SaveAsync(_host, group, Guid.NewGuid(), "Late", new HashSet<Guid> { kim }, Token));

        await PutMemberAsync(group, _kim, "active");

        var returned = await FindAsync(_host, group);
        Assert.Single(returned.Guys);
        Assert.Equal(["Lee"], Names(returned, Assert.Single(returned.Custom).MembershipIds));
        Assert.Empty((await FindAsync(_kim, group)).Custom);
    }

    // The phone's client against the real server. No other test looks at Dee's (u12) choice.
    [Fact]
    public async Task EveryCall_ReachesTheServer()
    {
        using var http = server.As("u12");
        var client = new ShortcutClient(http);
        using var created = await http.PostAsJsonAsync(new Uri("/v1/groups", UriKind.Relative), new CreateGroupRequest(Guid.NewGuid(), "Dee's group"), Token);
        var group = (await created.Content.ReadFromJsonAsync<GroupDetails>(Token))!;
        var dee = group.Members[0].MembershipId;
        var id = Guid.NewGuid();

        Assert.Equal(ShortcutChoice.None, await client.ReadChoiceAsync(Token));
        await client.SaveChoiceAsync(ShortcutChoice.Girls, Token);
        Assert.Equal(ShortcutChoice.Girls, await client.ReadChoiceAsync(Token));
        Assert.True(await client.SaveAsync(group.GroupId, id, new SaveShortcutRequest(" Only me ", [dee, dee]), Token));
        Assert.False(await client.SaveAsync(group.GroupId, id, new SaveShortcutRequest("Stranger", [Guid.NewGuid()]), Token));
        Assert.False(await client.SaveAsync(LocalServer.WeekendCrew, id, new SaveShortcutRequest("Elsewhere", [dee]), Token));

        var shortcuts = (await client.FindAsync(group.GroupId, Token))!;
        Assert.Equal([dee], shortcuts.Girls);
        var own = Assert.Single(shortcuts.Custom);
        Assert.Equal((id, "Only me"), (own.ShortcutId, own.Name));
        Assert.Equal([dee], own.MembershipIds);

        await client.DeleteAsync(group.GroupId, id, Token);
        Assert.Empty((await client.FindAsync(group.GroupId, Token))!.Custom);
        await client.SaveChoiceAsync(ShortcutChoice.None, Token);
        Assert.Null(await client.FindAsync(Guid.NewGuid(), Token));
    }

    // Robin (u10) is in no demo group.
    [Fact]
    public async Task GuessedGroup_LooksLikeOneThatDoesNotExist()
    {
        using var robin = server.As("u10");

        using var guessed = await robin.GetAsync(Address(LocalServer.WeekendCrew), Token);
        using var missing = await robin.GetAsync(Address(Guid.NewGuid()), Token);

        Assert.Equal(HttpStatusCode.NotFound, guessed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("""{"name":" ","membershipIds":["6dc6a54e-dd5e-4d26-dbc2-59a924d85308"]}""")]
    [InlineData("""{"name":"Nobody","membershipIds":[]}""")]
    [InlineData("{}")]
    public async Task IncompleteShortcut_IsRefused(string body)
    {
        using var taylor = server.As("u07");
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await taylor.PutAsync(new Uri($"{Address(LocalServer.WeekendCrew)}/{Guid.NewGuid()}", UriKind.Relative), content, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"choice":"men"}""")]
    [InlineData("""{"choice":7}""")]
    public async Task UnknownChoice_IsRefused(string body)
    {
        using var taylor = server.As("u07");
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await taylor.PutAsync(new Uri("/v1/settings/shortcut", UriKind.Relative), content, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WithoutSignIn_NothingIsShown()
    {
        using var nobody = server.CreateClient();

        using var shortcuts = await nobody.GetAsync(Address(LocalServer.WeekendCrew), Token);
        using var choice = await nobody.GetAsync(new Uri("/v1/settings/shortcut", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, shortcuts.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, choice.StatusCode);
    }

    private static Caller Invent(string name) => new($"test-{Guid.NewGuid():N}", name);

    private static Uri Address(Guid groupId) => new($"/v1/groups/{groupId}/shortcuts", UriKind.Relative);

    private static IEnumerable<string> Names(GroupShortcuts shortcuts, IReadOnlyList<Guid> people) =>
        shortcuts.Members.Where(member => people.Contains(member.MembershipId)).Select(member => member.DisplayName);

    private async Task<GroupShortcuts> FindAsync(Caller caller, Guid group) => (await Store.FindAsync(caller, group, Token))!;

    private async Task SaveAsync(Caller caller, Guid group, Guid id, string name, params Guid[] people) =>
        Assert.Equal(SaveShortcutResult.Saved, await Store.SaveAsync(caller, group, id, name, people.ToHashSet(), Token));

    private async Task<Guid> CreateGroupAsync()
    {
        var result = await server.Services.GetRequiredService<GroupStore>().CreateAsync(_host, Guid.NewGuid(), "Hikers", Token);
        var group = Assert.IsType<CreateGroupResult.Created>(result).Group.GroupId;
        await PutMemberAsync(group, _kim, "active");
        await PutMemberAsync(group, _lee, "active");
        return group;
    }

    // Invitations and removals don't exist yet, so this writes what they will write. Each call is a new stay in the group.
    private async Task PutMemberAsync(Guid groupId, Caller person, string status)
    {
        var member = TableKeys.Member(groupId, person.AccountId);
        member["accountId"] = new(person.AccountId);
        member["membershipId"] = new(Guid.NewGuid().ToString());
        member["displayName"] = new(person.DisplayName);
        member["role"] = new(nameof(GroupRole.Member));
        member["status"] = new(status);
        await server.Database.PutItemAsync(server.Table, member, Token);
    }
}
