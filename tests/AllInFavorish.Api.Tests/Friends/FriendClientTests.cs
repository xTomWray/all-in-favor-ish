using System.Net;
using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Local.Friends;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Friends;

/// <summary>The phone's client against the real server, so that the two can't drift apart.</summary>
public sealed class FriendClientTests(LocalServer server)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Blake (u06) has one friend in the demo file, and no other test looks at Blake's friends.
    [Fact]
    public async Task EveryCall_ReachesTheServer()
    {
        var store = server.Services.GetRequiredService<FriendStore>();
        var friend = new Caller($"test-{Guid.NewGuid():N}", "Alex & Co");
        await store.ConnectAsync(new Caller("u06", "Blake Elm"), friend, Token);
        await store.ConnectAsync(friend, new Caller($"test-{Guid.NewGuid():N}", "Zoë + Kim"), Token);
        using var http = server.As("u06");
        var client = new FriendClient(http);

        var friendship = (await client.ListAsync(Token)).Single(item => item.DisplayName == "Alex & Co").FriendshipId;
        var person = Assert.Single((await client.BrowseAsync(friendship, "zoe + k", Token))!.People);
        Assert.Empty((await client.BrowseAsync(friendship, "&", Token))!.People);
        Assert.Equal(1, (await client.FindAsync(friendship, Token))!.FriendCount);

        Assert.True(await client.BlockAsync(person.PersonId, friendship, Token));
        Assert.False(await client.BlockAsync(Guid.NewGuid(), friendship, Token));
        Assert.Equal([new BlockedPerson(person.PersonId, "Zoë + Kim")], await client.ListBlocksAsync(Token));
        await client.UnblockAsync(person.PersonId, Token);
        Assert.Empty(await client.ListBlocksAsync(Token));

        await client.SaveSettingsAsync(new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: true), Token);
        Assert.False((await client.ReadSettingsAsync(Token)).ShowInFriendsLists);
        await client.SaveSettingsAsync(new FriendSettings(ShowInFriendsLists: true, ShareFriendsList: true), Token);

        await client.RemoveAsync(friendship, Token);
        Assert.Null(await client.BrowseAsync(friendship, string.Empty, Token));
        Assert.Null(await client.FindAsync(friendship, Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.OK)]
    public async Task UnexpectedAnswer_IsNeverTakenForADoneChange(HttpStatusCode status)
    {
        using var handler = new FixedAnswer(status);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://service.example") };
        var client = new FriendClient(http);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.ListAsync(Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.RemoveAsync(Guid.NewGuid(), Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.BlockAsync(Guid.NewGuid(), null, Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.SaveSettingsAsync(new FriendSettings(false, false), Token));
    }

    private sealed class FixedAnswer(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("<html>Welcome to the café's Wi-Fi</html>") });
    }
}
