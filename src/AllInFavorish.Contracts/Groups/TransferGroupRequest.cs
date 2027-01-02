namespace AllInFavorish.Contracts.Groups;

/// <summary>Names the member who becomes the group's owner.</summary>
/// <param name="MembershipId">Another current member of the group.</param>
public sealed record TransferGroupRequest(Guid MembershipId);
