using System.Net;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;
using AllInFavorish.Local.Groups;

namespace AllInFavorish.Api.Tests.Groups;

/// <summary>The phone's client against the real server, so that the two can't drift apart.</summary>
public sealed class GroupClientTests(LocalServer server)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreatedGroup_CanBeListedAndRead()
    {
        using var http = server.As("u12");
        var client = new GroupClient(http);
        var request = new CreateGroupRequest(Guid.NewGuid(), "Café & friends 🎲");

        var created = await client.CreateAsync(request, Token);

        Assert.Equal("Café & friends 🎲", created.Name);
        Assert.Equivalent(created, await client.CreateAsync(request, Token), strict: true);
        Assert.Contains(new GroupSummary(created.GroupId, created.Name, GroupRole.Owner), await client.ListAsync(Token));
        Assert.Equivalent(created, await client.FindAsync(created.GroupId, Token), strict: true);
    }

    [Fact]
    public async Task GroupOfOthers_IsNull()
    {
        using var http = server.As("u10");

        Assert.Null(await new GroupClient(http).FindAsync(LocalServer.WeekendCrew, Token));
    }

    [Fact]
    public async Task FinalAnswer_IsARefusal()
    {
        using var http = server.As("u12");
        var client = new GroupClient(http);

        await Assert.ThrowsAsync<GroupRefusedException>(() => client.CreateAsync(new CreateGroupRequest(Guid.NewGuid(), " "), Token));
    }

    [Fact]
    public async Task LastMember_LeavesAndCanSayItAgain()
    {
        using var http = server.As("u12");
        var client = new GroupClient(http);
        var group = await client.CreateAsync(new CreateGroupRequest(Guid.NewGuid(), "Short"), Token);
        var own = group.Members.Single().MembershipId;
        await Assert.ThrowsAsync<GroupRefusedException>(() => client.TransferAsync(group.GroupId, Guid.NewGuid(), Token));
        await client.TransferAsync(group.GroupId, own, Token);

        await client.EndMembershipAsync(group.GroupId, own, Token);
        await client.EndMembershipAsync(group.GroupId, own, Token);

        Assert.Null(await client.FindAsync(group.GroupId, Token));
        await Assert.ThrowsAsync<GroupRefusedException>(() => client.TransferAsync(group.GroupId, own, Token));
    }

    [Fact]
    public async Task MemberWhoRemovesSomebody_IsRefused()
    {
        using var http = server.As("u02");
        var client = new GroupClient(http);
        var owner = (await client.FindAsync(LocalServer.WeekendCrew, Token))!.Members.Single(member => member.Role == GroupRole.Owner);

        await Assert.ThrowsAsync<GroupRefusedException>(
            () => client.EndMembershipAsync(LocalServer.WeekendCrew, owner.MembershipId, Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, "<html>Welcome to the café's Wi-Fi</html>")]
    public async Task AnyOtherAnswer_CanBeTriedAgain(HttpStatusCode status, string body)
    {
        using var handler = new FixedAnswer(status, body);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://service.example") };
        var client = new GroupClient(http);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.ListAsync(Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.CreateAsync(new CreateGroupRequest(Guid.NewGuid(), "Chess"), Token));
    }

    private sealed class FixedAnswer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, null, "application/json") });
    }
}
