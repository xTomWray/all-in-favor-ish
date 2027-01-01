using System.ComponentModel;
using AllInFavorish.Core.Events;

namespace AllInFavorish.Mobile.Events;

/// <summary>Shows a month calendar, the plans that need an answer, and the plans that are coming up.</summary>
public partial class AgendaPage : ContentPage
{
    // Scrolling waits for a possible second tap, which must land on the same day.
    private static readonly TimeSpan ScrollDelay = TimeSpan.FromMilliseconds(500);

    private readonly AgendaViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the plans.</param>
    public AgendaPage(AgendaViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        viewModel.PropertyChanged += OnViewModelChanged;
#if DEBUG
        Plans.PlanPage.AddTo(this); // Release has no account yet, so there is nowhere to save a plan.
        Demo.DemoPage.AddTo(this, IPlatformApplication.Current!.Services);
#endif
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = _viewModel.ActivateAsync();
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        _viewModel.Deactivate();
        base.OnDisappearing();
    }

    /// <inheritdoc />
    protected override bool OnBackButtonPressed()
    {
        if (!_viewModel.IsAnswering)
        {
            return base.OnBackButtonPressed();
        }

        _viewModel.CloseAnswersCommand.Execute(null);
        return true;
    }

    private static async Task OpenAsync(object? sender)
    {
        if (sender is BindableObject { BindingContext: EventItemViewModel item })
        {
            await Shell.Current.GoToAsync($"{EventPage.Route}?{EventPage.IdParameter}={item.Event.EventId}");
        }
    }

    private async void OnCardTapped(object? sender, TappedEventArgs e) => await OpenAsync(sender);

    private async void OnOpenRequested(object? sender, EventArgs e) => await OpenAsync(sender);

    private void OnAnswerRequested(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: EventItemViewModel item })
        {
            _viewModel.OpenAnswerCommand.Execute(item);
        }
    }

    // A plan of the picked day can be below the edge of the screen.
    private async void OnDayTapped(object? sender, EventArgs e)
    {
        await Task.Delay(ScrollDelay);
        var plan = UnansweredPlans.Children.Concat(ComingUpPlans.Children).Concat(EarlierPlans.Children)
            .OfType<View>()
            .FirstOrDefault(view => view.BindingContext is EventItemViewModel { IsHighlighted: true });
        if (plan is not null && !_viewModel.IsAnswering)
        {
            await Scroller.ScrollToAsync(plan, ScrollToPosition.MakeVisible, animated: true);
        }
    }

    private void FocusAnsweringTitle()
    {
#if ANDROID
        // TalkBack ignores SetSemanticFocus on a label, because Android can't focus one.
        (AnsweringTitle.Handler?.PlatformView as Android.Views.View)?.PerformAccessibilityAction(
            Android.Views.Accessibility.Action.AccessibilityFocus, null);
#else
        AnsweringTitle.SetSemanticFocus();
#endif
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AgendaViewModel.IsAnswering) && _viewModel.IsAnswering)
        {
            // The panel is on screen only after this update.
            Dispatcher.Dispatch(FocusAnsweringTitle);
        }
    }
}
