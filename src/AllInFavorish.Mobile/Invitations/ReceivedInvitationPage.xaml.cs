using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Lets the recipient decide about one invitation.</summary>
public partial class ReceivedInvitationPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "invitation";

    private const string CodeParameter = "code";
    private const string IdParameter = "id";

    private readonly ReceivedInvitationViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the invitation.</param>
    public ReceivedInvitationPage(ReceivedInvitationViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Opens the invitation behind a link.</summary>
    /// <param name="code">The code from the link.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(string code) =>
        Shell.Current.GoToAsync(Route, new ShellNavigationQueryParameters { [CodeParameter] = code });

    /// <summary>Opens an invitation that was sent to the person's account.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(Guid invitationId) =>
        Shell.Current.GoToAsync(Route, new ShellNavigationQueryParameters { [IdParameter] = invitationId });

    /// <summary>Receives the code or the identifier, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(CodeParameter, out var code))
        {
            _ = _viewModel.OpenAsync((string)code);
        }
        else if (query.TryGetValue(IdParameter, out var id))
        {
            _ = _viewModel.OpenAsync((Guid)id);
        }
    }

    // The whole row works like the box, which alone is a small target.
    private void OnJoinTapped(object? sender, TappedEventArgs e) => _viewModel.JoinsGroup = !_viewModel.JoinsGroup;

    private async void OnCloseClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("..");
}
