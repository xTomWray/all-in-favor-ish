namespace AllInFavorish.Core.Rsvps;

/// <summary>Describes how far this person's latest choice has travelled.</summary>
public enum RsvpSyncState
{
    /// <summary>Nothing is waiting on this phone.</summary>
    Confirmed,

    /// <summary>The choice is saved on this phone and not yet confirmed.</summary>
    Pending,

    /// <summary>The event or the answer changed elsewhere. The person has to decide again.</summary>
    NeedsReview,
}

/// <summary>One event as this phone shows it: confirmed facts beside any unconfirmed choice.</summary>
/// <param name="Event">The confirmed snapshot. Its Going count never includes an unconfirmed choice.</param>
/// <param name="State">Whether the latest choice is confirmed, pending or waiting for review.</param>
/// <param name="LocalAnswer">The unconfirmed choice, or null when nothing is waiting.</param>
/// <param name="OperationId">Identifies the unconfirmed choice, or null when nothing is waiting.</param>
/// <param name="ChosenForStartsAt">The start time the person saw when choosing, for comparison after a move.</param>
public sealed record LocalRsvp(
    EventSnapshot Event,
    RsvpSyncState State,
    RsvpAnswer? LocalAnswer,
    Guid? OperationId,
    DateTimeOffset? ChosenForStartsAt);
