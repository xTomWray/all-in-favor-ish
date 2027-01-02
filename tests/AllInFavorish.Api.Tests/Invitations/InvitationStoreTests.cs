using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Invitations;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Invitations;

/// <summary>H03: who becomes a friend and a member, on a real DynamoDB Local. Each test invents its own people and groups.</summary>
public sealed class InvitationStoreTests(LocalServer server) : IAsyncLifetime
{
    private readonly Caller _sam = Invent("Sam");
    private readonly Caller _taylor = Invent("Taylor");
    private readonly Caller _jules = Invent("Jules");
    private readonly Caller _morgan = Invent("Morgan Reed");
    private readonly Clock _clock = new();
    private Guid _crew;
    private Guid _julesFriendship;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FriendStore Friends => server.Services.GetRequiredService<FriendStore>();

    private GroupStore Groups => server.Services.GetRequiredService<GroupStore>();

    private GroupInviteRules Rules => server.Services.GetRequiredService<GroupInviteRules>();

    private InvitationStore Store => new(
        server.Database, server.Services.GetRequiredService<Table>(), Friends, Groups, Rules, _clock);

    /// <summary>Sam owns a crew that every member may offer, and Taylor is in it. Taylor knows Jules, who knows Morgan.</summary>
    public async ValueTask InitializeAsync()
    {
        _crew = await CreateGroupAsync(_sam, "Crew");
        await Rules.SaveAsync(_sam, _crew, new GroupSettings(AppInvitePolicy.AllMembers), Token);
        await JoinAsync(_taylor, _crew);
        _julesFriendship = await ConnectAsync(_taylor, _jules);
        await ConnectAsync(_jules, _morgan);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KnownPerson_BecomesAFriendAndJoinsOnlyWhenTheyWantTo(bool join)
    {
        var sent = await InviteMorganAsync(_crew);
        Assert.False(sent.NeedsConfirmation);

        var accepted = await AcceptAsync(_morgan, sent, join, code: null);

        Assert.Equal((InvitationStatus.Accepted, join), (accepted.Status, accepted.JoinsGroup));
        Assert.Contains(await Friends.ListAsync(_taylor, Token), friend => friend.DisplayName == "Morgan Reed");
        await AssertMembersAsync(join ? ["Morgan Reed", "Sam", "Taylor"] : ["Sam", "Taylor"]);
        Assert.Equal(join ? [_crew] : [], (await Groups.ListAsync(_morgan, Token)).Select(group => group.GroupId));
    }

    [Fact]
    public async Task NoGroup_MakesFriendsOnly()
    {
        var sent = await InviteMorganAsync(groupId: null);

        Assert.Null((await Store.OpenAsync(_morgan, sent.Code, Token))!.Group);
        Assert.IsType<AcceptInvitationResult.GroupUnavailable>(await Store.AcceptAsync(_morgan, sent.InvitationId, null, joinGroup: true, Token));
        await AcceptAsync(_morgan, sent, join: false, code: null);

        Assert.True(await AreFriendsAsync(_taylor, _morgan));
        Assert.Empty(await Groups.ListAsync(_morgan, Token));
    }

    [Fact]
    public async Task Preview_ChangesNothing()
    {
        var sent = await InviteMorganAsync(_crew);

        for (var look = 0; look < 3; look++)
        {
            var seen = (await Store.OpenAsync(_morgan, sent.Code, Token))!;
            Assert.Equal(("Taylor", new OfferedGroup("Crew", IsAvailable: true), InvitationStatus.Open), (seen.SenderName, seen.Group, seen.Status));
        }

        Assert.Single((await Store.ListAsync(_morgan, Token)).Received);
        await AssertNothingHappenedAsync();
    }

    [Fact]
    public async Task WrongPerson_CannotSeeOrAcceptAnInvitationForAnAccount()
    {
        var sent = await InviteMorganAsync(_crew);
        var stranger = Invent("Stranger");

        foreach (var person in new[] { stranger, _jules, _taylor })
        {
            Assert.Null(await Store.OpenAsync(person, sent.Code, Token));
            Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(person, sent.InvitationId, sent.Code, joinGroup: true, Token));
            Assert.Empty((await Store.ListAsync(person, Token)).Received);
        }

        await AssertNothingHappenedAsync();
    }

