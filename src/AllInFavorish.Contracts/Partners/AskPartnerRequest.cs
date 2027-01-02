namespace AllInFavorish.Contracts.Partners;

/// <summary>Names the member whom the signed-in person wants to be shown with.</summary>
/// <param name="MembershipId">Another current member of the group.</param>
public sealed record AskPartnerRequest(Guid MembershipId);
