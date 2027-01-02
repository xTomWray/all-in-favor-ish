using AllInFavorish.Core.Friends;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Invitations;
using AllInFavorish.Core.Partners;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Core.Events;

/// <summary>A session without an account, so every screen is empty.</summary>
public sealed class SignedOutSession : IAccountSession, IGroupSession, IFriendSession, IShortcutSession, IInvitationSession, IPartnerSession, ISharedEvents
{
    /// <inheritdoc/>
    public Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult<RsvpRepository?>(null);

    /// <inheritdoc/>
    public Task<GroupRepository?> OpenGroupsAsync(CancellationToken cancellationToken) => Task.FromResult<GroupRepository?>(null);

    /// <inheritdoc/>
    public Task<IFriendService?> OpenFriendsAsync(CancellationToken cancellationToken) => Task.FromResult<IFriendService?>(null);

    /// <inheritdoc/>
    public Task<IShortcutService?> OpenShortcutsAsync(CancellationToken cancellationToken) => Task.FromResult<IShortcutService?>(null);

    /// <inheritdoc/>
    public Task<IReadOnlyList<EventSnapshot>?> ListSharedAsync(Guid friendshipId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EventSnapshot>?>(null);

    /// <inheritdoc/>
    public Task<IInvitationService?> OpenInvitationsAsync(CancellationToken cancellationToken) => Task.FromResult<IInvitationService?>(null);

    /// <inheritdoc/>
    public Task<IPartnerService?> OpenPartnersAsync(CancellationToken cancellationToken) => Task.FromResult<IPartnerService?>(null);
}
