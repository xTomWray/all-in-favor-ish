namespace AllInFavorish.Core.Rsvps;

/// <summary>Keeps confirmed events and unconfirmed RSVPs for one account across restarts.</summary>
/// <remarks>Each method is one transaction: either all of its changes are saved or none are.</remarks>
public interface IRsvpStore
{
    /// <summary>Reads one event with any waiting choice.</summary>
    /// <param name="eventId">Identifies the event.</param>
    /// <returns>The event, or null when this phone doesn't hold it.</returns>
    LocalRsvp? Find(Guid eventId);

    /// <summary>Reads every event on this phone with any waiting choice, earliest first.</summary>
    /// <returns>The events, or an empty list.</returns>
    IReadOnlyList<LocalRsvp> List();

    /// <summary>Saves an explicit choice for the schedule and answer currently on this phone.</summary>
    /// <remarks>It replaces an unsent choice. It also settles a choice that was waiting for review.</remarks>
    /// <param name="eventId">Identifies the event.</param>
    /// <param name="answer">The choice.</param>
    /// <returns>The event with the saved choice.</returns>
    /// <exception cref="InvalidOperationException">The event is unknown or cancelled.</exception>
    LocalRsvp Choose(Guid eventId, RsvpAnswer answer);

    /// <summary>Drops a choice that is waiting for review and keeps the confirmed answer. Sends nothing.</summary>
    /// <param name="eventId">Identifies the event.</param>
    void KeepConfirmed(Guid eventId);

    /// <summary>Saves a newer confirmed event and moves an outdated unsent choice to review.</summary>
    /// <param name="snapshot">The confirmed event. An older snapshot is ignored.</param>
    void Refresh(EventSnapshot snapshot);

    /// <summary>Freezes and returns the next command to send.</summary>
    /// <remarks>A command whose outcome is unknown is returned again, unchanged, before a later choice.</remarks>
    /// <param name="skip">Events already handled in this pass.</param>
    /// <returns>The command, or null when nothing can be sent.</returns>
    RsvpCommand? TakeNext(IReadOnlySet<Guid> skip);

    /// <summary>Applies a definite outcome. An outcome for a command that is no longer waiting changes nothing.</summary>
    /// <param name="command">The command that was sent.</param>
    /// <param name="outcome">Its outcome.</param>
    void Complete(RsvpCommand command, RsvpOutcome outcome);
}
