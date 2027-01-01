namespace AllInFavorish.Contracts.Friends;

/// <summary>Every friend of the signed-in person.</summary>
/// <param name="Friends">The friends by name. Empty when there are none.</param>
public sealed record FriendList(IReadOnlyList<FriendSummary> Friends);
