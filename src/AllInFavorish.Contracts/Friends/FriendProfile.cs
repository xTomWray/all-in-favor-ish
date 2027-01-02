namespace AllInFavorish.Contracts.Friends;

/// <summary>What the signed-in person sees when they open a friend.</summary>
/// <param name="Friend">The friend.</param>
/// <param name="SharedGroups">The groups of both people by name. A group of only the friend's is never mentioned.</param>
/// <param name="FriendCount">
/// How many people the signed-in person can find in the friend's list, or null when the friend keeps the list private.
/// It doesn't count people who are left out of the list, because a difference would give them away.
/// </param>
public sealed record FriendProfile(FriendSummary Friend, IReadOnlyList<SharedGroup> SharedGroups, int? FriendCount);
