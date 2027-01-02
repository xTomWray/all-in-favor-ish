using AllInFavorish.Core.Events;
using AllInFavorish.Core.Friends;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Partners;
using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Core.Shortcuts;
using AllInFavorish.Local;
using AllInFavorish.Mobile.Events;
using AllInFavorish.Mobile.Friends;
using AllInFavorish.Mobile.Groups;
using AllInFavorish.Mobile.Partners;
using AllInFavorish.Mobile.Plans;
using AllInFavorish.Mobile.Shortcuts;
#if DEBUG
using Microsoft.Extensions.Logging;
#endif

namespace AllInFavorish.Mobile;

/// <summary>Configures the app and its services.</summary>
public static class MauiProgram
{
    /// <summary>Builds the app. Each platform calls this once at startup.</summary>
    /// <returns>The configured app.</returns>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().ConfigureFonts(fonts => fonts
            .AddFont("Figtree-Regular.ttf", "Figtree")
            .AddFont("Figtree-Bold.ttf", "FigtreeBold"));
#if ANDROID
        EntryLine.FollowTheme();
#endif

        builder.Services.AddTransient<AppShell>();
        builder.Services.AddTransient<AgendaPage>();
        builder.Services.AddTransient<EventPage>();
        builder.Services.AddTransient<PlanPage>();
        builder.Services.AddTransient<GroupsPage>();
        builder.Services.AddTransient<FriendsPage>();
        builder.Services.AddTransient<FriendPage>();
        builder.Services.AddTransient<ShortcutsPage>();
        builder.Services.AddTransient<ShortcutPage>();
        builder.Services.AddTransient<PartnerPage>();
        builder.Services.AddTransient<EventsViewModel>();
        builder.Services.AddTransient<AgendaViewModel>();
        builder.Services.AddTransient<PlanViewModel>();
        builder.Services.AddTransient<GroupsViewModel>();
        builder.Services.AddTransient<FriendsViewModel>();
        builder.Services.AddTransient<FriendViewModel>();
        builder.Services.AddTransient<ShortcutsViewModel>();
        builder.Services.AddTransient<ShortcutViewModel>();
        builder.Services.AddTransient<PartnerViewModel>();
        builder.Services.AddSingleton<IUiDispatcher, UiDispatcher>();

        // Both folders stay out of device backups, so a key and its database never travel separately.
#if ANDROID
        var privateFiles = Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath;
        builder.Services.AddSingleton<IDatabaseKeyStore>(new KeystoreDatabaseKeyStore(Path.Combine(privateFiles, "keys")));
#elif IOS
        var privateFiles = Path.Combine(FileSystem.AppDataDirectory, "private");
        Directory.CreateDirectory(privateFiles);
        Foundation.NSFileManager.SetSkipBackupAttribute(privateFiles, true);
        builder.Services.AddSingleton<IDatabaseKeyStore, KeychainDatabaseKeyStore>();
#endif
        builder.Services.AddSingleton(services => new AccountDatabaseFactory(
            Path.Combine(privateFiles, "accounts"), services.GetRequiredService<IDatabaseKeyStore>()));

#if DEBUG
        builder.Logging.AddDebug();
        builder.Services.AddSingleton<Demo.Fixtures.DemoClock>();
        builder.Services.AddSingleton<TimeProvider>(services => services.GetRequiredService<Demo.Fixtures.DemoClock>());
        builder.Services.AddSingleton<Demo.DemoSession>();
        builder.Services.AddSingleton<IAccountSession>(services => services.GetRequiredService<Demo.DemoSession>());
        builder.Services.AddSingleton<IGroupSession>(services => services.GetRequiredService<Demo.DemoSession>());
        builder.Services.AddSingleton<IFriendSession>(services => services.GetRequiredService<Demo.DemoSession>());
        builder.Services.AddSingleton<IShortcutSession>(services => services.GetRequiredService<Demo.DemoSession>());
        builder.Services.AddSingleton<IPartnerSession>(services => services.GetRequiredService<Demo.DemoSession>());
#else
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IAccountSession, SignedOutSession>();
        builder.Services.AddSingleton<IGroupSession, SignedOutSession>();
        builder.Services.AddSingleton<IFriendSession, SignedOutSession>();
        builder.Services.AddSingleton<IShortcutSession, SignedOutSession>();
        builder.Services.AddSingleton<IPartnerSession, SignedOutSession>();
#endif

        return builder.Build();
    }
}
