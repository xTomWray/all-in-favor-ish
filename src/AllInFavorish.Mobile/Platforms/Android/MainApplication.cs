using Android.App;
using Android.Runtime;

namespace AllInFavorish.Mobile;

/// <summary>The Android entry point.</summary>
[Application]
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
