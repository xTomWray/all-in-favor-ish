namespace AllInFavorish.Contracts.Groups;

/// <summary>Every group that the signed-in person belongs to now.</summary>
/// <param name="Groups">The groups by name. Empty when there are none.</param>
public sealed record GroupList(IReadOnlyList<GroupSummary> Groups);
