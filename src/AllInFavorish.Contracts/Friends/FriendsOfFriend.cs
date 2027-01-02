namespace AllInFavorish.Contracts.Friends;

/// <summary>The people whom a direct friend knows and whom the signed-in person may see.</summary>
/// <param name="People">The people by name. Nothing tells whether somebody was left out.</param>
/// <param name="IsShared">Whether the friend lets friends see this list. When it is false, there is never anybody in it.</param>
public sealed record FriendsOfFriend(IReadOnlyList<ListedPerson> People, bool IsShared)
{
    /// <summary>The longest search that the service accepts, in characters.</summary>
    public const int MaxSearchLength = 50;
}
