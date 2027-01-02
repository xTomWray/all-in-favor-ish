using System.ComponentModel;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Core.Friends;

namespace AllInFavorish.Mobile.Friends;

/// <summary>Shows whom a friend knows, and lets the person end the friendship or block somebody.</summary>
public partial class FriendPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "friend";

    /// <summary>The parameter with the friend to show.</summary>
    public const string FriendParameter = "friend";

    private readonly FriendViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the people.</param>
    public FriendPage(FriendViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        viewModel.PropertyChanged += OnChanged;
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

    private async void OnRemoveClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync(
            $"Remove {_viewModel.Name}?", "You both stop being friends here. Your shared groups stay as they are.", "Remove", "Keep"))
        {
            await _viewModel.RemoveCommand.ExecuteAsync(null);
        }
    }

    private async void OnBlockClicked(object? sender, EventArgs e)
    {
        if (await ConfirmBlockAsync(_viewModel.Name))
        {
            await _viewModel.BlockCommand.ExecuteAsync(null);
        }
    }

    private async void OnBlockPersonClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: ListedPerson person } && await ConfirmBlockAsync(person.DisplayName))
        {
            await _viewModel.BlockPersonCommand.ExecuteAsync(person);
        }
    }

    private Task<bool> ConfirmBlockAsync(string name) => DisplayAlertAsync(
        $"Block {name}?",
        "You can't be friends, and you won't find each other in friends' lists. They aren't told. Your shared groups stay as they are.",
        "Block",
        "Cancel");

    // This changes once, so the page can't go back twice.
    private async void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FriendViewModel.IsDone))
        {
            await Shell.Current.GoToAsync("..");
        }
    }
}
