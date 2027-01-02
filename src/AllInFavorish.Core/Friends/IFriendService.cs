using AllInFavorish.Contracts.Friends;

namespace AllInFavorish.Core.Friends;

/// <summary>The shared service's friends, as the signed-in person may see them.</summary>
/// <remarks>
/// Nothing is saved on the phone, because a saved list could show somebody who has opted out or ended a friendship since.
/// A missing or unexpected answer is an <see cref="HttpRequestException"/> or a cancellation. Every change can be sent again.
/// </remarks>
public interface IFriendService
{
    /// <summary>Lists the person's friends.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The friends by name.</returns>
    Task<IReadOnlyList<FriendSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Gets a friend and the groups of both people.</summary>
    /// <param name="friendshipId">The friendship.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The friend, or null when this friendship has ended.</returns>
    Task<FriendProfile?> FindAsync(Guid friendshipId, CancellationToken cancellationToken);

    /// <summary>Lists or searches the friends of a friend.</summary>
    /// <param name="friendshipId">The friendship with that friend.</param>
    /// <param name="search">A part of a name, or an empty text for everybody.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The people by name, or null when this friendship has ended.</returns>
    Task<FriendsOfFriend?> BrowseAsync(Guid friendshipId, string search, CancellationToken cancellationToken);

    /// <summary>Ends a friendship.</summary>
    /// <param name="friendshipId">The friendship.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once it has ended.</returns>
    Task RemoveAsync(Guid friendshipId, CancellationToken cancellationToken);

    /// <summary>Lists whom the person blocked.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The people by name.</returns>
    Task<IReadOnlyList<BlockedPerson>> ListBlocksAsync(CancellationToken cancellationToken);

    /// <summary>Blocks a friend, or somebody in a friend's list.</summary>
    /// <param name="personId">The friendship, or the person in the friend's list.</param>
    /// <param name="throughFriendshipId">The friend in whose list the person is, or null for a friend.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>False when the person can't be seen any more, so nobody was blocked.</returns>
    Task<bool> BlockAsync(Guid personId, Guid? throughFriendshipId, CancellationToken cancellationToken);

    /// <summary>Lifts a block.</summary>
    /// <param name="personId">The identifier from the list of blocks.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the block is gone.</returns>
    Task UnblockAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Reads what the person decided about being found.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The choices.</returns>
    Task<FriendSettings> ReadSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Saves what the person decided about being found.</summary>
    /// <param name="settings">Both choices.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once it is saved.</returns>
    Task SaveSettingsAsync(FriendSettings settings, CancellationToken cancellationToken);
}
