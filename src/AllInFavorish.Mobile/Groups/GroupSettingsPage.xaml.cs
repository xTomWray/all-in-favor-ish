using System.ComponentModel;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;

namespace AllInFavorish.Mobile.Groups;

/// <summary>Lets an owner look after a group, and lets everybody leave it.</summary>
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
        viewModel.PropertyChanged += OnChanged;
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

    private async void OnTransferClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupMember member }
            && await DisplayAlertAsync(
                $"Make {member.DisplayName} the owner?",
                "They then decide who belongs to the group and who may invite. You stay as a member.",
                "Hand over",
                "Cancel"))
        {
            await _viewModel.TransferCommand.ExecuteAsync(member);
        }
    }

    private async void OnRemoveClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: GroupMember member }
            && await DisplayAlertAsync(
                $"Remove {member.DisplayName}?",
                "They no longer see this group. Friendships stay as they are.",
                "Remove",
                "Cancel"))
        {
            await _viewModel.RemoveCommand.ExecuteAsync(member);
        }
    }

    private async void OnLeaveClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync($"Leave “{_viewModel.Heading}”?", _viewModel.LeaveText, "Leave", "Stay"))
        {
            await _viewModel.LeaveCommand.ExecuteAsync(null);
        }
    }

    // This changes once, so the page can't go back twice.
    private async void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GroupSettingsViewModel.IsDone))
        {
            await Shell.Current.GoToAsync("..");
        }
    }
}
