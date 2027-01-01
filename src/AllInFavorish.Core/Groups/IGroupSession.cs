namespace AllInFavorish.Core.Groups;

/// <summary>Gives the group screen the groups of the account that is signed in on this phone.</summary>
public interface IGroupSession
{
    /// <summary>Opens the account's groups. Later calls return the same repository until the account changes.</summary>
    /// <param name="cancellationToken">Stops waiting. It never undoes a finished open.</param>
    /// <returns>The account's groups, or null when nobody is signed in.</returns>
    Task<GroupRepository?> OpenGroupsAsync(CancellationToken cancellationToken);
}
