using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Previews one invitation and hands it to the phone's own apps.</summary>
public partial class ShareInvitationPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "share-invitation";

    private const string InvitationParameter = "invitation";

    private readonly ShareInvitationViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the message.</param>
    public ShareInvitationPage(ShareInvitationViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Opens the page.</summary>
    /// <param name="invitation">The invitation.</param>
    /// <param name="replace">Whether it takes the place of the page that is open.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(SentInvitation invitation, bool replace = false) => Shell.Current.GoToAsync(
        replace ? $"../{Route}" : Route, new ShellNavigationQueryParameters { [InvitationParameter] = invitation });

    /// <summary>Receives the invitation, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(InvitationParameter, out var invitation))
        {
            _viewModel.Open((SentInvitation)invitation);
        }
    }
}
