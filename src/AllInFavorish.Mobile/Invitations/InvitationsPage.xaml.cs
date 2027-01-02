using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Lists the invitations that the person received and sent, and opens one that was pasted.</summary>
public partial class InvitationsPage : ContentPage
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "invitations";

    private readonly InvitationsViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the invitations.</param>
    public InvitationsPage(InvitationsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Opens the page.</summary>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync() => Shell.Current.GoToAsync(Route);

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = _viewModel.ActivateAsync();
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        _viewModel.Deactivate();
        base.OnDisappearing();
    }

    private async void OnNewClicked(object? sender, EventArgs e) => await InvitePage.OpenAsync();

    private async void OnPasteClicked(object? sender, EventArgs e)
    {
        if (_viewModel.TakePasted() is { } code)
        {
            await ReceivedInvitationPage.OpenAsync(code);
        }
    }

    private async void OnReceivedClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: ReceivedInvitationItem item })
        {
            await ReceivedInvitationPage.OpenAsync(item.Invitation.InvitationId);
        }
    }

    private async void OnShareClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: SentInvitationItem item })
        {
            await ShareInvitationPage.OpenAsync(item.Invitation);
        }
    }

    private async void OnConfirmClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: SentInvitationItem item })
        {
            await _viewModel.ConfirmCommand.ExecuteAsync(item);
        }
    }

    private async void OnWithdrawClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: SentInvitationItem item }
            && await DisplayAlertAsync(
                item.IsWaiting ? $"Refuse {item.Invitation.AcceptedBy}?" : $"Withdraw the invitation for {item.Name}?",
                "The link stops working. You can make a new invitation at any time.",
                item.IsWaiting ? "Refuse" : "Withdraw",
                "Keep"))
        {
            await _viewModel.WithdrawCommand.ExecuteAsync(item);
        }
    }
}
