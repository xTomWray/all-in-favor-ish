namespace AllInFavorish.Core.Rsvps;

/// <summary>Sends waiting RSVPs one at a time and records their outcomes.</summary>
/// <param name="store">The account's local store.</param>
/// <param name="service">The shared service.</param>
public sealed class RsvpSynchronizer(IRsvpStore store, IRsvpService service)
{
    private int _running;

    /// <summary>Sends everything that can be sent now.</summary>
    /// <param name="cancellationToken">Stops the pass. Saved choices stay queued.</param>
    /// <returns>
    /// True when every waiting choice got a definite outcome. False when the network failed or another pass is running.
    /// </returns>
    public async Task<bool> DrainAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return false;
        }

        try
        {
            var unreachable = new HashSet<Guid>();
            while (store.TakeNext(unreachable) is { } command)
            {
                cancellationToken.ThrowIfCancellationRequested();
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

            return unreachable.Count == 0;
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }
}
