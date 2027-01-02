using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Partners;
using AllInFavorish.Api.Shortcuts;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Partners;
using AllInFavorish.Contracts.Shortcuts;
using AllInFavorish.Local.Partners;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Partners;

/// <summary>Couples on a real DynamoDB Local. Each test invents its own people, so that none sees another's choices.</summary>
public sealed class PartnerTests(LocalServer server)
{
    private readonly Caller _alex = Invent("Alex");
    private readonly Caller _kaleigh = Invent("Kaleigh");
    private readonly Caller _max = Invent("Max");
    private readonly Caller _tom = Invent("Tom");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PartnerStore Store => server.Services.GetRequiredService<PartnerStore>();

    private GroupStore Groups => server.Services.GetRequiredService<GroupStore>();

    [Fact]
    public async Task Question_ShowsNobodyAsACoupleAndOnlyTheAskedPersonSeesIt()
    {
        var group = await CreateGroupAsync();

        await AskAsync(_tom, _kaleigh, group);

        foreach (var person in new[] { _alex, _tom, _kaleigh })
        {
            Assert.Equal(["Alex", "Kaleigh", "Max", "Tom"], await NamesAsync(person, group));
        }

        Assert.Equal(["Tom"], (await MembersAsync(_kaleigh, group)).Where(member => member.AsksYou).Select(member => member.DisplayName));
        Assert.DoesNotContain(await MembersAsync(_alex, group), member => member.AsksYou || member.PartnerId is not null);
        var own = (await Store.FindAsync(_tom, group, Token))!;
        Assert.Equal(("Kaleigh", false), (own.ChosenName, own.IsConfirmed));
    }

    [Fact]
    public async Task OrderOfTwoPartners_FollowsThePersonWhoLooks()
    {
        var group = await CreateGroupAsync();
        await ChooseListAsync(_tom, ShortcutChoice.Guys);
        await ChooseListAsync(_kaleigh, ShortcutChoice.Girls);
        await PairAsync(_tom, _kaleigh, group);

        Assert.Equal(["Alex", "Max", "Tom", "Kaleigh"], await NamesAsync(_tom, group));
        Assert.Equal(["Alex", "Kaleigh", "Tom", "Max"], await NamesAsync(_kaleigh, group));

        // Alex chose neither, and then each list in turn.
        Assert.Equal(["Alex", "Kaleigh", "Tom", "Max"], await NamesAsync(_alex, group));
        await ChooseListAsync(_alex, ShortcutChoice.Guys);
        Assert.Equal(["Alex", "Max", "Tom", "Kaleigh"], await NamesAsync(_alex, group));
        await ChooseListAsync(_alex, ShortcutChoice.Girls);
        Assert.Equal(["Alex", "Kaleigh", "Tom", "Max"], await NamesAsync(_alex, group));

        var members = await MembersAsync(_alex, group);
        Assert.Equal(members[2].MembershipId, members[1].PartnerId);
        Assert.Equal(members[1].MembershipId, members[2].PartnerId);
        Assert.Null(members[3].PartnerId);
    }

