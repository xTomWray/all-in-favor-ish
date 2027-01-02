using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Invitations;
using AllInFavorish.Api.Shortcuts;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Groups;

/// <summary>Leaving, removing and handing over, on a real DynamoDB Local. Each test invents its own people and groups.</summary>
public sealed class MembershipStoreTests(LocalServer server) : IAsyncLifetime
{
    private readonly Caller _sam = Invent("Sam");
    private readonly Caller _taylor = Invent("Taylor");
    private readonly Caller _jules = Invent("Jules");
    private Guid _crew;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private MembershipStore Store => server.Services.GetRequiredService<MembershipStore>();

    private GroupStore Groups => server.Services.GetRequiredService<GroupStore>();

    /// <summary>Sam owns a crew that every member may offer. Taylor and Jules are in it.</summary>
    public async ValueTask InitializeAsync()
    {
        _crew = Assert.IsType<CreateGroupResult.Created>(await Groups.CreateAsync(_sam, Guid.NewGuid(), "Crew", Token)).Group.GroupId;
        await server.Services.GetRequiredService<GroupInviteRules>().SaveAsync(_sam, _crew, new GroupSettings(AppInvitePolicy.AllMembers), Token);
        await JoinAsync(_taylor);
        await JoinAsync(_jules);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EndedMembership_TakesTheGroupAwayFromThatPersonOnly(bool removedByOwner)
    {
        var stay = await StayOfAsync(_taylor);

        Assert.Equal(MembershipChange.Done, await Store.EndAsync(removedByOwner ? _sam : _taylor, _crew, stay, Token));

        Assert.Null(await Groups.FindAsync(_taylor, _crew, Token));
        Assert.Empty(await Groups.ListAsync(_taylor, Token));
        await AssertMembersAsync(_sam, "Jules", "Sam");
    }

    [Fact]
    public async Task Retry_ChangesNothingMore()
    {
        var stay = await StayOfAsync(_taylor);
        await Store.EndAsync(_sam, _crew, stay, Token);
        await JoinAsync(_taylor);

        Assert.Equal(MembershipChange.Done, await Store.EndAsync(_sam, _crew, stay, Token));

        await AssertMembersAsync(_sam, "Jules", "Sam", "Taylor");
    }

    [Fact]
    public async Task Member_CannotRemoveAnybodyElse()
    {
        Assert.Equal(MembershipChange.NotTheOwner, await Store.EndAsync(_taylor, _crew, await StayOfAsync(_jules), Token));
        Assert.Equal(MembershipChange.NotTheOwner, await Store.EndAsync(_taylor, _crew, await StayOfAsync(_sam), Token));
        Assert.Equal(MembershipChange.NotAMember, await Store.EndAsync(Invent("Morgan"), _crew, await StayOfAsync(_jules), Token));

        await AssertMembersAsync(_sam, "Jules", "Sam", "Taylor");
    }

    [Fact]
    public async Task Owner_LeavesOnlyAfterHandingOver()
    {
        var stay = await StayOfAsync(_sam);
        Assert.Equal(MembershipChange.OwnerMustTransfer, await Store.EndAsync(_sam, _crew, stay, Token));

        Assert.Equal(MembershipChange.Done, await Store.TransferAsync(_sam, _crew, await StayOfAsync(_taylor), Token));
        Assert.Equal(MembershipChange.Done, await Store.EndAsync(_sam, _crew, stay, Token));

        await AssertMembersAsync(_taylor, "Jules", "Taylor");
        Assert.Equal(GroupRole.Owner, (await Groups.FindAsync(_taylor, _crew, Token))!.Role);
    }

    [Fact]
    public async Task LastMember_ClosesTheGroup()
    {
        await Store.EndAsync(_sam, _crew, await StayOfAsync(_taylor), Token);
        await Store.EndAsync(_sam, _crew, await StayOfAsync(_jules), Token);

        Assert.Equal(MembershipChange.Done, await Store.EndAsync(_sam, _crew, await StayOfAsync(_sam), Token));

        Assert.Empty(await Groups.ListAsync(_sam, Token));
        Assert.Empty((await server.Database.GetItemAsync(server.Table, TableKeys.Group(_crew), Token)).Item ?? []);
    }

    [Fact]
    public async Task Transfer_SwapsTheRolesAndTheRights()
    {
        var taylor = await StayOfAsync(_taylor);

        Assert.Equal(MembershipChange.Done, await Store.TransferAsync(_sam, _crew, taylor, Token));
        Assert.Equal(MembershipChange.Done, await Store.TransferAsync(_sam, _crew, taylor, Token));

        Assert.Equal(GroupRole.Member, (await Groups.FindAsync(_sam, _crew, Token))!.Role);
        Assert.Equal(GroupRole.Owner, (await Groups.FindAsync(_taylor, _crew, Token))!.Role);
        Assert.Equal(MembershipChange.NotTheOwner, await Store.EndAsync(_sam, _crew, await StayOfAsync(_jules), Token));
        Assert.Equal(MembershipChange.Done, await Store.EndAsync(_taylor, _crew, await StayOfAsync(_jules), Token));
    }

    [Fact]
    public async Task Transfer_IsTheOwnersAloneAndNeedsAMember()
    {
        var jules = await StayOfAsync(_jules);
        Assert.Equal(MembershipChange.NotTheOwner, await Store.TransferAsync(_taylor, _crew, jules, Token));
        Assert.Equal(MembershipChange.NotAMember, await Store.TransferAsync(Invent("Morgan"), _crew, jules, Token));

        await Store.EndAsync(_jules, _crew, jules, Token);

        Assert.Equal(MembershipChange.MemberNotFound, await Store.TransferAsync(_sam, _crew, jules, Token));
        Assert.Equal(GroupRole.Owner, (await Groups.FindAsync(_sam, _crew, Token))!.Role);
    }

    [Fact]
    public async Task TransferWhileTheNextOwnerLeaves_KeepsOneOwnerInTheGroup()
    {
        var taylor = await StayOfAsync(_taylor);

        await Task.WhenAll(Store.TransferAsync(_sam, _crew, taylor, Token), Store.EndAsync(_taylor, _crew, taylor, Token));

        var owner = Assert.Single((await Groups.FindAsync(_sam, _crew, Token))!.Members, member => member.Role == GroupRole.Owner);
        var saved = await server.Database.GetItemAsync(server.Table, TableKeys.Group(_crew), Token);
        Assert.Equal(owner.DisplayName == "Sam" ? _sam.AccountId : _taylor.AccountId, saved.Item["ownerId"].S);
    }

    [Fact]
    public async Task Rejoining_BringsNothingOldBack()
    {
        var shortcuts = server.Services.GetRequiredService<ShortcutStore>();
        var invitations = server.Services.GetRequiredService<InvitationStore>();
        var before = await StayOfAsync(_taylor);
        await shortcuts.SaveAsync(_taylor, _crew, Guid.NewGuid(), "Chess", new HashSet<Guid> { await StayOfAsync(_jules) }, Token);
        var sent = Assert.IsType<CreateInvitationResult.Created>(await invitations.CreateAsync(
            _taylor, Guid.NewGuid(), new CreateInvitationRequest(_crew, "Morgan", null, null), Token)).Invitation;

        await Store.EndAsync(_taylor, _crew, before, Token);
        await JoinAsync(_taylor);

        Assert.NotEqual(before, await StayOfAsync(_taylor));
        Assert.Empty((await shortcuts.FindAsync(_taylor, _crew, Token))!.Custom);
        Assert.IsType<AcceptInvitationResult.GroupUnavailable>(
            await invitations.AcceptAsync(Invent("Morgan"), sent.InvitationId, sent.Code, joinGroup: true, Token));
    }

    [Fact]
    public async Task Friendships_StayWhenSomebodyIsRemoved()
    {
        var friends = server.Services.GetRequiredService<FriendStore>();
        await friends.ConnectAsync(_sam, _taylor, Token);

        await Store.EndAsync(_sam, _crew, await StayOfAsync(_taylor), Token);

        Assert.Equal("Taylor", Assert.Single(await friends.ListAsync(_sam, Token)).DisplayName);
    }

    private static Caller Invent(string name) => new($"test-{Guid.NewGuid():N}", name);

    private async Task<Guid> StayOfAsync(Caller person) =>
        (await Groups.FindAsync(person, _crew, Token))!.Members.Single(member => member.IsYou).MembershipId;

    private async Task JoinAsync(Caller person) => await server.Database.TransactWriteItemsAsync(
        new() { TransactItems = [.. await Groups.PrepareJoinAsync(person, _crew, Token)] }, Token);

    private async Task AssertMembersAsync(Caller reader, params string[] names) =>
        Assert.Equal(names, (await Groups.FindAsync(reader, _crew, Token))!.Members.Select(member => member.DisplayName).Order(StringComparer.Ordinal));
}
