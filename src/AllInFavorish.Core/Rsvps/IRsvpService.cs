namespace AllInFavorish.Core.Rsvps;

/// <summary>Sends RSVP commands to the shared service.</summary>
public interface IRsvpService
{
    /// <summary>Sends one command.</summary>
    /// <param name="command">The command, unchanged on every retry.</param>
    /// <param name="cancellationToken">Stops waiting. The service may still have committed the command.</param>
    /// <returns>The definite outcome.</returns>
    /// <exception cref="HttpRequestException">No reply arrived, so the outcome is unknown.</exception>
    Task<RsvpOutcome> SendAsync(RsvpCommand command, CancellationToken cancellationToken);
}
