namespace AllInFavorish.Contracts.Friends;

/// <summary>Somebody who accepted to be the signed-in person's friend. Being in the same group doesn't make a friend.</summary>
/// <param name="FriendshipId">Identifies this friendship. Two people who become friends again get a new one.</param>
/// <param name="DisplayName">The name this person chose to show. Never an email address.</param>
public sealed record FriendSummary(Guid FriendshipId, string DisplayName);
