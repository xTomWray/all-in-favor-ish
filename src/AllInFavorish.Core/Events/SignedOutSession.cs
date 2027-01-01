using AllInFavorish.Core.Friends;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Core.Events;

/// <summary>A session without an account, so every screen is empty.</summary>
public sealed class SignedOutSession : IAccountSession, IGroupSession, IFriendSession
{
    /// <inheritdoc/>
    public Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult<RsvpRepository?>(null);

    /// <inheritdoc/>
    public Task<GroupRepository?> OpenGroupsAsync(CancellationToken cancellationToken) => Task.FromResult<GroupRepository?>(null);

    /// <inheritdoc/>
    public Task<IFriendService?> OpenFriendsAsync(CancellationToken cancellationToken) => Task.FromResult<IFriendService?>(null);
}
