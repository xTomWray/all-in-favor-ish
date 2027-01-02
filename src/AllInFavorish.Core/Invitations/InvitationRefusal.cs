namespace AllInFavorish.Core.Invitations;

/// <summary>Why the service will not do something with an invitation, however often it is asked.</summary>
public enum InvitationRefusal
{
    /// <summary>It is unknown, expired, withdrawn, used or for somebody else, or the invited person can't be seen.</summary>
    Unusable,

    /// <summary>The group can't be offered or joined. Nothing else was done.</summary>
    GroupUnavailable,

    /// <summary>The same person has an unfinished invitation with the same group.</summary>
    AlreadyInvited,
}
