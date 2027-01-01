namespace AllInFavorish.Core.Rsvps;

/// <summary>Sends waiting RSVPs one at a time and records their outcomes.</summary>
/// <param name="store">The account's local store.</param>
/// <param name="service">The shared service.</param>
public sealed class RsvpSynchronizer(IRsvpStore store, IRsvpService service)
{
    private Task _lastPass = Task.CompletedTask;

    /// <summary>Sends everything that can be sent now.</summary>
    /// <remarks>
    /// Only one pass sends at a time. A later call waits for its turn, so nothing is left behind when the earlier pass was
    /// cancelled, for example because the app was suspended and came straight back.
    /// </remarks>
    /// <param name="cancellationToken">Stops the pass. Saved choices stay queued.</param>
    /// <returns>True when every waiting choice got a definite outcome. False when the network failed.</returns>
    public async Task<bool> DrainAsync(CancellationToken cancellationToken = default)
    {
        // Waiting ignores the cancellation, because a pass that gave up early would let the next one start too soon.
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Interlocked.Exchange(ref _lastPass, done.Task).ConfigureAwait(false);
        try
        {
            var unreachable = new HashSet<Guid>();
            while (true)
            {
                // First, because taking a command freezes it. A later tap could then no longer replace it.
                cancellationToken.ThrowIfCancellationRequested();
                if (store.TakeNext(unreachable) is not { } command)
                {
                    return unreachable.Count == 0;
                }

                try
                {
                    var outcome = await service.SendAsync(command, cancellationToken).ConfigureAwait(false);
                    store.Complete(command, outcome);
                }
                catch (HttpRequestException)
                {
                    // The outcome is unknown. The same command is sent again on a later pass, and one failing event
                    // doesn't hold up the others.
                    unreachable.Add(command.EventId);
                }
            }
        }
        finally
        {
            done.SetResult();
        }
    }
}
