namespace AllInFavorish.Contracts.Invitations;

/// <summary>Accepts an invitation with the recipient's choice. The first accepted choice is final.</summary>
/// <param name="Code">The secret from the link. It can be null when the invitation was sent to the signed-in person's account.</param>
/// <param name="JoinGroup">True only when a group was offered and Join is still checked.</param>
public sealed record AcceptInvitationRequest(string? Code, bool JoinGroup);
