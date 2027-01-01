namespace AllInFavorish.Core.Shortcuts;

/// <summary>What a shortcut screen can show right now.</summary>
public enum ShortcutsState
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
