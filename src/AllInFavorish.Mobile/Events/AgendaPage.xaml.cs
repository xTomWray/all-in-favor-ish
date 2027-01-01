using AllInFavorish.Core.Events;

namespace AllInFavorish.Mobile.Events;

/// <summary>Lists every event, earliest first.</summary>
public partial class AgendaPage : ContentPage
{
    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the events.</param>
    public AgendaPage(EventsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        ForegroundLifetime.Attach(this, () => _ = viewModel.ActivateAsync(), viewModel.Deactivate);
#if DEBUG
        Plans.PlanPage.AddTo(this); // Release has no account yet, so there is nowhere to save a plan.
        Demo.DemoPage.AddTo(this, IPlatformApplication.Current!.Services);
#endif
    }

    private async void OnCardTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: EventItemViewModel item })
        {
            await Shell.Current.GoToAsync($"{EventPage.Route}?{EventPage.IdParameter}={item.Event.EventId}");
        }
    }
}
