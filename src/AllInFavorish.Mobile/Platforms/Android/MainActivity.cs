using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using Google.Android.Material.AppBar;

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
        if (Window is { } window)
        {
            PaintTopBars(window.DecorView);
            WindowCompat.GetInsetsController(window, window.DecorView)!.AppearanceLightStatusBars = !isDark;
        }
    }

    // Each Shell page has its own bar, and the pages below the current one keep theirs.
    private static void PaintTopBars(Android.Views.View view)
    {
        if (view is AppBarLayout bar)
        {
            bar.SetBackgroundResource(Resource.Color.colorTopBar);
        }
        else if (view is ViewGroup group)
        {
            for (var index = 0; index < group.ChildCount; index++)
            {
                PaintTopBars(group.GetChildAt(index)!);
            }
        }
    }
}
