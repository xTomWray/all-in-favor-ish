namespace AllInFavorish.Mobile;

/// <summary>The application, which holds the shared styles and opens its windows.</summary>
public partial class App : Application
{
    private readonly IServiceProvider _services;

    /// <summary>Creates the application.</summary>
    /// <param name="services">Supplies a new shell for each window.</param>
    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
#if DEBUG
        _ = Demo.StorageCheck.RunAsync(services);
#endif
    }

    /// <inheritdoc />
    // Android can ask for a new window while the app is still running, so each window gets its own shell.
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<AppShell>());
}
