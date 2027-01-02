using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Invitations;
using AllInFavorish.Local.Friends;
using AllInFavorish.Local.Groups;
using AllInFavorish.Local.Invitations;

namespace AllInFavorish.Api.Tests.Invitations;

/// <summary>Invitations through real HTTP requests, mostly with the phone's own client so that the two can't drift apart.</summary>
public sealed class InvitationRouteTests(LocalServer server)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Sid (u08) has no friends in the demo file, and owns every group here. Robin (u10) is new to Sid.
    [Fact]
    public async Task WholeJourney_ThroughTheClient()
    {
        using var sidHttp = server.As("u08");
        using var robinHttp = server.As("u10");
        var (sid, robin) = (new InvitationClient(sidHttp), new InvitationClient(robinHttp));
        var group = await new GroupClient(sidHttp).CreateAsync(new CreateGroupRequest(Guid.NewGuid(), "Journey"), Token);

        Assert.Equal(AppInvitePolicy.OwnerOnly, (await sid.ReadSettingsAsync(group.GroupId, Token))!.AppInvites);
        Assert.True(await sid.SaveSettingsAsync(group.GroupId, new GroupSettings(AppInvitePolicy.AllMembers), Token));
        Assert.False(await robin.SaveSettingsAsync(group.GroupId, new GroupSettings(AppInvitePolicy.OwnerOnly), Token));
        Assert.Null(await robin.ReadSettingsAsync(group.GroupId, Token));
        Assert.Contains(await sid.ListGroupsAsync(Token), item => item.GroupId == group.GroupId);

        var request = new CreateInvitationRequest(group.GroupId, "  Robin ", null, null);
        var sent = await sid.CreateAsync(Guid.NewGuid(), request, Token);
        Assert.Equal(("Robin", "Journey", true), (sent.RecipientName, sent.GroupName, sent.NeedsConfirmation));
        Assert.Null(await sid.OpenAsync(sent.Code, Token));

        var seen = (await robin.OpenAsync(sent.Code, Token))!;
        Assert.Equal("Sid Vale", seen.SenderName);
        Assert.Equal(InvitationStatus.Waiting, (await robin.AcceptAsync(seen.InvitationId, sent.Code, joinGroup: true, Token)).Status);
        Assert.Equal("Robin Brook", (await sid.ListAsync(Token)).Sent.Single(item => item.InvitationId == sent.InvitationId).AcceptedBy);
        await sid.ConfirmAsync(sent.InvitationId, Token);

        Assert.Contains(await new FriendClient(robinHttp).ListAsync(Token), friend => friend.DisplayName == "Sid Vale");
        Assert.Equal(2, (await new GroupClient(robinHttp).FindAsync(group.GroupId, Token))!.Members.Count);

        var second = await sid.CreateAsync(Guid.NewGuid(), new CreateInvitationRequest(null, "Nobody", null, null), Token);
        await sid.WithdrawAsync(second.InvitationId, Token);
        await Assert.ThrowsAsync<InvitationRefusedException>(() => robin.AcceptAsync(second.InvitationId, second.Code, joinGroup: false, Token));
    }

    [Fact]
    public async Task Refusals_TellTheClientWhatToDo()
    {
        using var ariHttp = server.As("u09");
        using var blakeHttp = server.As("u06");
        var (ari, blake) = (new InvitationClient(ariHttp), new InvitationClient(blakeHttp));
        var group = await new GroupClient(ariHttp).CreateAsync(new CreateGroupRequest(Guid.NewGuid(), "Refusals"), Token);

        var notAllowed = await Assert.ThrowsAsync<InvitationRefusedException>(
            () => blake.CreateAsync(Guid.NewGuid(), new CreateInvitationRequest(group.GroupId, "Kim", null, null), Token));
        Assert.Equal(InvitationRefusal.GroupUnavailable, notAllowed.Reason);

        var sent = await ari.CreateAsync(Guid.NewGuid(), new CreateInvitationRequest(null, "Blake", null, null), Token);
        var noGroup = await Assert.ThrowsAsync<InvitationRefusedException>(
            () => blake.AcceptAsync(sent.InvitationId, sent.Code, joinGroup: true, Token));
        Assert.Equal(InvitationRefusal.GroupUnavailable, noGroup.Reason);
        var unknown = await Assert.ThrowsAsync<InvitationRefusedException>(() => ari.ConfirmAsync(sent.InvitationId, Token));
        Assert.Equal(InvitationRefusal.Unusable, unknown.Reason);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"newPersonName":"  "}""")]
    [InlineData("""{"newPersonName":"two\nlines"}""")]
    [InlineData("""{"newPersonName":"123456789012345678901234567890123456789012345678901"}""")]
    [InlineData("""{"newPersonName":"Kim","friendshipId":"5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d02"}""")]
    [InlineData("""{"newPersonName":"Kim","personId":"5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d02"}""")]
    [InlineData("""{"friendshipId":"5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d02"}""")]
    public async Task UnclearRequest_IsRefused(string body)
    {
        using var ari = server.As("u09");
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await ari.PutAsync(new Uri($"/v1/invitations/{Guid.NewGuid()}", UriKind.Relative), content, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WeekendCrew_StartsWithTheDemoFilesRule()
    {
        using var taylor = server.As("u07");

        Assert.Equal(AppInvitePolicy.AllMembers, (await new InvitationClient(taylor).ReadSettingsAsync(LocalServer.WeekendCrew, Token))!.AppInvites);
        using var unknown = await taylor.PutAsJsonAsync(
            new Uri($"/v1/groups/{LocalServer.WeekendCrew}/settings", UriKind.Relative), new { appInvites = 7 }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.OK)]
    public async Task UnexpectedAnswer_IsNeverTakenForADoneChange(HttpStatusCode status)
    {
        using var handler = new FixedAnswer(status);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://service.example") };
        var client = new InvitationClient(http);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.ListAsync(Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.AcceptAsync(Guid.NewGuid(), null, joinGroup: false, Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.ConfirmAsync(Guid.NewGuid(), Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.WithdrawAsync(Guid.NewGuid(), Token));
        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SaveSettingsAsync(Guid.NewGuid(), new GroupSettings(AppInvitePolicy.OwnerOnly), Token));
    }

    private sealed class FixedAnswer(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("<html>Welcome to the café's Wi-Fi</html>") });
    }
}
