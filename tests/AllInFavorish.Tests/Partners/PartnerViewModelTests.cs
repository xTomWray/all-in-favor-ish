using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Partners;
using AllInFavorish.Core.Partners;

namespace AllInFavorish.Tests.Partners;

public sealed class PartnerViewModelTests : IDisposable
{
    private static readonly GroupMember Jules = new(Guid.NewGuid(), "Jules", GroupRole.Member, IsYou: false);
    private static readonly GroupMember Sam = new(Guid.NewGuid(), "Sam", GroupRole.Owner, IsYou: false);

    private readonly StubService _service = new();
    private readonly PartnerViewModel _viewModel;

    public PartnerViewModelTests()
    {
        _viewModel = new PartnerViewModel(_service);
        _viewModel.Open(Guid.NewGuid());
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task People_AreThoseWhoCanBeAsked()
    {
        await _viewModel.ActivateAsync();

        Assert.Equal(["Jules", "Sam"], _viewModel.People.Select(member => member.DisplayName));
        Assert.False(_viewModel.HasAsks);
        Assert.False(_viewModel.HasChosen);
        Assert.Equal("Nobody is shown as your partner", _viewModel.ChoiceText);
    }

    [Fact]
    public async Task Asking_WaitsForTheOtherPersonAndCanBeTakenBack()
    {
        await _viewModel.ActivateAsync();

        await _viewModel.AskCommand.ExecuteAsync(Sam);
        Assert.Equal("You asked Sam. You're shown together once they accept.", _viewModel.ChoiceText);
        Assert.Equal("Take back", _viewModel.EndText);
        Assert.False(_viewModel.HasPeople);

        await _viewModel.EndCommand.ExecuteAsync(null);
        Assert.False(_viewModel.HasChosen);
        Assert.True(_viewModel.HasPeople);
    }

    [Fact]
    public async Task Accepting_MakesACoupleThatCanEnd()
    {
        _service.AskedBy = Jules;
        await _viewModel.ActivateAsync();
        Assert.Equal(["Jules"], _viewModel.Asks.Select(member => member.DisplayName));
        Assert.Equal(["Sam"], _viewModel.People.Select(member => member.DisplayName));

        await _viewModel.AcceptCommand.ExecuteAsync(_viewModel.Asks[0]);
        Assert.Equal("You and Jules are shown as partners", _viewModel.ChoiceText);
        Assert.Equal("Stop showing us together", _viewModel.EndText);
        Assert.False(_viewModel.HasAsks);

        await _viewModel.EndCommand.ExecuteAsync(null);
        Assert.False(_viewModel.HasChosen);
    }

    [Fact]
    public async Task Declining_RemovesTheQuestion()
    {
        _service.AskedBy = Jules;
        await _viewModel.ActivateAsync();

        await _viewModel.DeclineCommand.ExecuteAsync(_viewModel.Asks[0]);

        Assert.False(_viewModel.HasAsks);
        Assert.False(_viewModel.HasChosen);
    }

    [Fact]
    public async Task AcceptingWithAnotherChoice_SaysWhatToDoFirst()
    {
        _service.AskedBy = Jules;
        _service.Chosen = Sam;
        await _viewModel.ActivateAsync();

        await _viewModel.AcceptCommand.ExecuteAsync(_viewModel.Asks[0]);

        Assert.Equal("You already chose Sam. End that first, then accept Jules.", _viewModel.ErrorText);
        Assert.Equal(Sam, _service.Chosen);
    }

    [Fact]
    public async Task RefusedOrLostChange_KeepsTheChoiceAndSaysSo()
    {
        await _viewModel.ActivateAsync();

        _service.Refuses = true;
        await _viewModel.AskCommand.ExecuteAsync(Sam);
        Assert.Equal("Sam couldn't be asked. Check the names and try again.", _viewModel.ErrorText);

        _service.Failure = new HttpRequestException();
        await _viewModel.AskCommand.ExecuteAsync(Sam);
        Assert.Equal("This couldn't be saved. Try again when you're online.", _viewModel.ErrorText);
        Assert.False(_viewModel.HasChosen);
        Assert.True(_viewModel.IsReady);
    }

    [Fact]
    public async Task OfflineRemovedOrSignedOut_HidesEverything()
    {
        await _viewModel.ActivateAsync();

        _service.Failure = new HttpRequestException();
        await _viewModel.ActivateAsync();
        Assert.Equal(PartnerState.Unavailable, _viewModel.State);
        Assert.Empty(_viewModel.People);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.True(_viewModel.IsReady);

        _service.IsMember = false;
        await _viewModel.ActivateAsync();
        Assert.Equal(PartnerState.NotAMember, _viewModel.State);

        _service.IsSignedIn = false;
        await _viewModel.ActivateAsync();
        Assert.Equal(PartnerState.SignedOut, _viewModel.State);
    }

    /// <summary>A service in memory for one group, in which Taylor is signed in.</summary>
    private sealed class StubService : IPartnerService, IPartnerSession
    {
        private static readonly GroupMember Taylor = new(Guid.NewGuid(), "Taylor", GroupRole.Member, IsYou: true);

        public bool IsSignedIn { get; set; } = true;

        public bool IsMember { get; set; } = true;

        public bool Refuses { get; set; }

        public Exception? Failure { get; set; }

        public GroupMember? Chosen { get; set; }

        public GroupMember? AskedBy { get; set; }

        private bool IsCouple => Chosen is not null && Chosen == AskedBy;

        public Task<IPartnerService?> OpenPartnersAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IPartnerService?>(IsSignedIn ? this : null);

        public Task<GroupPartner?> FindAsync(Guid groupId, CancellationToken cancellationToken) => AnswerAsync(IsMember
            ? new GroupPartner(Chosen?.DisplayName, IsCouple, [.. new[] { Jules, Sam, Taylor }.Select(Show)])
            : null);

        public async Task<bool> AskAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
        {
            await AnswerAsync(true);
            if (!Refuses)
            {
                Chosen = membershipId == Jules.MembershipId ? Jules : Sam;
            }

            return !Refuses;
        }

        public async Task DeclineAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
        {
            await AnswerAsync(true);
            AskedBy = null;
        }

        public async Task EndAsync(CancellationToken cancellationToken)
        {
            await AnswerAsync(true);
            AskedBy = IsCouple ? null : AskedBy;
            Chosen = null;
        }

        private GroupMember Show(GroupMember member) => member == AskedBy
            ? member with { AsksYou = !IsCouple, PartnerId = IsCouple ? Taylor.MembershipId : null }
            : member;

        private Task<T> AnswerAsync<T>(T answer) => Failure is null ? Task.FromResult(answer) : Task.FromException<T>(Failure);
    }
}
