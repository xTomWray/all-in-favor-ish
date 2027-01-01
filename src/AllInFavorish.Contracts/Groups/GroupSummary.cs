namespace AllInFavorish.Contracts.Groups;

/// <summary>A group that the signed-in person belongs to now.</summary>
/// <param name="GroupId">Identifies the group. Knowing it gives no access.</param>
/// <param name="Name">The group's name.</param>
/// <param name="Role">The signed-in person's own role.</param>
public sealed record GroupSummary(Guid GroupId, string Name, GroupRole Role);
