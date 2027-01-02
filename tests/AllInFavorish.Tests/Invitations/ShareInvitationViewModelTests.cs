using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Tests.Invitations;

public sealed class ShareInvitationViewModelTests
{
    private readonly StubInvitationService _phone = new();
    private readonly ShareInvitationViewModel _viewModel;

    public ShareInvitationViewModelTests()
    {
        _viewModel = new ShareInvitationViewModel(_phone);
        _viewModel.Open(StubInvitationService.ForMorgan());
    }

    [Fact]
    public async Task EveryWayToShare_CarriesTheSameLink()
    {
        await _viewModel.TextCommand.ExecuteAsync(null);
        await _viewModel.EmailCommand.ExecuteAsync(null);
        await _viewModel.ShareCommand.ExecuteAsync(null);
        await _viewModel.CopyCommand.ExecuteAsync(null);

        Assert.Equal(3, _phone.Opened.Count);
        Assert.All(_phone.Opened.Append(_phone.Clipboard), message => Assert.Equal(StubInvitationService.Code, InvitationLink.FindCode(message)));
    }

    [Fact]
    public async Task OpenedComposer_ClaimsNoDelivery()
    {
        await _viewModel.TextCommand.ExecuteAsync(null);

        Assert.False(_viewModel.HasNote);
        Assert.Null(_phone.Clipboard);
    }

    [Fact]
    public async Task MissingApp_LeavesACopy()
    {
        _phone.HasApps = false;
        await _viewModel.EmailCommand.ExecuteAsync(null);

        Assert.Equal(_viewModel.Message, _phone.Clipboard);
        Assert.StartsWith("This phone has no email app", _viewModel.Note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Weekend Crew", "You become friends, and Morgan can join “Weekend Crew”. You confirm first that the right person accepted.")]
    [InlineData(null, "You become friends. No group is offered. You confirm first that the right person accepted.")]
    public void Preview_SaysWhatAcceptingDoes(string? group, string outcome)
    {
        _viewModel.Open(StubInvitationService.ForMorgan(group: group));

        Assert.Equal(outcome, _viewModel.Outcome);
        Assert.Equal(group is not null, _viewModel.Message.Contains("Weekend Crew", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(StubInvitationService.Code, true)]
    [InlineData("AllInFavorish://Invite/" + StubInvitationService.Code + "?x=1", true)]
    [InlineData("allinfavorish://invite/short and then " + StubInvitationService.Code, false)]
    [InlineData(StubInvitationService.Code + "x", false)]
    [InlineData("", false)]
    public void Code_IsFoundOnlyWhereItBelongs(string text, bool isFound) =>
        Assert.Equal(isFound ? StubInvitationService.Code : null, InvitationLink.FindCode(text));
}
