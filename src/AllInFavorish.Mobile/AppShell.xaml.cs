using AllInFavorish.Mobile.Events;

namespace AllInFavorish.Mobile;

/// <summary>Defines the pages that a user can navigate to.</summary>
public partial class AppShell : Shell
{
    /// <summary>Creates the shell.</summary>
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(EventPage.Route, typeof(EventPage));
    }
}
