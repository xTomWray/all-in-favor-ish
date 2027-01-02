using AllInFavorish.Contracts.Invitations;

namespace AllInFavorish.Core.Invitations;

/// <summary>An invitation for the person, as the list shows it.</summary>
/// <param name="Invitation">The invitation.</param>
public sealed record ReceivedInvitationItem(ReceivedInvitation Invitation)
{
    /// <summary>Gets who sent it.</summary>
    public string Title => $"From {Invitation.SenderName}";

    /// <summary>Gets a value indicating whether the person can still decide.</summary>
    public bool IsOpen => Invitation.Status == InvitationStatus.Open;

    /// <summary>Gets what is offered, or what the person waits for.</summary>
    public string Detail => IsOpen
        ? Invitation.Group is { } group ? $"Be friends, and join “{group.Name}” if you like" : "Be friends"
        : $"You accepted. {Invitation.SenderName} has to confirm that it's you.";
}
