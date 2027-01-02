using AllInFavorish.Core.Invitations;
using AllInFavorish.Mobile.Invitations;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.OS;
using AndroidX.Core.View;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;
using Microsoft.Maui.Platform;

namespace AllInFavorish.Mobile;

/// <summary>The Android activity that hosts the app.</summary>
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = InvitationLink.Scheme, DataHost = InvitationLink.Host)]
public class MainActivity : MauiAppCompatActivity
{
    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // By default the keyboard covers the page, and the page never learns its height. SafeAreaEdges then can't make room.
        Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Application.SetWindowSoftInputModeAdjust(
            Microsoft.Maui.Controls.Application.Current!, WindowSoftInputModeAdjust.Resize);
        MatchStatusBar(Resources!.Configuration!);

        // Android repeats the last link when it restores the app, and when somebody opens it from the list of recent apps.
        if (savedInstanceState is null && Intent?.Flags.HasFlag(ActivityFlags.LaunchedFromHistory) == false)
        {
            IncomingLink.Receive(Intent.DataString);
        }
    }

    /// <inheritdoc />
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        IncomingLink.Receive(intent?.DataString);
    }

    /// <inheritdoc />
    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        MatchStatusBar(newConfig);
    }

    // The activity stays alive when dark mode is switched, and each page's top bar keeps the color it was created with:
    // Android ignores a background resource that the view already has, and even new bars got the old color. The bars are
    // therefore transparent, and the window behind them has the page's color.
    private void MatchStatusBar(Configuration configuration)
    {
        var isDark = (configuration.UiMode & UiMode.NightMask) == UiMode.NightYes;
        if (Window is { } window)
        {
            var surface = (Color)Microsoft.Maui.Controls.Application.Current!.Resources[isDark ? "SurfaceDark" : "SurfaceLight"];
            window.SetBackgroundDrawable(new ColorDrawable(surface.ToPlatform()));
            WindowCompat.GetInsetsController(window, window.DecorView)!.AppearanceLightStatusBars = !isDark;
        }
    }
}
