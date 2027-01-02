using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Tests.Invitations;

public sealed class InvitationsViewModelTests : IDisposable
{
    private readonly StubInvitationService _service = new();
    private readonly InvitationsViewModel _viewModel;

    public InvitationsViewModelTests() => _viewModel = new InvitationsViewModel(_service);

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task List_SaysWhoAcceptedAndWhatTheyChose()
    {
        _service.Sent.Add(StubInvitationService.ForMorgan(InvitationStatus.Waiting));
        _service.Sent.Add(StubInvitationService.ForMorgan(InvitationStatus.Waiting) with { JoinsGroup = false });
        _service.Sent.Add(StubInvitationService.ForMorgan(InvitationStatus.Waiting, group: null));
        _service.Received.Add(StubInvitationService.FromTaylor());
        await _viewModel.ActivateAsync();

        Assert.Equal(
            [
                "Morgan Reed accepted and wants to join “Weekend Crew”. Is this the right person?",
                "Morgan Reed accepted without joining “Weekend Crew”. Is this the right person?",
                "Morgan Reed accepted. Is this the right person?",
            ],
            _viewModel.Sent.Select(item => item.Detail));
        Assert.Equal("Be friends, and join “Weekend Crew” if you like", Assert.Single(_viewModel.Received).Detail);
        Assert.False(_viewModel.HasStateText);
    }

    [Fact]
    public async Task ConfirmedOrWithdrawnInvitation_LeavesTheList()
    {
        _service.Sent.Add(StubInvitationService.ForMorgan(InvitationStatus.Waiting));
        _service.Sent.Add(StubInvitationService.ForMorgan());
        await _viewModel.ActivateAsync();
        var waiting = _viewModel.Sent[0];

        await _viewModel.ConfirmCommand.ExecuteAsync(waiting);
        Assert.Equal(waiting.Invitation.InvitationId, Assert.Single(_service.Confirmed));
        await _viewModel.WithdrawCommand.ExecuteAsync(Assert.Single(_viewModel.Sent));

        Assert.Equal("No open invitations", _viewModel.StateText);
    }

    [Fact]
    public async Task ConfirmationWithoutTheGroup_ExplainsWhatHappensNext()
    {
        _service.Sent.Add(StubInvitationService.ForMorgan(InvitationStatus.Waiting));
        await _viewModel.ActivateAsync();
        _service.Refusal = InvitationRefusal.GroupUnavailable;
        await _viewModel.ConfirmCommand.ExecuteAsync(_viewModel.Sent[0]);

        Assert.Equal(
            "“Weekend Crew” can't be joined with this invitation any more. Morgan Reed can now choose to be friends without it.",
            _viewModel.ErrorText);
    }

    [Fact]
    public void PastedText_GivesTheCodeOrAnExplanation()
    {
        _viewModel.Pasted = "See you on Friday";
        Assert.Null(_viewModel.TakePasted());
        Assert.True(_viewModel.HasError);

        _viewModel.Pasted = InvitationMessage.For(StubInvitationService.ForMorgan());
        Assert.Equal(StubInvitationService.Code, _viewModel.TakePasted());
        Assert.False(_viewModel.HasError);
        Assert.Empty(_viewModel.Pasted);
    }

    [Fact]
    public async Task OtherAccountOrNoConnection_HidesTheLists()
    {
        _service.Sent.Add(StubInvitationService.ForMorgan());
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();
        await _viewModel.ActivateAsync();
        Assert.Empty(_viewModel.Sent);
        Assert.True(_viewModel.CanRetry);

        _service.IsSignedIn = false;
        await _viewModel.ActivateAsync();
        Assert.Equal(InvitationsState.SignedOut, _viewModel.State);
    }
}
