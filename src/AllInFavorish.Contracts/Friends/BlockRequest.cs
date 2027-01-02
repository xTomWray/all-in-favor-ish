namespace AllInFavorish.Contracts.Friends;

/// <summary>Says where the signed-in person found the person to block.</summary>
/// <param name="ThroughFriendshipId">The friend in whose list the person was found, or null to block a direct friend.</param>
public sealed record BlockRequest(Guid? ThroughFriendshipId);
