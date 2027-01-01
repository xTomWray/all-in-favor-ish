namespace AllInFavorish.Contracts.Friends;

/// <summary>The people whom a direct friend knows and whom the signed-in person may see.</summary>
/// <param name="People">The people by name. Nothing tells whether somebody was left out.</param>
public sealed record FriendsOfFriend(IReadOnlyList<ListedPerson> People)
{
    /// <summary>The longest search that the service accepts, in characters.</summary>
    public const int MaxSearchLength = 50;
}
