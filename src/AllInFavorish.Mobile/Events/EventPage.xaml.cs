using System.Globalization;
using AllInFavorish.Core.Events;

namespace AllInFavorish.Mobile.Events;

/// <summary>Shows one event.</summary>
public partial class EventPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page.</summary>
    public const string Route = "event";

    /// <summary>The route parameter that names the event.</summary>
    public const string IdParameter = "id";

    private readonly EventsViewModel _viewModel;
    private Guid _eventId;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the event.</param>
    public EventPage(EventsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Receives the event to show, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(IdParameter, out var id))
        {
            _eventId = Guid.Parse((string)id, CultureInfo.InvariantCulture);
        }
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = _viewModel.ActivateAsync(_eventId);
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        _viewModel.Deactivate();
        base.OnDisappearing();
    }

    private async void OnEditClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync($"{Plans.PlanPage.Route}?{IdParameter}={_eventId}");

    private async void OnShareClicked(object? sender, EventArgs e)
    {
        if (BindingContext is EventsViewModel { First: { } item })
        {
            await Share.Default.RequestAsync(new ShareTextRequest(item.ShareText, item.Event.Title)
            {
                // An iPad shows the choices in a bubble that needs a place to point at.
                PresentationSourceBounds = new Rect(Width - 48, 0, 48, 1),
            });
        }
    }

    private async void OnCopyClicked(object? sender, EventArgs e)
    {
        if (BindingContext is not EventsViewModel { First: { } item })
        {
            return;
        }

        PlaceError.IsVisible = false;
        try
        {
            await Clipboard.Default.SetTextAsync(item.Event.Address);
        }
#pragma warning disable CA1031 // Any failure means the same for the person: the address was not copied.
        catch (Exception)
#pragma warning restore CA1031
        {
            ShowPlaceError("The address couldn't be copied.");
            return;
        }

        // This stays until the page is opened again, so nobody has to read it in time.
        Copy.Text = "Copied";
        SemanticScreenReader.Announce("Address copied");
    }

    // The address may have changed while the edit page was open.
    private void OnPageAppearing(object? sender, EventArgs e) => Copy.Text = "Copy address";

    private async void OnDirectionsClicked(object? sender, EventArgs e)
    {
        if (BindingContext is not EventsViewModel { First: { } item })
        {
            return;
        }

        PlaceError.IsVisible = false;
        try
        {
            if (await Map.Default.TryOpenAsync(new Placemark { Thoroughfare = item.Event.Address }))
            {
                return;
            }
        }
#pragma warning disable CA1031 // Any failure means the same for the person: no map opened.
        catch (Exception)
#pragma warning restore CA1031
        {
            // The message below covers it.
        }

        ShowPlaceError("No maps app could open this address. You can copy it instead.");
    }

    private void ShowPlaceError(string text)
    {
        PlaceError.Text = text;
        PlaceError.IsVisible = true;
        SemanticScreenReader.Announce(text);
    }
}
