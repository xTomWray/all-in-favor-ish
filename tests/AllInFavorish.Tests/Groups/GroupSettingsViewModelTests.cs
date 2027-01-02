using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Invitations;
using AllInFavorish.Tests.Invitations;

namespace AllInFavorish.Tests.Groups;

public sealed class GroupSettingsViewModelTests
{
    private readonly StubInvitationService _service = new();
    private readonly GroupSettingsViewModel _viewModel;
    private readonly StubGroups _groups = new();

    public GroupSettingsViewModelTests() => _viewModel = new GroupSettingsViewModel(_service, _groups);

    [Fact]
    public async Task OwnersChoice_IsSavedAtOnce()
    {
        await OpenAsync(GroupRole.Owner);
        Assert.True(_viewModel.IsOwner);
        Assert.False(_viewModel.MembersMayInvite);

        _viewModel.MembersMayInvite = true;

        Assert.Equal(new GroupSettings(AppInvitePolicy.AllMembers), _service.Settings);
        Assert.False(_viewModel.HasError);
    }

    [Fact]
    public async Task UnsavedChoice_GoesBack()
    {
        await OpenAsync(GroupRole.Owner);
        _service.Failure = new HttpRequestException();
        _viewModel.MembersMayInvite = true;
        Assert.False(_viewModel.MembersMayInvite);
        Assert.Equal("Your choice couldn't be saved. Try again when you're online.", _viewModel.ErrorText);

        _service.Failure = null;
        _service.CanSaveSettings = false;
        _viewModel.MembersMayInvite = true;
        Assert.False(_viewModel.MembersMayInvite);
        Assert.Equal("Only the group's owner can change this.", _viewModel.ErrorText);
    }

    [Fact]
    public async Task SomebodyElse_OnlyReads()
    {
        await OpenAsync(GroupRole.Member);
        Assert.False(_viewModel.IsOwner);
        Assert.Equal("Only the owner can offer this group when they invite somebody.", _viewModel.PolicyText);

        _service.Settings = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal(InvitationsState.Unusable, _viewModel.State);
    }

    [Fact]
    public async Task Owner_HandsOverAndThenLeaves()
    {
        await OpenAsync(GroupRole.Owner);
        Assert.Equal(["Blair", "Sam"], _viewModel.Others.Select(member => member.DisplayName));
        Assert.True(_viewModel.HasOthers);
        Assert.False(_viewModel.CanLeave);
        Assert.Equal("You own this group. Make somebody else the owner before you leave.", _viewModel.LeaveText);

        await _viewModel.TransferCommand.ExecuteAsync(_viewModel.Others[0]);

        Assert.False(_viewModel.IsOwner);
        Assert.False(_viewModel.HasOthers);
        Assert.True(_viewModel.CanLeave);
        Assert.False(_viewModel.IsDone);

        await _viewModel.LeaveCommand.ExecuteAsync(null);

        Assert.True(_viewModel.IsDone);
        Assert.Empty(_groups.Saved);
    }

    [Fact]
    public async Task LastMember_IsToldThatTheGroupCloses()
    {
        await OpenAsync(GroupRole.Owner);

        await _viewModel.RemoveCommand.ExecuteAsync(_viewModel.Others[0]);
        Assert.Equal("Sam", Assert.Single(_viewModel.Others).DisplayName);
        await _viewModel.RemoveCommand.ExecuteAsync(_viewModel.Others[0]);

        Assert.True(_viewModel.CanLeave);
        Assert.Equal("You're the only member, so the group closes when you leave.", _viewModel.LeaveText);
    }

    [Fact]
    public async Task Offline_NothingChangesAndThePersonIsTold()
    {
        await OpenAsync(GroupRole.Member);
        _groups.Failure = new HttpRequestException();

        await _viewModel.LeaveCommand.ExecuteAsync(null);

        Assert.False(_viewModel.IsDone);
        Assert.Equal("You couldn't leave the group. Try again when you're online.", _viewModel.ErrorText);
        Assert.Single(_groups.Saved);
    }

    [Fact]
    public async Task Refusal_ShowsWhatTheGroupIsNow()
    {
        await OpenAsync(GroupRole.Owner);
        var blair = _viewModel.Others[0];
        _groups.Served = With(GroupRole.Member, "Sam");
        _groups.Refuses = true;

        await _viewModel.TransferCommand.ExecuteAsync(blair);

        Assert.Equal("Blair couldn't be made the owner. The group has changed in the meantime.", _viewModel.ErrorText);
        Assert.False(_viewModel.IsOwner);
        Assert.Equal("Sam", Assert.Single(_viewModel.Others).DisplayName);
    }

    [Fact]
    public async Task OwnerWhoWasRemovedMeanwhile_LeavesTheScreen()
    {
        await OpenAsync(GroupRole.Owner);
        _groups.Served = null;
        _groups.Refuses = true;

        await _viewModel.RemoveCommand.ExecuteAsync(_viewModel.Others[0]);

        Assert.True(_viewModel.IsDone);
        Assert.Empty(_groups.Saved);
    }

    private static GroupDetails With(GroupRole role, params string[] others) => new(
        StubGroups.Crew,
        "Weekend Crew",
        role,
        [new GroupMember(StubGroups.Own, "Taylor", role, true), .. others.Select(name => new GroupMember(Guid.NewGuid(), name, GroupRole.Member, false))]);

    private Task OpenAsync(GroupRole role)
    {
        var group = With(role, "Blair", "Sam");
        _groups.Served = group;
        _groups.Saved = [group];
        return _viewModel.OpenAsync(group);
    }

    // The service's one group, and the phone's copy of it.
    private sealed class StubGroups : IGroupSession, IGroupService, IGroupStore
    {
        public static readonly Guid Crew = Guid.NewGuid();
        public static readonly Guid Own = Guid.NewGuid();

        public GroupDetails? Served { get; set; }

        public IReadOnlyList<GroupDetails> Saved { get; set; } = [];

        public Exception? Failure { get; set; }

        public bool Refuses { get; set; }

        public Task<GroupRepository?> OpenGroupsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<GroupRepository?>(new GroupRepository(this, this));

        public Task<IReadOnlyList<GroupSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<GroupSummary>>(
            Served is { } group ? [new GroupSummary(group.GroupId, group.Name, group.Role)] : []);

        public Task<GroupDetails?> FindAsync(Guid groupId, CancellationToken cancellationToken) => Task.FromResult(Served);

        public Task EndMembershipAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            Served = membershipId == Own ? null : Served! with { Members = [.. Served.Members.Where(member => member.MembershipId != membershipId)] };
            return Task.CompletedTask;
        }

        public Task TransferAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            Served = Served! with
            {
                Role = GroupRole.Member,
                Members = [.. Served.Members.Select(member => member with { Role = member.MembershipId == membershipId ? GroupRole.Owner : GroupRole.Member })],
            };
            return Task.CompletedTask;
        }

        public GroupsSnapshot Read() => new([.. Saved.Select(group => new LocalGroup(group, IsCurrent: true))], null);

        public void Replace(IReadOnlyList<GroupDetails> groups) => Saved = groups;

        public Task<GroupDetails> CreateAsync(CreateGroupRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Switch(Guid groupId) => throw new NotSupportedException();

        public CreateGroupRequest BeginCreation(string name) => throw new NotSupportedException();

        public void CompleteCreation(GroupDetails group) => throw new NotSupportedException();

        public void AbandonCreation() => throw new NotSupportedException();

        private void ThrowIfFailing()
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            if (Refuses)
            {
                throw new GroupRefusedException();
            }
        }
    }
}
