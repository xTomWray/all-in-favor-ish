using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Api.Groups;

/// <summary>A current membership, with the account that the service must never show to others.</summary>
/// <param name="AccountId">The member's account.</param>
/// <param name="Member">The member, as the others see them.</param>
internal sealed record Membership(string AccountId, GroupMember Member);
