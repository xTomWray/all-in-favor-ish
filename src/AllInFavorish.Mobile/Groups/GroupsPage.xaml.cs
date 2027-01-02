using AllInFavorish.Core.Groups;
using AllInFavorish.Mobile.Invitations;
using AllInFavorish.Mobile.Partners;
using AllInFavorish.Mobile.Shortcuts;

namespace AllInFavorish.Mobile.Groups;

/// <summary>Lists the person's groups, switches between them and creates one.</summary>
public partial class GroupsPage : ContentPage
{
    private readonly GroupsViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the groups.</param>
    public GroupsPage(GroupsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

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

    private void OnGroupTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupItemViewModel item })
        {
            _viewModel.SwitchCommand.Execute(item);
        }
    }

    private async void OnInvitationsClicked(object? sender, EventArgs e) => await InvitationsPage.OpenAsync();

    private async void OnInviteClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupItemViewModel item })
        {
            await InvitePage.OpenAsync(item.Group);
        }
    }

    private async void OnSettingsClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupItemViewModel item })
        {
            await GroupSettingsPage.OpenAsync(item.Group);
        }
    }

    private async void OnPartnerClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupItemViewModel item })
        {
            await PartnerPage.OpenAsync(item.Group);
        }
    }

    private async void OnShortcutsClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupItemViewModel item })
        {
            await ShortcutsPage.OpenAsync(item.Group);
        }
    }
}
