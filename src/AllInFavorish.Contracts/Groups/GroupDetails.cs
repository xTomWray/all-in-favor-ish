namespace AllInFavorish.Contracts.Groups;

/// <summary>A group with the people who belong to it now.</summary>
/// <param name="GroupId">Identifies the group. Knowing it gives no access.</param>
/// <param name="Name">The group's name.</param>
/// <param name="Role">The signed-in person's own role.</param>
/// <param name="Members">The current members by name, including the signed-in person. Partners stand next to each other.</param>
public sealed record GroupDetails(Guid GroupId, string Name, GroupRole Role, IReadOnlyList<GroupMember> Members);
