using AllInFavorish.Core.Plans;

namespace AllInFavorish.Core.Rsvps;

/// <summary>The one source of RSVP state for every screen of an account.</summary>
/// <param name="store">The account's local store.</param>
/// <param name="synchronizer">Sends waiting choices.</param>
public sealed class RsvpRepository(IRsvpStore store, RsvpSynchronizer synchronizer)
{
    private readonly Lock _gate = new();
    private Task _lastSave = Task.CompletedTask;

    /// <summary>Occurs after saved state may have changed. It can be raised on any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads every event on this phone, earliest first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The events, or an empty list.</returns>
    public Task<IReadOnlyList<LocalRsvp>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.Run(store.List, cancellationToken);

    /// <summary>Reads one event.</summary>
    /// <param name="eventId">Identifies the event.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The event, or null when this phone doesn't hold it.</returns>
    public Task<LocalRsvp?> FindAsync(Guid eventId, CancellationToken cancellationToken = default) =>
        Task.Run(() => store.Find(eventId), cancellationToken);

    /// <summary>Saves a choice on this phone. It takes no cancellation, so leaving a screen can't undo it.</summary>
    /// <remarks>Choices are saved in the order of the calls, so the latest tap always wins.</remarks>
    /// <param name="eventId">Identifies the event.</param>
    /// <param name="answer">The choice.</param>
    /// <returns>A task that completes once the choice survives a restart.</returns>
    public async Task ChooseAsync(Guid eventId, RsvpAnswer answer)
    {
        await InOrderAsync(() => store.Choose(eventId, answer)).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Keeps the confirmed answer and drops the choice that was waiting for review.</summary>
    /// <param name="eventId">Identifies the event.</param>
    /// <returns>A task that completes once the decision is saved.</returns>
    public async Task KeepConfirmedAsync(Guid eventId)
    {
        await InOrderAsync(() => store.KeepConfirmed(eventId)).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Creates or changes a plan that exists only on this phone.</summary>
    /// <param name="plan">The whole plan.</param>
    /// <returns>A task that completes once the plan survives a restart.</returns>
    public async Task SavePlanAsync(PlanDraft plan)
    {
        await Task.Run(() => store.SavePlan(plan)).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Deletes a plan that exists only on this phone.</summary>
    /// <param name="planId">Identifies the plan.</param>
    /// <returns>A task that completes once the plan is gone.</returns>
    public async Task DeletePlanAsync(Guid planId)
    {
        await Task.Run(() => store.DeletePlan(planId)).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Sends waiting choices.</summary>
    /// <param name="cancellationToken">Stops sending. Saved choices stay queued.</param>
    /// <returns>True when nothing is left waiting for the network.</returns>
    public async Task<bool> SyncAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await synchronizer.DrainAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Two tasks from the thread pool may run in either order. A save that failed doesn't hold up the next one.
    private Task InOrderAsync(Action save)
    {
        lock (_gate)
        {
            return _lastSave = _lastSave.ContinueWith(
                _ => save(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }
}
