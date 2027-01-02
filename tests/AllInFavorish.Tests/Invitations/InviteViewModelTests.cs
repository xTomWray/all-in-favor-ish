using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Invitations;
using AllInFavorish.Tests.Friends;

namespace AllInFavorish.Tests.Invitations;

public sealed class InviteViewModelTests
{
    private static readonly GroupDetails Crew = Details(StubInvitationService.Crew);

    private readonly StubInvitationService _service = new();
    private readonly InviteViewModel _viewModel;

    public InviteViewModelTests() => _viewModel = new InviteViewModel(_service, new StubFriendService());

    [Fact]
    public async Task Form_PreselectsTheGroupItWasOpenedFrom()
    {
        await _viewModel.OpenAsync(Crew, person: null);

        Assert.Equal(["No group", "Weekend Crew"], _viewModel.Groups.Select(group => group.Name));
        Assert.Equal("Weekend Crew", _viewModel.Group?.Name);
        Assert.False(_viewModel.HasGroupNote);

        _viewModel.NewName = "  Morgan ";
        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Equal(new CreateInvitationRequest(Crew.GroupId, "Morgan", null, null), Assert.Single(_service.Creations).Request);
        Assert.NotNull(_viewModel.Created);
    }

    [Fact]
    public async Task GroupThatMayNotBeOffered_LeavesNoGroupAndSaysWhy()
    {
        _service.Groups.Clear();
        await _viewModel.OpenAsync(Crew, person: null);

        Assert.Equal(GroupChoice.NoGroup, Assert.Single(_viewModel.Groups));
        Assert.Equal(GroupChoice.NoGroup, _viewModel.Group);
        Assert.StartsWith("Only the owner can offer “Weekend Crew”.", _viewModel.GroupNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PermissionWithdrawnMeanwhile_NeedsANewChoice()
    {
        await _viewModel.OpenAsync(Crew, person: null);
        _viewModel.NewName = "Morgan";
        _service.Groups.Clear();
        _service.Refusal = InvitationRefusal.GroupUnavailable;
        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Null(_viewModel.Group);
        Assert.Equal("You can't offer “Weekend Crew” any more. Choose again what to offer.", _viewModel.ErrorText);

        // Nothing is offered in its place until the person has chosen.
        _service.Refusal = null;
        await _viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Single(_service.Creations);
        Assert.Equal("Choose a group, or No group.", _viewModel.ErrorText);
    }

    [Fact]
    public async Task IncompleteForm_IsNotSent()
    {
        await _viewModel.OpenAsync(group: null, person: null);
        await _viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Write a name, so that you recognize the invitation later.", _viewModel.ErrorText);

        _viewModel.Person = _viewModel.People.Single(person => person.Name == "Jules Park");
        Assert.False(_viewModel.NeedsName);
        await _viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal("You and Jules Park are friends already, so choose a group.", _viewModel.ErrorText);
        Assert.Empty(_service.Creations);
    }

    [Fact]
    public async Task SomebodyInAFriendsList_CanBeInvitedWithoutAGroup()
    {
        var morgan = new InvitedPerson("Morgan Reed", Guid.NewGuid(), Guid.NewGuid());
        await _viewModel.OpenAsync(group: null, morgan);
        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Equal(
            new CreateInvitationRequest(null, null, morgan.FriendshipId, morgan.PersonId), Assert.Single(_service.Creations).Request);
    }

    [Fact]
    public async Task RepeatedRequest_IsTheSameInvitationUntilItChanges()
    {
        await _viewModel.OpenAsync(group: null, person: null);
        _viewModel.NewName = "Morgan";
        _service.Failure = new HttpRequestException();
        await _viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal("The invitation couldn't be made. Try again when you're online.", _viewModel.ErrorText);
        await _viewModel.CreateCommand.ExecuteAsync(null);
        _viewModel.NewName = "Dash";
        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Equal(_service.Creations[0].Id, _service.Creations[1].Id);
        Assert.NotEqual(_service.Creations[1].Id, _service.Creations[2].Id);
    }

    [Fact]
    public async Task SignedOutOrOffline_ShowsNoForm()
    {
        _service.IsSignedIn = false;
        await _viewModel.OpenAsync(Crew, person: null);
        Assert.Equal(InvitationsState.SignedOut, _viewModel.State);

        _service.IsSignedIn = true;
        _service.Failure = new HttpRequestException();
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.True(_viewModel.CanRetry);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal("Weekend Crew", _viewModel.Group?.Name);
    }

    private static GroupDetails Details(GroupSummary group) => new(group.GroupId, group.Name, group.Role, []);
}
