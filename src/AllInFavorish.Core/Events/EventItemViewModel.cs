using System.Globalization;
using AllInFavorish.Core.Rsvps;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AllInFavorish.Core.Events;

/// <summary>One event as text for a card or a detail screen, with the RSVP that belongs to it.</summary>
public sealed partial class EventItemViewModel : ObservableObject, IDisposable
{
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the item.</summary>
    /// <param name="saved">The event and this person's answer, as this phone knows them.</param>
    /// <param name="rsvp">Drives the RSVP control. The item takes ownership of it.</param>
    /// <param name="timeProvider">Supplies the time zone in which times are shown.</param>
    public EventItemViewModel(LocalRsvp saved, RsvpViewModel rsvp, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        Rsvp = rsvp;
        Saved = saved;
    }

    /// <summary>Gets the event and this person's answer, as this phone knows them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Event))]
    [NotifyPropertyChangedFor(nameof(StartsAtText))]
    [NotifyPropertyChangedFor(nameof(HostText))]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    [NotifyPropertyChangedFor(nameof(HasVenue))]
    [NotifyPropertyChangedFor(nameof(HasAddress))]
    [NotifyPropertyChangedFor(nameof(HasPlace))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(Date))]
    [NotifyPropertyChangedFor(nameof(DayText))]
    [NotifyPropertyChangedFor(nameof(WeekdayText))]
    [NotifyPropertyChangedFor(nameof(TimeAndVenueText))]
    [NotifyPropertyChangedFor(nameof(DateTimeAndVenueText))]
    [NotifyPropertyChangedFor(nameof(Answer))]
    [NotifyPropertyChangedFor(nameof(AnswerText))]
    [NotifyPropertyChangedFor(nameof(AnswerDescription))]
    [NotifyPropertyChangedFor(nameof(IsGoing))]
    [NotifyPropertyChangedFor(nameof(IsPending))]
    public partial LocalRsvp Saved { get; internal set; }

    /// <summary>Gets a value indicating whether the person picked this event's day in the calendar.</summary>
    [ObservableProperty]
    public partial bool IsHighlighted { get; internal set; }

    /// <summary>Gets the confirmed event.</summary>
    public EventSnapshot Event => Saved.Event;

    /// <summary>Gets the day on which the event starts, in the user's time zone.</summary>
    public DateOnly Date => DateOnly.FromDateTime(LocalStart.DateTime);

    /// <summary>Gets the day of the month.</summary>
    public string DayText => Date.Day.ToString(CultureInfo.CurrentCulture);

    /// <summary>Gets the short name of the weekday.</summary>
    public string WeekdayText => LocalStart.ToString("ddd", CultureInfo.CurrentCulture);

    /// <summary>Gets the time and the place, if it has one, for a list that already shows the day.</summary>
    public string TimeAndVenueText => LocalStart.ToString("t", CultureInfo.CurrentCulture)
        + (Event.Venue.Length > 0 ? $" · {Event.Venue}" : string.Empty);

    /// <summary>Gets the day, the time and the place.</summary>
    public string DateTimeAndVenueText => $"{LocalStart.ToString("ddd, MMM d", CultureInfo.CurrentCulture)}, {TimeAndVenueText}";

    /// <summary>Gets this person's latest answer, or null when there is none or when two answers wait for a decision.</summary>
    public RsvpAnswer? Answer => Saved.State == RsvpSyncState.NeedsReview ? null : Saved.LocalAnswer ?? Event.ConfirmedAnswer;

    /// <summary>Gets the answer in a word or two. A check mark tells Going apart without color.</summary>
    public string AnswerText => this switch
    {
        { Event.IsCancelled: true } => "Cancelled",
        { Answer: RsvpAnswer.Going } => "✓ Going",
        { Answer: RsvpAnswer.Maybe } => "Maybe",
        { Answer: RsvpAnswer.CantGo } => "Can't go",
        _ => "Answer",
    };

    /// <summary>Gets what a screen reader says for the button that changes the answer.</summary>
    public string AnswerDescription => this switch
    {
        { Event.IsCancelled: true } => $"{Event.Title} is cancelled",
        { Answer: null } => $"Answer {Event.Title}",
        _ => $"Change your answer for {Event.Title}, now {AnswerText.TrimStart('✓', ' ')}",
    };

    /// <summary>Gets a value indicating whether the latest answer is Going.</summary>
    public bool IsGoing => Answer == RsvpAnswer.Going && !Event.IsCancelled;

    /// <summary>Gets a value indicating whether the answer still waits for the network.</summary>
    public bool IsPending => Saved.State == RsvpSyncState.Pending && !Event.IsCancelled;

    /// <summary>Gets the view model of this event's RSVP control.</summary>
    public RsvpViewModel Rsvp { get; }

    /// <summary>Gets the start in the user's time zone and culture.</summary>
    public string StartsAtText => LocalStart.ToString("f", CultureInfo.CurrentCulture);

    /// <summary>Gets who is hosting, as a phrase.</summary>
    public string HostText => Event.IsOnlyHere ? "Your plan · Only on this phone" : $"Hosted by {Event.HostName}";

    /// <summary>Gets a value indicating whether the host wrote any notes.</summary>
    public bool HasNotes => Event.Notes.Length > 0;

    /// <summary>Gets a value indicating whether the event has a place. A person can leave it out of their own plan.</summary>
    public bool HasVenue => Event.Venue.Length > 0;

    /// <summary>Gets a value indicating whether the event has a street address.</summary>
    public bool HasAddress => Event.Address.Length > 0;

    /// <summary>Gets a value indicating whether the event has a place or an address.</summary>
    public bool HasPlace => HasVenue || HasAddress;

    /// <summary>Gets the text to send to somebody: the name, the time and the place.</summary>
    /// <remarks>It leaves out the host, the notes, the answers and who is going, and it gives nobody access to the event.</remarks>
    public string ShareText => string.Join(
        Environment.NewLine, new[] { Event.Title, StartsAtText, Event.Venue, Event.Address }.Where(part => part.Length > 0));

    /// <summary>Gets the whole event as one sentence for a screen reader.</summary>
    public string Summary => string.Join(", ", new[] { Event.Title, StartsAtText, Event.Venue, HostText }.Where(part => part.Length > 0));

    private DateTimeOffset LocalStart => TimeZoneInfo.ConvertTime(Event.StartsAt, _timeProvider.LocalTimeZone);

    /// <summary>Creates a second item for the same event, so that two controls can show it at once.</summary>
    /// <returns>An item with an RSVP of its own. The caller disposes it.</returns>
    internal EventItemViewModel Copy() => new(Saved, Rsvp.CreateSibling(), _timeProvider);

    /// <summary>Stops the RSVP from following the event.</summary>
    public void Dispose() => Rsvp.Dispose();
}
