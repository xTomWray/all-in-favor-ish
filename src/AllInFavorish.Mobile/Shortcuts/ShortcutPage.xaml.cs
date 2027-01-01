using System.ComponentModel;
using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Mobile.Shortcuts;

/// <summary>Makes, renames, changes or deletes one of the person's own shortcuts.</summary>
public partial class ShortcutPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "shortcut";

    private const string GroupParameter = "group";
    private const string ShortcutParameter = "shortcut";

    private readonly ShortcutViewModel _viewModel;
    private Guid _groupId;
    private Guid? _shortcutId;
    private bool _opened;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Holds what the person fills in.</param>
    public ShortcutPage(ShortcutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        viewModel.PropertyChanged += OnChanged;
    }

    /// <summary>Opens the form.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The shortcut to change, or null for a new one.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(Guid groupId, Guid? shortcutId)
    {
        var query = new ShellNavigationQueryParameters { [GroupParameter] = groupId };
        if (shortcutId is { } id)
        {
            query[ShortcutParameter] = id;
        }

        return Shell.Current.GoToAsync(Route, query);
    }

    /// <summary>Receives the group and the shortcut, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(GroupParameter, out var group))
        {
            _groupId = (Guid)group;
            _shortcutId = query.TryGetValue(ShortcutParameter, out var shortcut) ? (Guid)shortcut : null;
        }
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_opened)
        {
            // The page can appear again, for example after a dialog. What the person typed has to stay.
            _opened = true;
            _ = _viewModel.OpenAsync(_groupId, _shortcutId);
        }
    }

    // The whole row works like the box, which alone is a small target.
    private void OnPersonTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: PersonChoice person })
        {
            person.IsChosen = !person.IsChosen;
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync($"Delete “{_viewModel.Name}”?", "Nobody leaves the group.", "Delete", "Keep"))
        {
            await _viewModel.DeleteCommand.ExecuteAsync(null);
        }
    }

    // This changes once, so the page can't go back twice.
    private async void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShortcutViewModel.IsDone))
        {
            await Shell.Current.GoToAsync("..");
        }
    }
}
