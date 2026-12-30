namespace AllInFavorish.Mobile;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
#if DEBUG
        _ = Demo.StorageCheck.RunAsync(services);
#endif
    }

    // Android can ask for a new window while the app is still running, so each window gets its own shell.
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<AppShell>());
}
