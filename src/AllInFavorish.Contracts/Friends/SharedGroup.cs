namespace AllInFavorish.Contracts.Friends;

/// <summary>A group that the signed-in person and a friend both belong to now.</summary>
/// <param name="GroupId">Identifies the group. Knowing it gives no access.</param>
/// <param name="Name">The group's name.</param>
public sealed record SharedGroup(Guid GroupId, string Name);
