namespace AllInFavorish.Contracts.Friends;

/// <summary>Somebody whom the signed-in person blocked. The other person isn't told.</summary>
/// <param name="PersonId">The identifier that the block was made with.</param>
/// <param name="DisplayName">The person's name at the time of the block.</param>
public sealed record BlockedPerson(Guid PersonId, string DisplayName);
