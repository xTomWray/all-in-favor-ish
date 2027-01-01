using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Contracts.Shortcuts;

/// <summary>Everything that helps the signed-in person choose people of one group.</summary>
/// <param name="Members">The current members by name. The other lists name them by membershipId.</param>
/// <param name="Guys">The members who chose Guys themselves.</param>
/// <param name="Girls">The members who chose Girls themselves.</param>
/// <param name="Custom">The person's own shortcuts by name.</param>
public sealed record GroupShortcuts(
    IReadOnlyList<GroupMember> Members, IReadOnlyList<Guid> Guys, IReadOnlyList<Guid> Girls, IReadOnlyList<Shortcut> Custom);
