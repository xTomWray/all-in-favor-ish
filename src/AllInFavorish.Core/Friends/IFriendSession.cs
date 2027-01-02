namespace AllInFavorish.Core.Friends;

/// <summary>Gives the friend screens the service as the account that is signed in on this phone.</summary>
public interface IFriendSession
{
    /// <summary>Gets the account's friends. Later calls return the same object until the account changes.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The service, or null when nobody is signed in.</returns>
    Task<IFriendService?> OpenFriendsAsync(CancellationToken cancellationToken);
}
