using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Core.Groups;

/// <summary>The shared service, as the signed-in person may use it.</summary>
/// <remarks>A missing or unexpected answer is an <see cref="HttpRequestException"/> or a cancellation.</remarks>
public interface IGroupService
{
    /// <summary>Lists the groups that the person belongs to now.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The groups, or an empty list.</returns>
    Task<IReadOnlyList<GroupSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Reads one group and its current members.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The group, or null when the person doesn't belong to it.</returns>
    Task<GroupDetails?> FindAsync(Guid groupId, CancellationToken cancellationToken);

    /// <summary>Creates a group. After any failure but a refusal, the service may still have created it.</summary>
    /// <param name="request">The same request for every retry.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The group.</returns>
    /// <exception cref="GroupRefusedException">The service will never accept this request.</exception>
    Task<GroupDetails> CreateAsync(CreateGroupRequest request, CancellationToken cancellationToken);
}