    [Fact]
    public async Task SomebodyNew_WaitsUntilTheSenderConfirms()
    {
        var sent = await InviteNewAsync(_crew);
        Assert.True(sent.NeedsConfirmation);

        var accepted = await AcceptAsync(_morgan, sent, join: true);

        Assert.Equal(InvitationStatus.Waiting, accepted.Status);
        await AssertNothingHappenedAsync();
        var waiting = Assert.Single((await Store.ListAsync(_taylor, Token)).Sent);
        Assert.Equal((InvitationStatus.Waiting, "Morgan Reed", true), (waiting.Status, waiting.AcceptedBy, waiting.JoinsGroup));
        Assert.Equal(InvitationStatus.Waiting, Assert.Single((await Store.ListAsync(_morgan, Token)).Received).Status);

        // Nobody but the sender can confirm, and nobody else can take the link any more.
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.ConfirmAsync(_morgan, sent.InvitationId, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.ConfirmAsync(_sam, sent.InvitationId, Token));
        Assert.Null(await Store.OpenAsync(Invent("Late"), sent.Code, Token));
        await AssertNothingHappenedAsync();

        Assert.IsType<AcceptInvitationResult.Done>(await Store.ConfirmAsync(_taylor, sent.InvitationId, Token));
        Assert.IsType<AcceptInvitationResult.Done>(await Store.ConfirmAsync(_taylor, sent.InvitationId, Token));

        Assert.True(await AreFriendsAsync(_taylor, _morgan));
        await AssertMembersAsync(["Morgan Reed", "Sam", "Taylor"]);
        Assert.Empty((await Store.ListAsync(_taylor, Token)).Sent);
        Assert.Empty((await Store.ListAsync(_morgan, Token)).Received);
    }

