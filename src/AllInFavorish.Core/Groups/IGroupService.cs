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

    /// <summary>Leaves a group or, as its owner, removes somebody else. It can be sent again.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The stay in the group that ends.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the membership is over.</returns>
    /// <exception cref="GroupRefusedException">The person may not do this, or has to hand the group over first.</exception>
    Task EndMembershipAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>Makes another member the owner. It can be sent again.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The next owner's stay in the group.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the group is handed over.</returns>
    /// <exception cref="GroupRefusedException">The person doesn't own the group, or the other one has left.</exception>
    Task TransferAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken);
}
