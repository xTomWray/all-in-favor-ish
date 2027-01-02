using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;

namespace AllInFavorish.Mobile.Groups;

/// <summary>Shows what a group's owner decided, and lets the owner change it.</summary>
public partial class GroupSettingsPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "group-settings";

    private const string GroupParameter = "group";

    private readonly GroupSettingsViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the settings.</param>
    public GroupSettingsPage(GroupSettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Opens the settings of a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(GroupDetails group) =>
        Shell.Current.GoToAsync(Route, new ShellNavigationQueryParameters { [GroupParameter] = group });

    /// <summary>Receives the group, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(GroupParameter, out var group))
        {
            _ = _viewModel.OpenAsync((GroupDetails)group);
        }
    }
}
