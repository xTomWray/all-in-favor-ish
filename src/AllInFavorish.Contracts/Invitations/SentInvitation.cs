namespace AllInFavorish.Contracts.Invitations;

/// <summary>An invitation, as its sender sees it.</summary>
/// <param name="InvitationId">Identifies the invitation. Knowing it gives no access.</param>
/// <param name="RecipientName">Whom the sender invited.</param>
/// <param name="GroupName">The offered group, or null.</param>
/// <param name="Status">How far it has come.</param>
/// <param name="AcceptedBy">The display name of whoever accepted it, or null.</param>
/// <param name="JoinsGroup">Whether that person wants to join the group.</param>
/// <param name="Code">The secret that the link carries. It is the same each time, so two messages lead to one invitation.</param>
/// <param name="ExpiresAt">When it stops working.</param>
/// <param name="NeedsConfirmation">Whether the sender has to confirm the person who accepts it.</param>
public sealed record SentInvitation(
    Guid InvitationId,
    string RecipientName,
    string? GroupName,
    InvitationStatus Status,
    string? AcceptedBy,
    bool JoinsGroup,
    string Code,
    DateTimeOffset ExpiresAt,
    bool NeedsConfirmation);
