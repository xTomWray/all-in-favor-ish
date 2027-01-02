using AllInFavorish.Contracts.Friends;
using AllInFavorish.Core.Friends;

namespace AllInFavorish.Mobile.Friends;

/// <summary>Lists the person's friends and whom they blocked, and lets them choose whether others can find them.</summary>
public partial class FriendsPage : ContentPage
{
    private readonly FriendsViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the friends.</param>
    public FriendsPage(FriendsViewModel viewModel)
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

    private async void OnFriendTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: FriendSummary friend })
        {
            await Shell.Current.GoToAsync(
                FriendPage.Route, new ShellNavigationQueryParameters { [FriendPage.FriendParameter] = friend });
        }
    }

    private void OnUnblockClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: BlockedPerson person })
        {
            _viewModel.UnblockCommand.Execute(person);
        }
    }
}
