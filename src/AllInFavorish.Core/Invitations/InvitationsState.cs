namespace AllInFavorish.Core.Invitations;

/// <summary>What an invitation screen can show.</summary>
public enum InvitationsState
{
    /// <summary>The service hasn't answered yet.</summary>
    Loading,

    /// <summary>The service answered.</summary>
    Ready,

    /// <summary>Nobody is signed in on this phone.</summary>
    SignedOut,

    /// <summary>The service can't be reached.</summary>
    Unavailable,

    /// <summary>This person can't use the invitation or the group that the screen is for.</summary>
    Unusable,
}
