using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Events;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Groups;

public sealed class GroupsViewModelTests : IDisposable
{
    private static readonly GroupDetails Chess = Group("Chess", GroupRole.Owner);
    private static readonly GroupDetails Crew = Group("Weekend Crew", GroupRole.Member, new GroupMember(Guid.NewGuid(), "Sam Pike", GroupRole.Owner, false));

    private readonly MemoryStore _store = new();
    private readonly StubService _service = new();
    private readonly StubSession _session = new();
    private readonly GroupsViewModel _viewModel;

    public GroupsViewModelTests()
    {
        _session.Repository = new GroupRepository(_store, _service);
        _viewModel = new GroupsViewModel(_session, new DirectDispatcher());
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Groups_ShowNameOwnRoleAndMembers()
    {
        _service.Groups = [Chess, Crew];

        await _viewModel.ActivateAsync();

        Assert.Equal(GroupsState.Ready, _viewModel.State);
        Assert.Equal(["Chess", "Weekend Crew"], _viewModel.Items.Select(item => item.Group.Name));
        Assert.Equal(["You own this group", "You're a member"], _viewModel.Items.Select(item => item.RoleText));
        Assert.Equal(["Taylor North (you)", "Sam Pike (owner)"], _viewModel.Items[1].Members.Select(row => row.Summary));
        Assert.False(_viewModel.IsOutdated);
    }

    [Fact]
    public async Task Partners_ShareARowInTheOrderOfTheService()
    {
        var (tom, kaleigh) = (Guid.NewGuid(), Guid.NewGuid());
        _service.Groups =
        [
            Group(
                "Couples",
                GroupRole.Member,
                new(tom, "Tom", GroupRole.Owner, false, PartnerId: kaleigh),
                new(kaleigh, "Kaleigh", GroupRole.Member, false, PartnerId: tom),
                new(Guid.NewGuid(), "Zoe", GroupRole.Member, false, AsksYou: true)),
        ];

        await _viewModel.ActivateAsync();

        var item = Assert.Single(_viewModel.Items);
        Assert.Equal([new("Taylor North (you)", null), new("Tom (owner)", "Kaleigh"), new("Zoe", null)], item.Members);
        Assert.Equal("Tom (owner) and Kaleigh, partners", item.Members[1].Summary);
        Assert.Equal("Zoe asks to be shown as your partner", item.AskText);
        Assert.Equal(item.IsCurrent, item.HasAsk);
    }

    [Fact]
    public async Task Switch_MovesTheCurrentMark_AndWorksOffline()
    {
        _service.Groups = [Chess, Crew];
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();
        var crew = _viewModel.Items[1];

        await _viewModel.SwitchCommand.ExecuteAsync(crew);

        Assert.True(crew.IsCurrent);
        Assert.False(_viewModel.Items[0].IsCurrent);
        Assert.Equal("Weekend Crew, You're a member, current group", crew.Summary);
        Assert.Empty(crew.Hint);
    }

    [Fact]
    public async Task Offline_ShowsTheSavedGroupsAndSaysSo()
    {
        _store.Replace([Crew]);
        _service.Failure = new HttpRequestException();

        await _viewModel.ActivateAsync();

        Assert.Equal("Weekend Crew", Assert.Single(_viewModel.Items).Group.Name);
        Assert.True(_viewModel.IsOutdated);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.Empty(_viewModel.Items);
        Assert.Equal(GroupsState.Empty, _viewModel.State);
        Assert.False(_viewModel.IsOutdated);
    }

    [Fact]
    public async Task NewGroup_IsShownAsCurrentAndTheFieldIsCleared()
    {
        await _viewModel.ActivateAsync();
        _viewModel.NewName = "  Hikers ";

        await _viewModel.CreateCommand.ExecuteAsync(null);

        var item = Assert.Single(_viewModel.Items);
        Assert.Equal("Hikers", item.Group.Name);
        Assert.True(item.IsCurrent);
        Assert.Empty(_viewModel.NewName);
        Assert.False(_viewModel.HasError);
    }

    [Fact]
    public async Task LostAnswer_IsRetriedAsTheSameGroup()
    {
        await _viewModel.ActivateAsync();
        _viewModel.NewName = "Hikers";
        _service.LoseNextAnswer = true;

        await _viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Contains("couldn't confirm", _viewModel.ErrorText, StringComparison.Ordinal);
        Assert.Equal("Hikers", _viewModel.NewName);

        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Single(_service.Groups);
        Assert.Single(_viewModel.Items);
        Assert.Null(_viewModel.ErrorText);
    }

    [Fact]
    public async Task LostAnswer_IsOfferedAgainAfterARestart()
    {
        _store.BeginCreation("Hikers");
        _service.Failure = new HttpRequestException();

        await _viewModel.ActivateAsync();

        Assert.Equal("Hikers", _viewModel.NewName);
        Assert.Contains("couldn't confirm", _viewModel.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LostAnswer_IsSettledWhenTheGroupAppears()
    {
        await _viewModel.ActivateAsync();
        _viewModel.NewName = "Hikers";
        _service.LoseNextAnswer = true;
        await _viewModel.CreateCommand.ExecuteAsync(null);

        await _viewModel.RetryCommand.ExecuteAsync(null);

        Assert.Equal("Hikers", Assert.Single(_viewModel.Items).Group.Name);
        Assert.Empty(_viewModel.NewName);
        Assert.Null(_viewModel.ErrorText);
    }

    [Fact]
    public async Task Refusal_AsksForAnotherName()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new GroupRefusedException();
        _viewModel.NewName = "Hikers";

        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Equal("This group couldn't be created. Try another name.", _viewModel.ErrorText);
        Assert.Null(_store.Read().UnconfirmedName);
    }

    [Theory]
    [InlineData("  ", "Give your group a name.")]
    [InlineData("123456789012345678901234567890123456789012345678901", "Use at most 50 characters.")]
    public async Task UnusableName_IsNotSent(string name, string error)
    {
        await _viewModel.ActivateAsync();
        _viewModel.NewName = name;

        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.Equal(error, _viewModel.ErrorText);
        Assert.Empty(_service.Groups);
    }

    [Fact]
    public async Task ListThatWasRequestedBeforeACreation_DoesNotHideTheNewGroup()
    {
        var repository = _session.Repository!;
        var gate = new TaskCompletionSource();
        _service.ListGate = gate.Task;
        var refresh = repository.RefreshAsync(TestContext.Current.CancellationToken);
        await repository.CreateAsync("Hikers");

        gate.SetResult();
        await refresh;

        Assert.Equal("Hikers", Assert.Single(_store.Read().Groups).Group.Name);
    }

    [Fact]
    public async Task OtherAccount_ReplacesGroupsAndTypedText()
    {
        _service.Groups = [Crew];
        await _viewModel.ActivateAsync();
        _viewModel.NewName = "Half typed";
        _viewModel.Deactivate();
        _session.Repository = new GroupRepository(new MemoryStore(), new StubService { Groups = [Chess] });

        await _viewModel.ActivateAsync();

        Assert.Equal("Chess", Assert.Single(_viewModel.Items).Group.Name);
        Assert.Empty(_viewModel.NewName);
    }

    [Fact]
    public async Task NobodySignedIn_OffersNothing()
    {
        using var viewModel = new GroupsViewModel(new SignedOutSession(), new DirectDispatcher());

        await viewModel.ActivateAsync();

        Assert.Equal("Sign in to see your groups", viewModel.StateText);
        Assert.False(viewModel.CanAdd);
    }

    [Fact]
    public async Task UnreadableStore_IsLockedAndCanBeRetried()
    {
        _store.Failure = new InvalidOperationException();
        await _viewModel.ActivateAsync();
        Assert.Equal(GroupsState.Locked, _viewModel.State);

        _store.Failure = null;
        _service.Groups = [Crew];
        await _viewModel.RetryCommand.ExecuteAsync(null);

        Assert.Equal(GroupsState.Ready, _viewModel.State);
    }

    private static GroupDetails Group(string name, GroupRole role, params GroupMember[] others) =>
        new(Guid.NewGuid(), name, role, [new GroupMember(Guid.NewGuid(), "Taylor North", role, true), .. others]);

    private sealed class DirectDispatcher : IUiDispatcher
    {
        private readonly Lock _gate = new();

        // The app's screen thread also runs one update at a time.
        public void Post(Action action)
        {
            lock (_gate)
            {
                action();
            }
        }
    }

    private sealed class StubSession : IGroupSession
    {
        public GroupRepository? Repository { get; set; }

        public Task<GroupRepository?> OpenGroupsAsync(CancellationToken cancellationToken) => Task.FromResult(Repository);
    }

    private sealed class StubService : IGroupService
    {
        private readonly Dictionary<Guid, GroupDetails> _receipts = [];

        public List<GroupDetails> Groups { get; set; } = [];

        public Exception? Failure { get; set; }

        public bool LoseNextAnswer { get; set; }

        public Task ListGate { get; set; } = Task.CompletedTask;

        public async Task<IReadOnlyList<GroupSummary>> ListAsync(CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            var groups = Groups.Select(group => new GroupSummary(group.GroupId, group.Name, group.Role)).ToList();
            await ListGate;
            return groups;
        }

        public Task<GroupDetails?> FindAsync(Guid groupId, CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            return Task.FromResult(Groups.Find(group => group.GroupId == groupId));
        }

        public Task<GroupDetails> CreateAsync(CreateGroupRequest request, CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            if (!_receipts.TryGetValue(request.OperationId, out var group))
            {
                _receipts[request.OperationId] = group = Group(request.Name, GroupRole.Owner);
                Groups = [.. Groups, group];
            }

            if (LoseNextAnswer)
            {
                LoseNextAnswer = false;
                throw new HttpRequestException("The answer was lost.");
            }

            return Task.FromResult(group);
        }

        public Task EndMembershipAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task TransferAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken) => throw new NotSupportedException();

        private void ThrowIfFailing()
        {
            if (Failure is not null)
            {
                throw Failure;
            }
        }
    }

    // Follows the contract of the encrypted store, which has its own tests.
    private sealed class MemoryStore : IGroupStore
    {
        private List<GroupDetails> _groups = [];
        private CreateGroupRequest? _waiting;
        private Guid? _current;

        public Exception? Failure { get; set; }

        public GroupsSnapshot Read() => Failure is not null
            ? throw Failure
            : new([.. _groups.OrderBy(group => group.Name, StringComparer.Ordinal).Select(group => new LocalGroup(group, group.GroupId == _current))], _waiting?.Name);

        public void Replace(IReadOnlyList<GroupDetails> groups)
        {
            if (groups.Any(group => group.Name == _waiting?.Name && !_groups.Contains(group)))
            {
                _waiting = null;
            }

            _groups = [.. groups];
            _current = (_groups.Find(group => group.GroupId == _current) ?? _groups.FirstOrDefault())?.GroupId;
        }

        public void Switch(Guid groupId) => _current = groupId;

        public CreateGroupRequest BeginCreation(string name) =>
            _waiting = _waiting?.Name == name ? _waiting : new CreateGroupRequest(Guid.NewGuid(), name);

        public void CompleteCreation(GroupDetails group)
        {
            _waiting = null;
            _groups = [.. _groups.Where(known => known.GroupId != group.GroupId), group];
            _current = group.GroupId;
        }

        public void AbandonCreation() => _waiting = null;
    }
}
