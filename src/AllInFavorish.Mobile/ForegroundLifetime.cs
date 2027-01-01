using System.ComponentModel;

namespace AllInFavorish.Mobile;

/// <summary>Runs a page's work only while the page is on screen and the app is in the foreground.</summary>
/// <remarks>
/// A page doesn't disappear when the person switches to another app, so the window has to report that. Work can be
/// started again while it runs, and stopped while it doesn't.
/// </remarks>
internal sealed class ForegroundLifetime
{
    private readonly Page _page;
    private readonly Action _start;
    private readonly Action _stop;
    private Window? _window;
    private bool _isVisible;

    private ForegroundLifetime(Page page, Action start, Action stop)
    {
        _page = page;
        _start = start;
        _stop = stop;
        page.Appearing += OnAppearing;
        page.Disappearing += OnDisappearing;
        page.PropertyChanged += OnPropertyChanged;
    }

    /// <summary>Ties work to a page for as long as the page lives.</summary>
    /// <param name="page">The page.</param>
    /// <param name="start">Starts the work. Called on the main thread when the page appears or the app comes back.</param>
    /// <param name="stop">Stops the work. Called on the main thread when the page goes away or the app is left.</param>
    public static void Attach(Page page, Action start, Action stop) => _ = new ForegroundLifetime(page, start, stop);

    private void OnAppearing(object? sender, EventArgs e)
    {
        _isVisible = true;
        Follow(_page.Window);
        _start();
    }

    private void OnDisappearing(object? sender, EventArgs e)
    {
        _isVisible = false;
        Follow(null);
        _stop();
    }

    // A page that Shell navigates to appears before it gets its window.
    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isVisible && e.PropertyName == nameof(Page.Window))
        {
            Follow(_page.Window);
        }
    }

    private void OnStopped(object? sender, EventArgs e) => _stop();

    private void OnResumed(object? sender, EventArgs e) => _start();

    private void Follow(Window? window)
    {
        if (_window is not null)
        {
            _window.Stopped -= OnStopped;
            _window.Resumed -= OnResumed;
        }

        _window = window;
        if (window is not null)
        {
            window.Stopped += OnStopped;
            window.Resumed += OnResumed;
        }
    }
}
