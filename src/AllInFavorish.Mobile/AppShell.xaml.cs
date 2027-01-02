using AllInFavorish.Mobile.Events;
using AllInFavorish.Mobile.Friends;
using AllInFavorish.Mobile.Partners;
using AllInFavorish.Mobile.Plans;
using AllInFavorish.Mobile.Shortcuts;

namespace AllInFavorish.Mobile;

/// <summary>Defines the pages that a user can navigate to.</summary>
public partial class AppShell : Shell
{
    /// <summary>Creates the shell.</summary>
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(EventPage.Route, typeof(EventPage));
        Routing.RegisterRoute(PlanPage.Route, typeof(PlanPage));
        Routing.RegisterRoute(FriendPage.Route, typeof(FriendPage));
        Routing.RegisterRoute(ShortcutsPage.Route, typeof(ShortcutsPage));
        Routing.RegisterRoute(ShortcutPage.Route, typeof(ShortcutPage));
        Routing.RegisterRoute(PartnerPage.Route, typeof(PartnerPage));
    }
}
