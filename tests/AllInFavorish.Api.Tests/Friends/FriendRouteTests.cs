using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Friends;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Friends;

/// <summary>Friendships through real HTTP requests, mostly as the demo friends of scenario H15.</summary>
public sealed class FriendRouteTests(LocalServer server)
{
    private static readonly string[] JulesList = ["Ari Finch", "Dee Stone", "Morgan (Dash)", "Morgan Reed"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Friends_AreNotTheMembersOfAGroup()
    {
        using var taylor = server.As("u07");
        using var sid = server.As("u08");

        // Taylor shares a group with nine people, and Sid is in that group without any friend.
        Assert.Equal(["Jules Park", "Sam Pike"], (await ListAsync(taylor)).Select(friend => friend.DisplayName));
        Assert.DoesNotContain(await ListAsync(sid), friend => friend.DisplayName == "Taylor North");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task FriendsList_LeavesOutTheViewerAndWhoeverOptedOut(string search)
    {
        using var taylor = server.As("u07");

        Assert.Equal(JulesList, await SearchAsync(taylor, "Jules Park", search));
    }

    [Theory]
    [InlineData("Morgan", "Morgan (Dash)", "Morgan Reed")]
    [InlineData("dash", "Morgan (Dash)")]
    [InlineData("  MORGAN  dash ", "Morgan (Dash)")]
    [InlineData("Robin")]
    [InlineData("Taylor")]
    [InlineData("Nobody")]
    [InlineData("?!")]
    public async Task Search_FindsOnlyVisibleNames(string search, params string[] expected)
    {
        using var taylor = server.As("u07");

        Assert.Equal(expected, await SearchAsync(taylor, "Jules Park", search));
    }

    [Fact]
    public async Task Profile_ShowsThePictureTheSharedGroupAndOnlyVisibleFriends()
    {
        using var taylor = server.As("u07");
        var jules = (await ListAsync(taylor)).Single(friend => friend.DisplayName == "Jules Park");

        var profile = await taylor.GetFromJsonAsync<FriendProfile>(Address($"friends/{jules.FriendshipId}"), Token);

        Assert.Equal("face_11", jules.Picture);
        Assert.Equal(jules, profile!.Friend);
        Assert.Equal([new SharedGroup(LocalServer.WeekendCrew, "Weekend Crew")], profile.SharedGroups);

        // Jules has six friends. Taylor is one, and Robin opted out.
        Assert.Equal(JulesList.Length, profile.FriendCount);
    }

    [Fact]
    public async Task Profile_OfSomebodyInNoGroup_HasNoSharedGroup()
    {
        using var jules = server.As("u11");
        var robin = (await ListAsync(jules)).Single(friend => friend.DisplayName == "Robin Brook");

        Assert.Empty((await jules.GetFromJsonAsync<FriendProfile>(Address($"friends/{robin.FriendshipId}"), Token))!.SharedGroups);
    }

    [Fact]
    public async Task Profile_OfAFriendshipOfOthers_IsNotFound()
    {
        using var taylor = server.As("u07");
        using var sid = server.As("u08");
        var jules = (await ListAsync(taylor)).Single(friend => friend.DisplayName == "Jules Park").FriendshipId;

        using var response = await sid.GetAsync(Address($"friends/{jules}"), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PrivateFriendsList_ShowsNeitherNamesNorTheirNumber()
    {
        using var taylor = server.As("u07");
        var sam = (await ListAsync(taylor)).Single(friend => friend.DisplayName == "Sam Pike").FriendshipId;

        var profile = await taylor.GetFromJsonAsync<FriendProfile>(Address($"friends/{sam}"), Token);
        var list = await taylor.GetFromJsonAsync<FriendsOfFriend>(Address($"friends/{sam}/friends"), Token);

        Assert.Null(profile!.FriendCount);
        Assert.NotEmpty(profile.SharedGroups);
        Assert.False(list!.IsShared);
        Assert.Empty(list.People);
    }

    [Fact]
    public async Task Pictures_ComeWithTheNamesInAFriendsList()
    {
        using var taylor = server.As("u07");
        var jules = (await ListAsync(taylor)).Single(friend => friend.DisplayName == "Jules Park").FriendshipId;

        var people = (await taylor.GetFromJsonAsync<FriendsOfFriend>(Address($"friends/{jules}/friends"), Token))!.People;

        // Morgan Reed has no picture in the demo file, so the app shows initials.
        Assert.Equal(["face_09", "face_05", "face_04", null], people.Select(person => person.Picture));
    }

    [Fact]
    public async Task OptedOutPerson_IsStillListedForADirectFriend()
    {
        using var jules = server.As("u11");
        using var robin = server.As("u10");

        Assert.Contains(await ListAsync(jules), friend => friend.DisplayName == "Robin Brook");
        Assert.Equal(
            new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: true),
            await robin.GetFromJsonAsync<FriendSettings>(Address("settings/friends"), Token));
    }

    [Fact]
    public async Task OptedOutPerson_LooksLikeOneWhoDoesNotExist()
    {
        using var taylor = server.As("u07");
        using var jules = server.As("u11");
        var through = (await ListAsync(taylor)).Single(friend => friend.DisplayName == "Jules Park").FriendshipId;
        var robin = (await ListAsync(jules)).Single(friend => friend.DisplayName == "Robin Brook").FriendshipId;

        using var guessed = await taylor.GetAsync(Address($"friends/{through}/friends/{robin}"), Token);
        using var missing = await taylor.GetAsync(Address($"friends/{through}/friends/{Guid.NewGuid()}"), Token);
        using var block = await taylor.PutAsJsonAsync(Address($"blocks/{robin}"), new BlockRequest(through), Token);

        Assert.Equal(HttpStatusCode.NotFound, guessed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, block.StatusCode);
        Assert.Equal(await TitleAsync(missing), await TitleAsync(guessed));
    }

    [Fact]
    public async Task TooLongSearch_IsRefused()
    {
        using var taylor = server.As("u07");

        using var response = await taylor.GetAsync(Address($"friends/{Guid.NewGuid()}/friends?search={new string('a', 51)}"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("friends")]
    [InlineData("blocks")]
    [InlineData("settings/friends")]
    public async Task WithoutSignIn_NothingIsShown(string route)
    {
        using var nobody = server.CreateClient();

        using var response = await nobody.GetAsync(Address(route), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NoRoute_MakesAFriend()
    {
        using var taylor = server.As("u07");

        using var response = await taylor.PostAsJsonAsync(Address("friends"), new { displayName = "Sid Vale" }, Token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    // The only test here that changes anything. Jordan, who owns the app's dinner, isn't among the demo friends.
    [Fact]
    public async Task Changes_ReachTheStore()
    {
        var store = server.Services.GetRequiredService<FriendStore>();
        var jordan = new Caller("dinner", "Jordan Example");
        using var client = server.As("dinner");
        var friend = new Caller($"test-{Guid.NewGuid():N}", "Alex");
        var other = new Caller($"test-{Guid.NewGuid():N}", "Kim");
        await store.ConnectAsync(jordan, friend, Token);
        await store.ConnectAsync(friend, other, Token);

        var friendship = Assert.Single(await ListAsync(client)).FriendshipId;
        var person = Assert.Single((await client.GetFromJsonAsync<FriendsOfFriend>(Address($"friends/{friendship}/friends"), Token))!.People);
        Assert.Equal(person, await client.GetFromJsonAsync<ListedPerson>(Address($"friends/{friendship}/friends/{person.PersonId}"), Token));

        await SucceedAsync(client.PutAsJsonAsync(Address($"blocks/{person.PersonId}"), new BlockRequest(friendship), Token));
        Assert.Equal(
            new BlockedPerson(person.PersonId, "Kim"),
            Assert.Single((await client.GetFromJsonAsync<BlockList>(Address("blocks"), Token))!.Blocked));
        await SucceedAsync(client.DeleteAsync(Address($"blocks/{person.PersonId}"), Token));
        Assert.Empty((await client.GetFromJsonAsync<BlockList>(Address("blocks"), Token))!.Blocked);

        await SucceedAsync(client.PutAsJsonAsync(Address("settings/friends"), new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: false), Token));
        Assert.Equal(new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: false), await store.ReadSettingsAsync(jordan, Token));

        await SucceedAsync(client.DeleteAsync(Address($"friends/{friendship}"), Token));
        Assert.Empty(await ListAsync(client));
    }

    private static Uri Address(string route) => new($"/v1/{route}", UriKind.Relative);

    private static async Task<IReadOnlyList<FriendSummary>> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<FriendList>(Address("friends"), Token))!.Friends;

    private static async Task<IEnumerable<string>> SearchAsync(HttpClient client, string friend, string search)
    {
        var friendship = (await ListAsync(client)).Single(item => item.DisplayName == friend).FriendshipId;
        var found = await client.GetFromJsonAsync<FriendsOfFriend>(
            Address($"friends/{friendship}/friends?search={Uri.EscapeDataString(search)}"), Token);
        return found!.People.Select(person => person.DisplayName);
    }

    private static async Task SucceedAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Dictionary<string, object>>(Token))!["title"]?.ToString();
}
