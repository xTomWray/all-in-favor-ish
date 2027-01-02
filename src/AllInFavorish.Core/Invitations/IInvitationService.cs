using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;

namespace AllInFavorish.Core.Invitations;

/// <summary>The shared service's invitations to the app, as the signed-in person may use them.</summary>
/// <remarks>
/// Nothing is saved on the phone. A missing or unexpected answer is an <see cref="HttpRequestException"/> or a cancellation.
/// Every change can be sent again.
/// </remarks>
public interface IInvitationService
{
    /// <summary>Lists the person's unfinished invitations.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>What they sent and what is for them.</returns>
    Task<InvitationList> ListAsync(CancellationToken cancellationToken);

    /// <summary>Lists the groups that the person may offer now.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The groups by name.</returns>
    Task<IReadOnlyList<GroupSummary>> ListGroupsAsync(CancellationToken cancellationToken);

    /// <summary>Creates an invitation.</summary>
    /// <param name="invitationId">The same for every retry.</param>
    /// <param name="request">Whom to invite, and the group to offer.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The invitation with its code.</returns>
    /// <exception cref="InvitationRefusedException">The service will never accept this request.</exception>
    Task<SentInvitation> CreateAsync(Guid invitationId, CreateInvitationRequest request, CancellationToken cancellationToken);

    /// <summary>Withdraws an unfinished invitation, or refuses whoever accepted it.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once nobody can use it.</returns>
    Task WithdrawAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Confirms the person who accepted an invitation for somebody new.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the two are friends.</returns>
    /// <exception cref="InvitationRefusedException">Nobody waits any more, or the group has become unavailable.</exception>
    Task ConfirmAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Looks at the invitation behind a link. This changes nothing.</summary>
    /// <param name="code">The code from the link.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The invitation, or null when this person can't use it.</returns>
    Task<ReceivedInvitation?> OpenAsync(string code, CancellationToken cancellationToken);

    /// <summary>Accepts an invitation with the person's choice.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="code">The code from the link, or null when the invitation is for the person's account.</param>
    /// <param name="joinGroup">True only when a group was offered and Join is still checked.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The invitation with the choice that counts, which is the first one.</returns>
    /// <exception cref="InvitationRefusedException">It can't be used, or the group can't be joined.</exception>
    Task<ReceivedInvitation> AcceptAsync(Guid invitationId, string? code, bool joinGroup, CancellationToken cancellationToken);

    /// <summary>Reads what a group's owner decided.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The settings, or null when the person isn't in the group.</returns>
    Task<GroupSettings?> ReadSettingsAsync(Guid groupId, CancellationToken cancellationToken);

    /// <summary>Saves what a group's owner decided.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="settings">The decision.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>False when the person doesn't own the group, so nothing was saved.</returns>
    Task<bool> SaveSettingsAsync(Guid groupId, GroupSettings settings, CancellationToken cancellationToken);
}
