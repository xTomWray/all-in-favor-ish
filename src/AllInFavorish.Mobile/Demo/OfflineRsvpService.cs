using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Mobile.Demo;

/// <summary>A service that can never be reached, so every choice stays pending. Debug builds only.</summary>
internal sealed class OfflineRsvpService : IRsvpService
{
    /// <inheritdoc/>
    public Task<RsvpOutcome> SendAsync(RsvpCommand command, CancellationToken cancellationToken) =>
        throw new HttpRequestException("The demo has no service.");
}
