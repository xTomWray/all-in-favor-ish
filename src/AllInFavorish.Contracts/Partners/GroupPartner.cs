using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Contracts.Partners;

/// <summary>Whom the signed-in person chose as their partner, and the members of one group whom they could ask.</summary>
/// <param name="ChosenName">The chosen person's name, also when they aren't in this group. Null without a choice.</param>
/// <param name="IsConfirmed">Whether the two are partners. False while the other person hasn't accepted.</param>
/// <param name="Members">The group's current members, as the group itself lists them.</param>
public sealed record GroupPartner(string? ChosenName, bool IsConfirmed, IReadOnlyList<GroupMember> Members);
