using AllInFavorish.Contracts.Friends;

namespace AllInFavorish.Api.Friends;

/// <summary>A friend together with their account, which must never leave the service.</summary>
/// <param name="AccountId">The friend's account.</param>
/// <param name="Friend">What the caller may see.</param>
/// <param name="FriendCount">How many of the friend's friends the caller can find, or null when the friend keeps that private.</param>
internal sealed record Friendship(string AccountId, FriendSummary Friend, int? FriendCount);
