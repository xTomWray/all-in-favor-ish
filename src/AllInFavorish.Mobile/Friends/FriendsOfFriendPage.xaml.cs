using AllInFavorish.Contracts.Friends;
using AllInFavorish.Core.Friends;

namespace AllInFavorish.Mobile.Friends;

/// <summary>Shows whom a friend knows, and lets the person search the names or block somebody.</summary>
public partial class FriendsOfFriendPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "friends-of-friend";

    /// <summary>The parameter with the friend whose list to show.</summary>
    public const string FriendParameter = "friend";

    private readonly FriendsOfFriendViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the people.</param>
    public FriendsOfFriendPage(FriendsOfFriendViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Receives the friend, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(FriendParameter, out var friend))
        {
            _viewModel.Open((FriendSummary)friend);
        }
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

    private async void OnBlockPersonClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: ListedPerson person } && await BlockQuestion.AskAsync(this, person.DisplayName))
        {
            await _viewModel.BlockPersonCommand.ExecuteAsync(person);
        }
    }
}
