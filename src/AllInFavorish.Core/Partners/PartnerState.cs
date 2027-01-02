namespace AllInFavorish.Core.Partners;

/// <summary>What the partner screen can show right now.</summary>
public enum PartnerState
{
    /// <summary>The service hasn't answered yet.</summary>
    Loading,

    /// <summary>The service has answered.</summary>
    Ready,

    /// <summary>Nobody is signed in.</summary>
    SignedOut,

    /// <summary>The service can't be reached.</summary>
    Unavailable,

    /// <summary>The person isn't in this group any more.</summary>
    NotAMember,
}
