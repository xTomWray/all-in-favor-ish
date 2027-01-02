namespace AllInFavorish.Contracts.Invitations;

/// <summary>The signed-in person's unfinished invitations. Expired and accepted ones are left out.</summary>
/// <param name="Sent">What they sent, newest first.</param>
/// <param name="Received">What was sent to them, and what they accepted and the sender hasn't confirmed, newest first.</param>
public sealed record InvitationList(IReadOnlyList<SentInvitation> Sent, IReadOnlyList<ReceivedInvitation> Received);
