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

    private Guid _eventId;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the event.</param>
    public EventPage(EventsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        ForegroundLifetime.Attach(this, () => _ = viewModel.ActivateAsync(_eventId), viewModel.Deactivate);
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

    private async void OnEditClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync($"{Plans.PlanPage.Route}?{IdParameter}={_eventId}");
}
