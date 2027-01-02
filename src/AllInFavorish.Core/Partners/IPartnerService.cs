using AllInFavorish.Contracts.Partners;

namespace AllInFavorish.Core.Partners;

/// <summary>The shared service's partner choices, as the signed-in person may use them.</summary>
/// <remarks>
/// A missing or unexpected answer is an <see cref="HttpRequestException"/> or a cancellation. Every change can be sent again.
/// </remarks>
public interface IPartnerService
{
    /// <summary>Reads the person's choice and the members of a group.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The choice and the members, or null when the person isn't in the group.</returns>
    Task<GroupPartner?> FindAsync(Guid groupId, CancellationToken cancellationToken);

    /// <summary>Asks a member to be shown as partners, or accepts when that member asked first.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The other member.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>False when the person already chose somebody else or the group has changed, so that nothing was saved.</returns>
    Task<bool> AskAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>Refuses a member who asked.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The member.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the question is gone.</returns>
    Task DeclineAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>Takes back the person's choice, for both partners.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the person has no partner.</returns>
    Task EndAsync(CancellationToken cancellationToken);
}