    [Fact]
    public async Task SomebodyNew_WhoIsNotTheRightPerson_GetsNothing()
    {
        var sent = await InviteNewAsync(_crew);
        await AcceptAsync(_morgan, sent, join: true);

        await Store.WithdrawAsync(_taylor, sent.InvitationId, Token);

        await AssertNothingHappenedAsync();
        Assert.Null(await Store.OpenAsync(_morgan, sent.Code, Token));
        Assert.Empty((await Store.ListAsync(_morgan, Token)).Received);
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.ConfirmAsync(_taylor, sent.InvitationId, Token));
    }

    [Fact]
    public async Task SomebodyNew_NeedsTheWholeCode()
    {
        var sent = await InviteNewAsync(_crew);
        var wrong = InvitationCode.Create(sent.InvitationId);

        Assert.Null(await Store.OpenAsync(_morgan, wrong, Token));
        Assert.Null(await Store.OpenAsync(_morgan, "not a code", Token));
        Assert.Null(await Store.OpenAsync(_morgan, null, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, sent.InvitationId, wrong, joinGroup: false, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, sent.InvitationId, null, joinGroup: false, Token));
    }

    [Fact]
    public async Task FirstChoice_IsFinal()
    {
        var sent = await InviteMorganAsync(_crew);
        await AcceptAsync(_morgan, sent, join: false, code: null);

        // The other message has the same link. Opening it shows the recorded choice.
        Assert.Equal((InvitationStatus.Accepted, false), Outcome((await Store.OpenAsync(_morgan, sent.Code, Token))!));
        Assert.Equal((InvitationStatus.Accepted, false), Outcome(await AcceptAsync(_morgan, sent, join: true)));
        await AssertMembersAsync(["Sam", "Taylor"]);

        // A friendship that ended later doesn't come back with an old link either.
        var friendship = (await Friends.ListAsync(_morgan, Token)).Single(friend => friend.DisplayName == "Taylor").FriendshipId;
        await Friends.RemoveAsync(_morgan, friendship, Token);
        await AcceptAsync(_morgan, sent, join: true);
        Assert.False(await AreFriendsAsync(_taylor, _morgan));
    }

    [Fact]
    public async Task AcceptingAtTheSameMoment_MakesOneFriendshipAndOneMembership()
    {
        var sent = await InviteMorganAsync(_crew);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(number => AcceptAsync(_morgan, sent, join: number % 2 == 0)));

        Assert.Single(results.Select(Outcome).Distinct());
        Assert.Single(await Friends.ListAsync(_taylor, Token), friend => friend.DisplayName == "Morgan Reed");
        await AssertMembersAsync(results[0].JoinsGroup ? ["Morgan Reed", "Sam", "Taylor"] : ["Sam", "Taylor"]);
    }

    [Fact]
    public async Task TwoPeopleWithOneLink_OnlyOneClaimsIt()
    {
        var sent = await InviteNewAsync(_crew);
        var people = Enumerable.Range(0, 6).Select(number => Invent($"Person {number}")).ToList();

        var results = await Task.WhenAll(people.Select(person => Store.AcceptAsync(person, sent.InvitationId, sent.Code, joinGroup: true, Token)));

        Assert.Single(results.OfType<AcceptInvitationResult.Done>());
        Assert.Equal(5, results.OfType<AcceptInvitationResult.Unusable>().Count());
    }

    [Fact]
    public async Task ExpiredInvitation_CannotBeUsed()
    {
        var known = await InviteMorganAsync(_crew);
        var open = await InviteNewAsync(groupId: null);

        _clock.Now += TimeSpan.FromDays(7);

        Assert.Null(await Store.OpenAsync(_morgan, known.Code, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, known.InvitationId, known.Code, joinGroup: true, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, open.InvitationId, open.Code, joinGroup: false, Token));
        Assert.Empty((await Store.ListAsync(_taylor, Token)).Sent);
        Assert.Empty((await Store.ListAsync(_morgan, Token)).Received);
        await AssertNothingHappenedAsync();
    }

    [Fact]
    public async Task WithdrawnInvitation_CannotBeUsed()
    {
        var sent = await InviteMorganAsync(_crew);

        await Store.WithdrawAsync(_morgan, sent.InvitationId, Token);
        Assert.Single((await Store.ListAsync(_taylor, Token)).Sent);
        await Store.WithdrawAsync(_taylor, sent.InvitationId, Token);

        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, sent.InvitationId, sent.Code, joinGroup: true, Token));
        await AssertNothingHappenedAsync();
    }

    [Theory]
    [InlineData("policy")]
    [InlineData("left")]
    [InlineData("rejoined")]
    [InlineData("gone")]
    public async Task GroupThatCannotBeOfferedAnyMore_NeedsANewDecision(string change)
    {
        var sent = await InviteMorganAsync(_crew);
        await ChangeAsync(change);

        var seen = (await Store.OpenAsync(_morgan, sent.Code, Token))!;
        Assert.Equal(new OfferedGroup("Crew", IsAvailable: false), seen.Group);
        Assert.IsType<AcceptInvitationResult.GroupUnavailable>(await Store.AcceptAsync(_morgan, sent.InvitationId, null, joinGroup: true, Token));
        Assert.False(await AreFriendsAsync(_taylor, _morgan));

        Assert.Equal((InvitationStatus.Accepted, false), Outcome(await AcceptAsync(_morgan, sent, join: false)));
        Assert.True(await AreFriendsAsync(_taylor, _morgan));
        Assert.Empty(await Groups.ListAsync(_morgan, Token));
    }

    [Fact]
    public async Task GroupThatIsGoneWhenTheSenderConfirms_AsksThePersonAgain()
    {
        var sent = await InviteNewAsync(_crew);
        await AcceptAsync(_morgan, sent, join: true);
        await ChangeAsync("policy");

        Assert.IsType<AcceptInvitationResult.GroupUnavailable>(await Store.ConfirmAsync(_taylor, sent.InvitationId, Token));

        await AssertNothingHappenedAsync();
        var seen = Assert.Single((await Store.ListAsync(_morgan, Token)).Received);
        Assert.Equal((InvitationStatus.Open, false, false), (seen.Status, seen.Group!.IsAvailable, seen.NeedsConfirmation));

        // The sender has confirmed Morgan, so the link works for nobody else, and no second confirmation is needed.
        Assert.Null(await Store.OpenAsync(Invent("Stranger"), sent.Code, Token));
        Assert.Equal(InvitationStatus.Accepted, (await AcceptAsync(_morgan, sent, join: false)).Status);
        Assert.True(await AreFriendsAsync(_taylor, _morgan));
    }

    [Fact]
    public async Task OwnerOnly_KeepsMembersFromOfferingTheGroup()
    {
        await Rules.SaveAsync(_sam, _crew, new GroupSettings(AppInvitePolicy.OwnerOnly), Token);
        var second = await CreateGroupAsync(_taylor, "Book club");

        Assert.Equal([second], (await Rules.ListAsync(_taylor, Token)).Select(group => group.GroupId));
        Assert.Equal([_crew], (await Rules.ListAsync(_sam, Token)).Select(group => group.GroupId));
        Assert.IsType<CreateInvitationResult.GroupNotAllowed>(await CreateAsync(_taylor, New(_crew)));
        Assert.IsType<CreateInvitationResult.Created>(await CreateAsync(_taylor, New(second)));
        Assert.IsType<CreateInvitationResult.Created>(await CreateAsync(_sam, New(_crew)));
        Assert.IsType<CreateInvitationResult.GroupNotAllowed>(await CreateAsync(Invent("Stranger"), New(_crew)));
    }

    [Fact]
    public async Task Policy_IsTheOwnersAloneAndStartsStrict()
    {
        var group = await CreateGroupAsync(_taylor, "Strict");

        Assert.Equal(AppInvitePolicy.OwnerOnly, (await Rules.ReadAsync(_taylor, group, Token))!.AppInvites);
        Assert.False(await Rules.SaveAsync(_taylor, _crew, new GroupSettings(AppInvitePolicy.OwnerOnly), Token));
        Assert.Null(await Rules.SaveAsync(_morgan, _crew, new GroupSettings(AppInvitePolicy.OwnerOnly), Token));
        Assert.Null(await Rules.ReadAsync(_morgan, _crew, Token));
        Assert.Equal(AppInvitePolicy.AllMembers, (await Rules.ReadAsync(_taylor, _crew, Token))!.AppInvites);
    }

    [Fact]
    public async Task Friend_CanBeInvitedIntoAGroupAndStaysOneFriend()
    {
        var sent = Assert.IsType<CreateInvitationResult.Created>(
            await CreateAsync(_taylor, new CreateInvitationRequest(_crew, null, _julesFriendship, null))).Invitation;

        await AcceptAsync(_jules, sent, join: true, code: null);

        Assert.Equal(_julesFriendship, Assert.Single(await Friends.ListAsync(_taylor, Token)).FriendshipId);
        await AssertMembersAsync(["Jules", "Sam", "Taylor"]);
    }

    [Fact]
    public async Task Member_KeepsTheirStayWhenInvitedAgain()
    {
        await JoinAsync(_morgan, _crew);
        var before = (await Groups.FindAsync(_sam, _crew, Token))!.Members;
        var sent = await InviteMorganAsync(_crew);

        await AcceptAsync(_morgan, sent, join: true, code: null);

        Assert.Equal(before, (await Groups.FindAsync(_sam, _crew, Token))!.Members);
    }

    [Fact]
    public async Task Block_StopsAnInvitationWithoutSayingSo()
    {
        var known = await InviteMorganAsync(_crew);
        var open = await InviteNewAsync(_crew);
        var waiting = await InviteNewAsync(_crew);
        await AcceptAsync(_morgan, waiting, join: true);
        var person = (await Friends.BrowseAsync(_taylor, _julesFriendship, "Morgan", Token))!.People.Single().PersonId;
        await Friends.BlockAsync(_taylor, person, _julesFriendship, Token);

        Assert.Null(await Store.OpenAsync(_morgan, known.Code, Token));
        Assert.Empty((await Store.ListAsync(_morgan, Token)).Received);
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, known.InvitationId, null, joinGroup: true, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.AcceptAsync(_morgan, open.InvitationId, open.Code, joinGroup: true, Token));
        Assert.IsType<AcceptInvitationResult.Unusable>(await Store.ConfirmAsync(_taylor, waiting.InvitationId, Token));
        Assert.IsType<CreateInvitationResult.PersonNotFound>(
            await CreateAsync(_taylor, new CreateInvitationRequest(null, null, _julesFriendship, person)));
        await AssertNothingHappenedAsync();
    }

    [Fact]
    public async Task PrivateList_StopsAnInvitationToSomebodyInIt()
    {
        var person = (await Friends.BrowseAsync(_taylor, _julesFriendship, "Morgan", Token))!.People.Single().PersonId;
        await Friends.SaveSettingsAsync(_jules, new FriendSettings(ShowInFriendsLists: true, ShareFriendsList: false), Token);

        Assert.IsType<CreateInvitationResult.PersonNotFound>(
            await CreateAsync(_taylor, new CreateInvitationRequest(null, null, _julesFriendship, person)));
    }

    [Fact]
    public async Task Retry_ReturnsTheSameInvitationAndAnotherRequestIsRefused()
    {
        var id = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Store.CreateAsync(_taylor, id, New(_crew), Token)));

        Assert.Single(results.Cast<CreateInvitationResult.Created>().Select(created => created.Invitation.Code).Distinct());
        Assert.Single((await Store.ListAsync(_taylor, Token)).Sent);
        Assert.IsType<CreateInvitationResult.IdentifierReused>(await Store.CreateAsync(_taylor, id, New(null), Token));
        Assert.IsType<CreateInvitationResult.IdentifierReused>(await Store.CreateAsync(_sam, id, New(_crew), Token));
    }

    [Fact]
    public async Task SamePersonAndGroup_CanHaveOneUnfinishedInvitation()
    {
        var sent = await InviteMorganAsync(_crew);
        var person = (await Friends.BrowseAsync(_taylor, _julesFriendship, "Morgan", Token))!.People.Single().PersonId;
        var again = new CreateInvitationRequest(_crew, null, _julesFriendship, person);

        Assert.IsType<CreateInvitationResult.AlreadyInvited>(await CreateAsync(_taylor, again));
        await Store.WithdrawAsync(_taylor, sent.InvitationId, Token);
        Assert.IsType<CreateInvitationResult.Created>(await CreateAsync(_taylor, again));
    }

    private static Caller Invent(string name) => new($"test-{Guid.NewGuid():N}", name);

    private static CreateInvitationRequest New(Guid? groupId) => new(groupId, "Somebody new", null, null);

    private static (InvitationStatus Status, bool JoinsGroup) Outcome(ReceivedInvitation invitation) => (invitation.Status, invitation.JoinsGroup);

    private Task<CreateInvitationResult> CreateAsync(Caller sender, CreateInvitationRequest request) =>
        Store.CreateAsync(sender, Guid.NewGuid(), request, Token);

    private async Task<SentInvitation> InviteNewAsync(Guid? groupId) =>
        Assert.IsType<CreateInvitationResult.Created>(await CreateAsync(_taylor, New(groupId))).Invitation;

    // Taylor finds Morgan in Jules's list, so the invitation is for Morgan's account.
    private async Task<SentInvitation> InviteMorganAsync(Guid? groupId)
    {
        var person = (await Friends.BrowseAsync(_taylor, _julesFriendship, "Morgan", Token))!.People.Single();
        var request = new CreateInvitationRequest(groupId, null, _julesFriendship, person.PersonId);
        return Assert.IsType<CreateInvitationResult.Created>(await CreateAsync(_taylor, request)).Invitation;
    }

    private Task<ReceivedInvitation> AcceptAsync(Caller person, SentInvitation sent, bool join) => AcceptAsync(person, sent, join, sent.Code);

    private async Task<ReceivedInvitation> AcceptAsync(Caller person, SentInvitation sent, bool join, string? code) =>
        Assert.IsType<AcceptInvitationResult.Done>(await Store.AcceptAsync(person, sent.InvitationId, code, join, Token)).Invitation;

    private async Task<Guid> ConnectAsync(Caller one, Caller other) =>
        Assert.IsType<ConnectResult.Friends>(await Friends.ConnectAsync(one, other, Token)).FriendshipId;

    private async Task<bool> AreFriendsAsync(Caller one, Caller other) =>
        (await Friends.ListAsync(one, Token)).Any(friend => friend.DisplayName == other.DisplayName)
        && (await Friends.ListAsync(other, Token)).Any(friend => friend.DisplayName == one.DisplayName);

    private async Task<Guid> CreateGroupAsync(Caller owner, string name) =>
        Assert.IsType<CreateGroupResult.Created>(await Groups.CreateAsync(owner, Guid.NewGuid(), name, Token)).Group.GroupId;

    private async Task JoinAsync(Caller person, Guid groupId) => await server.Database.TransactWriteItemsAsync(
        new() { TransactItems = [.. await Groups.PrepareJoinAsync(person, groupId, Token)] }, Token);

    private async Task ChangeAsync(string change)
    {
        if (change == "policy")
        {
            await Rules.SaveAsync(_sam, _crew, new GroupSettings(AppInvitePolicy.OwnerOnly), Token);
            return;
        }

        var key = change == "gone" ? TableKeys.Group(_crew) : TableKeys.Member(_crew, _taylor.AccountId);
        await server.Database.DeleteItemAsync(server.Table, key, Token);
        if (change == "rejoined")
        {
            await JoinAsync(_taylor, _crew);
        }
    }

    private async Task AssertMembersAsync(string[] names) =>
        Assert.Equal(names, (await Groups.FindAsync(_sam, _crew, Token))!.Members.Select(member => member.DisplayName));

    private async Task AssertNothingHappenedAsync()
    {
        Assert.False(await AreFriendsAsync(_taylor, _morgan));
        Assert.Empty(await Groups.ListAsync(_morgan, Token));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