    [Theory]
    [InlineData(ShortcutChoice.Guys)]
    [InlineData(ShortcutChoice.None)]
    public async Task TwoPartnersInTheSameList_StartWithYouAndOtherwiseGoByName(ShortcutChoice both)
    {
        var group = await CreateGroupAsync();
        await ChooseListAsync(_tom, both);
        await ChooseListAsync(_max, both);
        await ChooseListAsync(_alex, both);
        await PairAsync(_tom, _max, group);

        Assert.Equal(["Alex", "Kaleigh", "Tom", "Max"], await NamesAsync(_tom, group));
        Assert.Equal(["Alex", "Kaleigh", "Max", "Tom"], await NamesAsync(_max, group));
        Assert.Equal(["Alex", "Kaleigh", "Max", "Tom"], await NamesAsync(_alex, group));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EitherPartner_CanEndItForBoth(bool askerEnds)
    {
        var group = await CreateGroupAsync();
        await PairAsync(_tom, _kaleigh, group);

        await Store.EndAsync(askerEnds ? _tom : _kaleigh, Token);
        await Store.EndAsync(askerEnds ? _tom : _kaleigh, Token);

        foreach (var person in new[] { _tom, _kaleigh })
        {
            Assert.Null((await Store.FindAsync(person, group, Token))!.ChosenName);
            Assert.DoesNotContain(await MembersAsync(person, group), member => member.AsksYou || member.PartnerId is not null);
        }
    }

    [Fact]
    public async Task DecliningAndTakingBack_LeaveNoQuestion()
    {
        var group = await CreateGroupAsync();
        await AskAsync(_tom, _kaleigh, group);
        await Store.DeclineAsync(_kaleigh, group, await IdAsync(_tom, group), Token);
        Assert.Null((await Store.FindAsync(_tom, group, Token))!.ChosenName);

        await AskAsync(_tom, _kaleigh, group);
        await Store.EndAsync(_tom, Token);
        Assert.DoesNotContain(await MembersAsync(_kaleigh, group), member => member.AsksYou);
    }

    [Fact]
    public async Task ThirdPerson_CannotComeBetweenTwoPartners()
    {
        var group = await CreateGroupAsync();
        await PairAsync(_tom, _kaleigh, group);

        await AskAsync(_max, _tom, group);
        Assert.Equal(AskPartnerResult.AlreadyChosen, await Store.AskAsync(_tom, group, await IdAsync(_max, group), Token));
        await Store.DeclineAsync(_tom, group, await IdAsync(_max, group), Token);
        await Store.EndAsync(_max, Token);
        await Store.DeclineAsync(_max, group, await IdAsync(_kaleigh, group), Token);

        Assert.True((await Store.FindAsync(_tom, group, Token))!.IsConfirmed);
        Assert.True((await Store.FindAsync(_kaleigh, group, Token))!.IsConfirmed);
    }

    [Fact]
    public async Task Partners_AreShownInEverySharedGroupAndNowhereElse()
    {
        var shared = await CreateGroupAsync();
        var second = await CreateGroupAsync();
        var withoutKaleigh = await CreateGroupAsync();
        await PutMemberAsync(withoutKaleigh, _kaleigh, "removed");
        await PairAsync(_tom, _kaleigh, shared);

        Assert.Equal(2, (await MembersAsync(_alex, second)).Count(member => member.PartnerId is not null));
        Assert.DoesNotContain(await MembersAsync(_alex, withoutKaleigh), member => member.PartnerId is not null);

        // Tom still sees the choice itself there, so that he can end it.
        Assert.Equal("Kaleigh", (await Store.FindAsync(_tom, withoutKaleigh, Token))!.ChosenName);
        Assert.Null(await Store.FindAsync(_kaleigh, withoutKaleigh, Token));
        Assert.Equal(AskPartnerResult.NotAMember, await Store.AskAsync(_kaleigh, withoutKaleigh, await IdAsync(_tom, withoutKaleigh), Token));
    }

    [Fact]
    public async Task OnlyAnotherCurrentMember_CanBeAsked()
    {
        var group = await CreateGroupAsync();
        var kaleigh = await IdAsync(_kaleigh, group);
        await PutMemberAsync(group, _kaleigh, "removed");

        Assert.Equal(AskPartnerResult.NotPossible, await Store.AskAsync(_tom, group, kaleigh, Token));
        Assert.Equal(AskPartnerResult.NotPossible, await Store.AskAsync(_tom, group, await IdAsync(_tom, group), Token));
        Assert.Null((await Store.FindAsync(_tom, group, Token))!.ChosenName);
    }

    [Fact]
    public async Task Block_EndsACoupleForGoodAndHidesLaterQuestions()
    {
        var group = await CreateGroupAsync();
        var friends = server.Services.GetRequiredService<FriendStore>();
        var friendship = Assert.IsType<ConnectResult.Friends>(await friends.ConnectAsync(_tom, _kaleigh, Token)).FriendshipId;
        await PairAsync(_tom, _kaleigh, group);

        await friends.BlockAsync(_kaleigh, friendship, throughFriendshipId: null, Token);
        Assert.Null((await Store.FindAsync(_kaleigh, group, Token))!.ChosenName);
        Assert.Null((await Store.FindAsync(_tom, group, Token))!.ChosenName);

        // Tom can't tell that he is blocked, and Kaleigh isn't bothered.
        await AskAsync(_tom, _kaleigh, group);
        Assert.DoesNotContain(await MembersAsync(_kaleigh, group), member => member.AsksYou);
    }

    // The phone's client against the real server, with two demo friends whom no other test pairs.
    [Fact]
    public async Task EveryCall_ReachesTheServer()
    {
        using var samHttp = server.As("u01");
        using var raeHttp = server.As("u02");
        var (sam, rae) = (new PartnerClient(samHttp), new PartnerClient(raeHttp));
        var members = (await sam.FindAsync(LocalServer.WeekendCrew, Token))!.Members;
        var samId = members.Single(member => member.DisplayName == "Sam Pike").MembershipId;
        var raeId = members.Single(member => member.DisplayName == "Rae Fox").MembershipId;

        Assert.True(await sam.AskAsync(LocalServer.WeekendCrew, raeId, Token));
        Assert.False(await sam.AskAsync(LocalServer.WeekendCrew, samId, Token));
        await rae.DeclineAsync(LocalServer.WeekendCrew, samId, Token);
        Assert.True(await sam.AskAsync(LocalServer.WeekendCrew, raeId, Token));
        Assert.True(await rae.AskAsync(LocalServer.WeekendCrew, samId, Token));
        var together = (await rae.FindAsync(LocalServer.WeekendCrew, Token))!;
        Assert.Equal(("Sam Pike", true), (together.ChosenName, together.IsConfirmed));
        await rae.EndAsync(Token);
        Assert.Null((await sam.FindAsync(LocalServer.WeekendCrew, Token))!.ChosenName);
        Assert.Null(await sam.FindAsync(Guid.NewGuid(), Token));
        Assert.False(await sam.AskAsync(Guid.NewGuid(), raeId, Token));
    }

    [Fact]
    public async Task DemoFriends_StartWithOneCoupleAndOneQuestion()
    {
        using var taylor = server.As("u07");

        var members = (await new PartnerClient(taylor).FindAsync(LocalServer.WeekendCrew, Token))!.Members;

        var blake = members.Single(member => member.DisplayName == "Blake Elm");
        Assert.Equal("Dee Stone", members.Single(member => member.MembershipId == blake.PartnerId).DisplayName);
        Assert.Equal("Jules Park", Assert.Single(members, member => member.AsksYou).DisplayName);
    }

    [Fact]
    public async Task WithoutSignIn_NothingHappens()
    {
        using var nobody = server.CreateClient();
        var address = new Uri($"/v1/groups/{LocalServer.WeekendCrew}/partner", UriKind.Relative);

        using var read = await nobody.GetAsync(address, Token);
        using var ask = await nobody.PutAsJsonAsync(address, new AskPartnerRequest(Guid.NewGuid()), Token);
        using var end = await nobody.DeleteAsync(new Uri("/v1/partner", UriKind.Relative), Token);

        Assert.All([read, ask, end], response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
    }

    private static Caller Invent(string name) => new($"test-{Guid.NewGuid():N}", name);

    private async Task<IReadOnlyList<GroupMember>> MembersAsync(Caller caller, Guid group) =>
        (await Groups.FindAsync(caller, group, Token))!.Members;

    private async Task<IEnumerable<string>> NamesAsync(Caller caller, Guid group) =>
        (await MembersAsync(caller, group)).Select(member => member.DisplayName);

    private async Task<Guid> IdAsync(Caller person, Guid group) =>
        (await MembersAsync(_alex, group)).Single(member => member.DisplayName == person.DisplayName).MembershipId;

    private async Task AskAsync(Caller from, Caller to, Guid group) =>
        Assert.Equal(AskPartnerResult.Saved, await Store.AskAsync(from, group, await IdAsync(to, group), Token));

    private async Task PairAsync(Caller first, Caller second, Guid group)
    {
        await AskAsync(first, second, group);
        await AskAsync(second, first, group);
    }

    private Task ChooseListAsync(Caller person, ShortcutChoice choice) =>
        server.Services.GetRequiredService<ShortcutStore>().SaveChoiceAsync(person, choice, Token);

    private async Task<Guid> CreateGroupAsync()
    {
        var result = await Groups.CreateAsync(_alex, Guid.NewGuid(), "Hikers", Token);
        var group = Assert.IsType<CreateGroupResult.Created>(result).Group.GroupId;
        await PutMemberAsync(group, _kaleigh, "active");
        await PutMemberAsync(group, _max, "active");
        await PutMemberAsync(group, _tom, "active");
        return group;
    }

    // Invitations and removals don't exist yet, so this writes what they will write.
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
