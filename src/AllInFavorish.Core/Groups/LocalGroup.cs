using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Core.Groups;

/// <summary>A group as this phone last saw it.</summary>
/// <param name="Group">The group and its members.</param>
/// <param name="IsCurrent">Whether the person is looking at this group. At most one group is current.</param>
public sealed record LocalGroup(GroupDetails Group, bool IsCurrent);
