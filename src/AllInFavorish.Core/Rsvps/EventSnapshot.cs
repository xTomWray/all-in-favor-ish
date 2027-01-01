namespace AllInFavorish.Core.Rsvps;

/// <summary>What is confirmed about one event, including this person's own answer.</summary>
/// <remarks>The shared service confirms an event, except for a plan that exists only on this phone.</remarks>
/// <param name="EventId">Identifies the event.</param>
/// <param name="Title">The event's name.</param>
/// <param name="StartsAt">When the event starts.</param>
/// <param name="Venue">Where the event takes place.</param>
/// <param name="HostName">The display name of the person hosting.</param>
/// <param name="EditVersion">Advances on every edit, including a corrected title.</param>
/// <param name="ScheduleRevision">Advances only when the time or place changes. Older answers then need review.</param>
/// <param name="IsCancelled">Whether the host cancelled the event.</param>
/// <param name="GoingCount">How many confirmed answers are Going.</param>
/// <param name="ConfirmedAnswer">This person's confirmed answer, or null when there is none.</param>
/// <param name="AnswerVersion">Advances each time this person's confirmed answer changes. Starts at zero.</param>
/// <param name="Notes">The host's free text, or an empty string.</param>
/// <param name="IsOnlyHere">Whether this person made the plan on this phone and nobody else has it.</param>
/// <param name="Address">The venue's street address, or an empty string.</param>
public sealed record EventSnapshot(
    Guid EventId,
    string Title,
    DateTimeOffset StartsAt,
    string Venue,
    string HostName,
    long EditVersion,
    long ScheduleRevision,
    bool IsCancelled,
    int GoingCount,
    RsvpAnswer? ConfirmedAnswer,
    long AnswerVersion,
    string Notes = "",
    bool IsOnlyHere = false,
    string Address = "");
