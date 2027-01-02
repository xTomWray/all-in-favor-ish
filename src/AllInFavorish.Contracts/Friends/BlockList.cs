namespace AllInFavorish.Contracts.Friends;

/// <summary>Everybody whom the signed-in person blocked.</summary>
/// <param name="Blocked">The people by name. Empty when there are none.</param>
public sealed record BlockList(IReadOnlyList<BlockedPerson> Blocked);
