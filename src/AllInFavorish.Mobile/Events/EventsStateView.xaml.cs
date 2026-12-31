namespace AllInFavorish.Mobile.Events;

/// <summary>Explains why a screen has no events to show, and offers to try again.</summary>
public partial class EventsStateView : ContentView
{
    /// <summary>Creates the view.</summary>
    public EventsStateView()
    {
        InitializeComponent();
    }

    /// <summary>Sets the screen's name, which keeps automation identifiers unique across screens.</summary>
    public string Screen
    {
        set
        {
            Message.AutomationId = $"{value}-state";
            Retry.AutomationId = $"{value}-retry";
        }
    }
}
