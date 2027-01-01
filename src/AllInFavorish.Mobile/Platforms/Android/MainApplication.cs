using Android.App;
using Android.Runtime;

#if DEBUG
[assembly: UsesPermission(Android.Manifest.Permission.Internet)]
#endif

namespace AllInFavorish.Mobile;

/// <summary>The Android entry point.</summary>
#if DEBUG
// The local server has no certificate. Only its address is exempt from Android's rule, and only in Debug builds.
[Application(NetworkSecurityConfig = "@xml/local_server")]
#else
[Application]
#endif
public class MainApplication : MauiApplication
{
    /// <summary>Called by the Android runtime.</summary>
    /// <param name="handle">The Java object to wrap.</param>
    /// <param name="ownership">Who releases <paramref name="handle"/>.</param>
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    /// <inheritdoc />
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
