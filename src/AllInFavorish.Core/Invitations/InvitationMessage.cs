using System.Globalization;
using AllInFavorish.Contracts.Invitations;

namespace AllInFavorish.Core.Invitations;

/// <summary>The message that brings an invitation to its recipient. A text and an email carry the same link.</summary>
public static class InvitationMessage
{
    /// <summary>The subject of an email.</summary>
    public const string Subject = "Join me on All in Favor-ish";

    /// <summary>Writes the message.</summary>
    /// <param name="invitation">The invitation.</param>
    /// <returns>The whole text, which also works where a link can't be tapped.</returns>
    public static string For(SentInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        var what = invitation.GroupName is { } group ? $"Be my friend there, and join “{group}” if you like." : "Be my friend there.";
        return string.Create(
            CultureInfo.CurrentCulture,
            $"""
            Plan things with me on All in Favor-ish. {what}

            {InvitationLink.For(invitation.Code)}

            If the link doesn't open, copy this message and paste it in the app under Groups > Invitations. It works once, until {invitation.ExpiresAt.ToLocalTime():D}.
            """);
    }

    /// <summary>Says what will happen when the recipient accepts.</summary>
    /// <param name="invitation">The invitation.</param>
    /// <returns>One or two sentences for the sender.</returns>
    public static string Outcome(SentInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        var what = invitation.GroupName is { } group
            ? $"You become friends, and {invitation.RecipientName} can join “{group}”."
            : "You become friends. No group is offered.";
        return invitation.NeedsConfirmation ? $"{what} You confirm first that the right person accepted." : what;
    }
}
