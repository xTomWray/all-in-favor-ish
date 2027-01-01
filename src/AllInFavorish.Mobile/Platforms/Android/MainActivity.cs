using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using AndroidX.Core.View;

namespace AllInFavorish.Mobile;

/// <summary>The Android activity that hosts the app.</summary>
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        MatchStatusBar(Resources!.Configuration!);
    }

    /// <inheritdoc />
    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        MatchStatusBar(newConfig);
    }

    // The activity stays alive when dark mode is switched, so Android does not read the colors again by itself.
    private void MatchStatusBar(Configuration configuration)
    {
        var isDark = (configuration.UiMode & UiMode.NightMask) == UiMode.NightYes;
        FindViewById(Resource.Id.navigationlayout_appbar)?.SetBackgroundResource(Resource.Color.colorTopBar);
        if (Window is { } window)
        {
            WindowCompat.GetInsetsController(window, window.DecorView)!.AppearanceLightStatusBars = !isDark;
        }
    }
}
