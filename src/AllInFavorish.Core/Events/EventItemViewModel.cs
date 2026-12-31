using System.Globalization;
using AllInFavorish.Core.Rsvps;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AllInFavorish.Core.Events;

/// <summary>One event as text for a card or a detail screen, with the RSVP that belongs to it.</summary>
public sealed partial class EventItemViewModel : ObservableObject, IDisposable
{
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the item.</summary>
    /// <param name="snapshot">The confirmed event.</param>
    /// <param name="rsvp">Drives the RSVP control. The item takes ownership of it.</param>
    /// <param name="timeProvider">Supplies the time zone in which times are shown.</param>
    public EventItemViewModel(EventSnapshot snapshot, RsvpViewModel rsvp, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        Rsvp = rsvp;
        Event = snapshot;
    }

    /// <summary>Gets the confirmed event.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartsAtText))]
    [NotifyPropertyChangedFor(nameof(HostText))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial EventSnapshot Event { get; internal set; }

    /// <summary>Gets the view model of this event's RSVP control.</summary>
    public RsvpViewModel Rsvp { get; }

    /// <summary>Gets the start in the user's time zone and culture.</summary>
    public string StartsAtText =>
        TimeZoneInfo.ConvertTime(Event.StartsAt, _timeProvider.LocalTimeZone).ToString("f", CultureInfo.CurrentCulture);

    /// <summary>Gets who is hosting, as a phrase.</summary>
    public string HostText => $"Hosted by {Event.HostName}";

    /// <summary>Gets the whole event as one sentence for a screen reader.</summary>
    public string Summary => $"{Event.Title}, {StartsAtText}, {Event.Venue}, {HostText}";

    /// <summary>Stops the RSVP from following the event.</summary>
    public void Dispose() => Rsvp.Dispose();
}
