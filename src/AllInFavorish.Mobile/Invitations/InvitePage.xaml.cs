using System.ComponentModel;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Invites one person, with one permitted group or none.</summary>
public partial class InvitePage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "invite";

    private const string GroupParameter = "group";
    private const string PersonParameter = "person";

    private readonly InviteViewModel _viewModel;
    private GroupDetails? _group;
    private InvitedPerson? _person;
    private bool _opened;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Holds what the person fills in.</param>
    public InvitePage(InviteViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        viewModel.PropertyChanged += OnChanged;
    }

    /// <summary>Opens the form.</summary>
    /// <param name="group">The group to preselect, or null.</param>
    /// <param name="person">The friend or the person in a friend's list, or null to choose on the page.</param>
    /// <returns>A task that completes once the page is shown.</returns>
    public static Task OpenAsync(GroupDetails? group = null, InvitedPerson? person = null)
    {
        var query = new ShellNavigationQueryParameters();
        if (group is not null)
        {
            query[GroupParameter] = group;
        }

        if (person is not null)
        {
            query[PersonParameter] = person;
        }

        return Shell.Current.GoToAsync(Route, query);
    }

    /// <summary>Receives the group and the person, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        _group = query.TryGetValue(GroupParameter, out var group) ? (GroupDetails)group : _group;
        _person = query.TryGetValue(PersonParameter, out var person) ? (InvitedPerson)person : _person;
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_opened)
        {
            // The page can appear again. What the person filled in has to stay.
            _opened = true;
            _ = _viewModel.OpenAsync(_group, _person);
        }
    }

    // This changes once. The next page takes this one's place, so that Back doesn't lead to a form that was sent.
    private async void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InviteViewModel.Created) && _viewModel.Created is { } invitation)
        {
            await ShareInvitationPage.OpenAsync(invitation, replace: true);
        }
    }
}
