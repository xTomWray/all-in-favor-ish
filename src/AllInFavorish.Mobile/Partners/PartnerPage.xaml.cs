using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Partners;

namespace AllInFavorish.Mobile.Partners;

/// <summary>Lets the person choose whom they're shown with, and answer somebody who chose them.</summary>
public partial class PartnerPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "partner";

    private const string GroupParameter = "group";

    private readonly PartnerViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the choice and the people.</param>
    public PartnerPage(PartnerViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Opens the page with the people of a group.</summary>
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
            _viewModel.Open(group.GroupId);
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

    private void OnAskClicked(object? sender, EventArgs e) => Run(_viewModel.AskCommand, sender);

    private void OnAcceptClicked(object? sender, EventArgs e) => Run(_viewModel.AcceptCommand, sender);

    private void OnDeclineClicked(object? sender, EventArgs e) => Run(_viewModel.DeclineCommand, sender);

    // Taking back an unanswered question is easy to repeat, so only ending a couple asks first.
    private async void OnEndClicked(object? sender, EventArgs e)
    {
        if (!_viewModel.IsConfirmed || await DisplayAlertAsync(
            "Stop showing you together?", $"You and {_viewModel.ChosenName} will be listed separately in every group.", "Stop", "Keep"))
        {
            await _viewModel.EndCommand.ExecuteAsync(null);
        }
    }

    private static void Run(System.Windows.Input.ICommand command, object? sender)
    {
        if (sender is BindableObject { BindingContext: GroupMember member })
        {
            command.Execute(member);
        }
    }
}
