namespace AllInFavorish.Core.Agenda;

/// <summary>An event that appears on the agenda.</summary>
/// <param name="Id">Identifies the event, including when its other details change.</param>
/// <param name="Title">The name guests see.</param>
/// <param name="StartsAt">The moment the event starts.</param>
/// <param name="Venue">Where the event takes place.</param>
/// <param name="HostName">The display name of the person hosting.</param>
public sealed record AgendaEvent(
    Guid Id,
    string Title,
    DateTimeOffset StartsAt,
    string Venue,
    string HostName);
