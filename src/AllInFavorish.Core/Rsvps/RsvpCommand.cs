namespace AllInFavorish.Core.Rsvps;

/// <summary>One RSVP request. A retry repeats it unchanged, including its identifier.</summary>
/// <param name="OperationId">Lets the service recognize a retry and return the first result.</param>
/// <param name="EventId">Identifies the event.</param>
/// <param name="Answer">The chosen answer.</param>
/// <param name="ScheduleRevision">The schedule the person was looking at.</param>
/// <param name="BaseAnswerVersion">The confirmed answer version the person was looking at.</param>
public sealed record RsvpCommand(
    Guid OperationId,
    Guid EventId,
    RsvpAnswer Answer,
    long ScheduleRevision,
    long BaseAnswerVersion);

/// <summary>The service's definite result for one command. A lost reply is an exception, never an outcome.</summary>
public abstract record RsvpOutcome
{
    private RsvpOutcome()
    {
    }

    /// <summary>The answer was committed, now or by an earlier attempt with the same identifier.</summary>
    /// <param name="Current">The event after the commit.</param>
    public sealed record Accepted(EventSnapshot Current) : RsvpOutcome;

    /// <summary>The event or answer had already changed, so nothing was committed.</summary>
    /// <param name="Current">The event as it now stands.</param>
    public sealed record Conflict(EventSnapshot Current) : RsvpOutcome;

    /// <summary>The caller may no longer see the event. Nothing was committed.</summary>
    public sealed record AccessDenied : RsvpOutcome;
}
