using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Mobile.Shortcuts;

/// <summary>Shows one group's shortcuts, and lets the person choose between Guys and Girls.</summary>
public partial class ShortcutsPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "shortcuts";

    private const string GroupParameter = "group";

    private readonly ShortcutsViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the shortcuts.</param>
    public ShortcutsPage(ShortcutsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Opens the shortcuts of a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(GroupDetails group) =>
        Shell.Current.GoToAsync(Route, new ShellNavigationQueryParameters { [GroupParameter] = group });

    /// <summary>Receives the group, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(GroupParameter, out var value) && value is GroupDetails group)
        {
            _viewModel.Open(group.GroupId, group.Name);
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

    private async void OnNewClicked(object? sender, EventArgs e) => await ShortcutPage.OpenAsync(_viewModel.GroupId, shortcutId: null);

    private async void OnShortcutTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: ShortcutItem item })
        {
            await ShortcutPage.OpenAsync(_viewModel.GroupId, item.ShortcutId);
        }
    }
}
