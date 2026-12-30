using Android.App;
using Android.Content.PM;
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

        // The status bar is dark green in both themes, so its icons have to be light.
        if (Window is { } window)
        {
            WindowCompat.GetInsetsController(window, window.DecorView)!.AppearanceLightStatusBars = false;
        }
    }
}
