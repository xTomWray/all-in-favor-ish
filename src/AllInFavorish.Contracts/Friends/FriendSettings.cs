namespace AllInFavorish.Contracts.Friends;

/// <summary>What the signed-in person decided about being found.</summary>
/// <param name="ShowInFriendsLists">
/// Whether friends of this person's friends can see them in those friends' lists. This is on until the person turns it off.
/// Direct friends see each other either way.
/// </param>
/// <param name="ShareFriendsList">Whether this person's friends can see whom this person knows, and how many.</param>
public sealed record FriendSettings(bool ShowInFriendsLists, bool ShareFriendsList);
