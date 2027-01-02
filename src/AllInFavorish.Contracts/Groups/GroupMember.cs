namespace AllInFavorish.Contracts.Groups;

/// <summary>A current member, as the other members see them.</summary>
/// <param name="MembershipId">Identifies this stay in the group. A person who leaves and returns gets a new one.</param>
/// <param name="DisplayName">The name this person chose to show. Never an email address.</param>
/// <param name="Role">This member's role.</param>
/// <param name="IsYou">Whether this is the signed-in person.</param>
/// <param name="PartnerId">The membership of this member's partner in the same group, or null. Both agreed to be shown together.</param>
/// <param name="AsksYou">Whether this member asked to be shown as the signed-in person's partner. Nobody else can see that.</param>
public sealed record GroupMember(Guid MembershipId, string DisplayName, GroupRole Role, bool IsYou, Guid? PartnerId = null, bool AsksYou = false);
