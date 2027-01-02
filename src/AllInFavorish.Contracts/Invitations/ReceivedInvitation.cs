namespace AllInFavorish.Contracts.Invitations;

/// <summary>An invitation, as its recipient sees it. Looking at it changes nothing.</summary>
/// <param name="InvitationId">Identifies the invitation. Knowing it gives no access.</param>
/// <param name="SenderName">Who sent it.</param>
/// <param name="Group">The offered group, or null when it is an invitation to be friends only.</param>
/// <param name="Status">How far it has come.</param>
/// <param name="JoinsGroup">Whether the recipient chose to join the group. False until they accept.</param>
/// <param name="ExpiresAt">When it stops working.</param>
/// <param name="NeedsConfirmation">Whether the sender has to confirm the recipient after they accept.</param>
public sealed record ReceivedInvitation(
    Guid InvitationId,
    string SenderName,
    OfferedGroup? Group,
    InvitationStatus Status,
    bool JoinsGroup,
    DateTimeOffset ExpiresAt,
    bool NeedsConfirmation);
