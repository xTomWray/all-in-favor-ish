namespace AllInFavorish.Contracts.Invitations;

/// <summary>Asks to look at an invitation that arrived as a link.</summary>
/// <param name="Code">The secret from the link. It is sent here and not in an address, which logs would keep.</param>
public sealed record OpenInvitationRequest(string Code);
