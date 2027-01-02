using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Tests.Invitations;

public sealed class ReceivedInvitationViewModelTests
{
    private readonly StubInvitationService _service = new();
    private readonly ReceivedInvitationViewModel _viewModel;

    public ReceivedInvitationViewModelTests() => _viewModel = Create();

    [Fact]
    public async Task Join_StartsCheckedAndOnlyAcceptSendsIt()
    {
        _service.Received.Add(StubInvitationService.FromTaylor());
        await _viewModel.OpenAsync(StubInvitationService.Code);

        Assert.Equal("Taylor invited you", _viewModel.Heading);
        Assert.Equal("Join Weekend Crew", _viewModel.JoinText);
        Assert.True(_viewModel.OffersJoin && _viewModel.JoinsGroup);
        Assert.Empty(_service.Acceptances);

        await _viewModel.AcceptCommand.ExecuteAsync(null);

        Assert.Equal((StubInvitationService.Code, true), Assert.Single(_service.Acceptances));
        Assert.Equal("You accepted. Once Taylor confirms that it's you, you're friends and you're in “Weekend Crew”.", _viewModel.ResultText);
        Assert.False(_viewModel.CanAccept || _viewModel.OffersJoin);
    }

    [Fact]
    public async Task ClearedJoin_StaysClearedInTheOtherMessageAndAfterSignIn()
    {
        _service.Received.Add(StubInvitationService.FromTaylor());
        await _viewModel.OpenAsync(StubInvitationService.Code);
        _viewModel.JoinsGroup = false;

        var later = Create();
        _service.IsSignedIn = false;
        await later.OpenAsync(StubInvitationService.Code);
        Assert.Equal(InvitationsState.SignedOut, later.State);
        _service.IsSignedIn = true;
        await later.RetryCommand.ExecuteAsync(null);

        Assert.True(later.OffersJoin);
        Assert.False(later.JoinsGroup);
        await later.AcceptCommand.ExecuteAsync(null);
        Assert.False(Assert.Single(_service.Acceptances).JoinGroup);
        Assert.Equal("You accepted. Once Taylor confirms that it's you, you're friends.", later.ResultText);
    }

    [Fact]
    public async Task JoinThatWasCheckedAgain_IsRemembered()
    {
        _service.Received.Add(StubInvitationService.FromTaylor());
        await _viewModel.OpenAsync(StubInvitationService.Code);
        _viewModel.JoinsGroup = false;
        _viewModel.JoinsGroup = true;

        Assert.Empty(_service.Cleared);
    }

    [Fact]
    public async Task InvitationWithoutAGroup_HasNoBox()
    {
        _service.Received.Add(StubInvitationService.FromTaylor(withGroup: false));
        await _viewModel.OpenAsync(_service.Received[0].InvitationId);

        Assert.False(_viewModel.OffersJoin);
        await _viewModel.AcceptCommand.ExecuteAsync(null);
        Assert.Equal((null, false), Assert.Single(_service.Acceptances));
    }

    [Fact]
    public async Task GroupThatBecameUnavailable_IsExplainedAndNeedsANewDecision()
    {
        _service.Received.Add(StubInvitationService.FromTaylor());
        await _viewModel.OpenAsync(StubInvitationService.Code);
        _service.Received[0] = _service.Received[0] with { Group = new("Weekend Crew", IsAvailable: false) };
        _service.Refusal = InvitationRefusal.GroupUnavailable;
        await _viewModel.AcceptCommand.ExecuteAsync(null);

        // Nothing was accepted in its place.
        Assert.True(Assert.Single(_service.Acceptances).JoinGroup);
        Assert.False(_viewModel.OffersJoin || _viewModel.HasResult);
        Assert.Equal("Be friends only", _viewModel.AcceptText);
        Assert.StartsWith("“Weekend Crew” can't be joined with this invitation any more.", _viewModel.OfferText, StringComparison.Ordinal);

        _service.Refusal = null;
        await _viewModel.AcceptCommand.ExecuteAsync(null);
        Assert.False(_service.Acceptances[1].JoinGroup);
    }

    [Fact]
    public async Task UnusableLink_SaysNothingAboutTheReason()
    {
        await _viewModel.OpenAsync(StubInvitationService.Code);

        Assert.Equal(InvitationsState.Unusable, _viewModel.State);
        Assert.False(_viewModel.CanRetry || _viewModel.CanAccept);
    }

    [Fact]
    public async Task LostAnswer_KeepsTheChoice()
    {
        _service.Received.Add(StubInvitationService.FromTaylor());
        await _viewModel.OpenAsync(StubInvitationService.Code);
        _viewModel.JoinsGroup = false;
        _service.Failure = new HttpRequestException();
        await _viewModel.AcceptCommand.ExecuteAsync(null);

        Assert.True(_viewModel.HasError && _viewModel.CanAccept);
        Assert.False(_viewModel.JoinsGroup);
    }

    private ReceivedInvitationViewModel Create() => new(_service, _service);
}
