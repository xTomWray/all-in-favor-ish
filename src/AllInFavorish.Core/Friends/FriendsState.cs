namespace AllInFavorish.Core.Friends;

/// <summary>What a friend screen can show right now.</summary>
public enum FriendsState
{
    /// <summary>The service hasn't answered yet.</summary>
    Loading,

    /// <summary>There is at least one person.</summary>
    Ready,

    /// <summary>The service answered, and there is nobody.</summary>
    Empty,

    /// <summary>Nobody is signed in on this phone.</summary>
    SignedOut,

    /// <summary>The service can't be reached. An old list is not shown, because it may not be allowed any more.</summary>
    Unavailable,

    /// <summary>The friend keeps this list private.</summary>
    Private,

    /// <summary>The friendship whose list this was has ended.</summary>
    Ended,
}
