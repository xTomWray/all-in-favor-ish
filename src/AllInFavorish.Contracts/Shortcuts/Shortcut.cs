namespace AllInFavorish.Contracts.Shortcuts;

/// <summary>People of one group whom the signed-in person saved under a name. Nobody else sees it.</summary>
/// <param name="ShortcutId">Identifies the shortcut.</param>
/// <param name="Name">Its name, for example "Board games".</param>
/// <param name="MembershipIds">The people who are still in the group. Empty when all of them left.</param>
public sealed record Shortcut(Guid ShortcutId, string Name, IReadOnlyList<Guid> MembershipIds);
