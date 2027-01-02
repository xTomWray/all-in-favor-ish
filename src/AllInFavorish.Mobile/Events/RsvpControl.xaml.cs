using AllInFavorish.Core.Events;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Mobile.Events;

/// <summary>Shows one event's RSVP and takes a new answer. The agenda and the event screen share it.</summary>
/// <remarks>It follows the event only while it is on screen, also when a list reuses it for another event.</remarks>
public partial class RsvpControl : ContentView
{
    /// <summary>Identifies the <see cref="Item"/> property.</summary>
    public static readonly BindableProperty ItemProperty = BindableProperty.Create(
        nameof(Item), typeof(EventItemViewModel), typeof(RsvpControl), propertyChanged: OnItemChanged);

    /// <summary>Creates the control.</summary>
    public RsvpControl()
    {
        InitializeComponent();
        Loaded += (_, _) => Follow(Item);
        Unloaded += (_, _) => Item?.Rsvp.Deactivate();
        SizeChanged += (_, _) => ArrangeAnswers();
    }

    /// <summary>Gets or sets the event to answer.</summary>
    public EventItemViewModel? Item
    {
        get => (EventItemViewModel?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    /// <summary>Gets or sets the screen's name, which keeps automation identifiers unique across screens.</summary>
    public string Screen { get; set; } = "event";

    /// <summary>
    /// Sets a value indicating whether to leave out the number of people going, and the answer unless it waits for a
    /// decision. Set it only where the surroundings already say that there is no answer yet.
    /// </summary>
    public bool IsCompact
    {
        set
        {
            Count.IsVisible = !value;
            if (value)
            {
                Status.SetBinding(IsVisibleProperty, static (RsvpViewModel rsvp) => rsvp.NeedsReview);
            }
            else
            {
                Status.RemoveBinding(IsVisibleProperty);
                Status.IsVisible = true;
            }
        }
    }

    private static void OnItemChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var control = (RsvpControl)bindable;
        (oldValue as EventItemViewModel)?.Rsvp.Deactivate();
        var item = newValue as EventItemViewModel;
        control.Body.BindingContext = item?.Rsvp;
        if (item is null)
        {
            return;
        }

        control.SetAutomationIds(item.Event.EventId);
        if (control.IsLoaded)
        {
            Follow(item);
        }
    }

    private static void Follow(EventItemViewModel? item)
    {
        if (item is not null)
        {
            _ = item.Rsvp.ActivateAsync(item.Event.EventId);
        }
    }

    private void SetAutomationIds(Guid eventId)
    {
        // The property allows one assignment, but a list reuses this control, so the value is set underneath it.
        void Set(VisualElement element, string name)
        {
            element.SetValue(AutomationIdProperty, $"{Screen}-{eventId:N}-{name}");

            // Android keeps the identifier in the text that a screen reader speaks. MAUI hides it there only while it maps
            // the semantics, which has already happened when the event loads after the control is on screen.
            element.Handler?.UpdateValue(nameof(IView.Semantics));
        }

        Set(Status, "rsvp-status");
        Set(Count, "rsvp-count");
        Set(Going, "rsvp-going");
        Set(Maybe, "rsvp-maybe");
        Set(CantGo, "rsvp-cant-go");
        Set(Keep, "rsvp-keep-confirmed");
        Set(Error, "rsvp-error");
    }

    private void ArrangeAnswers()
    {
        var needed = Answers.Children.Sum(child => child.Measure(double.PositiveInfinity, double.PositiveInfinity).Width)
            + (Answers.Spacing * (Answers.Children.Count - 1));
        Answers.Orientation = needed > Width ? StackOrientation.Vertical : StackOrientation.Horizontal;
    }
}
