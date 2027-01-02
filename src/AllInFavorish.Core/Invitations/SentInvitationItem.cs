using System.Globalization;
using AllInFavorish.Contracts.Invitations;

namespace AllInFavorish.Core.Invitations;

/// <summary>One of the person's own unfinished invitations, as the list shows it.</summary>
/// <param name="Invitation">The invitation.</param>
public sealed record SentInvitationItem(SentInvitation Invitation)
{
    /// <summary>Gets whom the person invited.</summary>
    public string Name => Invitation.RecipientName;

    /// <summary>Gets a value indicating whether somebody accepted and the person has to say who that is.</summary>
    public bool IsWaiting => Invitation.Status == InvitationStatus.Waiting;

    /// <summary>Gets a value indicating whether the invitation can still be shared.</summary>
    public bool IsOpen => Invitation.Status == InvitationStatus.Open;

    /// <summary>Gets what was offered and what happened since.</summary>
    public string Detail => IsWaiting
        ? $"{Invitation.AcceptedBy} accepted{Wish}. Is this the right person?"
        : string.Create(
            CultureInfo.CurrentCulture,
            $"{(Invitation.GroupName is { } group ? $"Offers “{group}”" : "Friends only")}. Not accepted yet. Works until {Invitation.ExpiresAt.ToLocalTime():M}.");

    private string Wish => Invitation switch
    {
        { GroupName: null } => string.Empty,
        { JoinsGroup: true } => $" and wants to join “{Invitation.GroupName}”",
        _ => $" without joining “{Invitation.GroupName}”",
    };
}
