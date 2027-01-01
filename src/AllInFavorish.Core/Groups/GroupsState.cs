namespace AllInFavorish.Core.Groups;

/// <summary>What the group screen can show right now.</summary>
public enum GroupsState
{
    /// <summary>The first read has not finished.</summary>
    Loading,

    /// <summary>There is at least one group.</summary>
    Ready,

    /// <summary>Reading worked and found nothing.</summary>
    Empty,

    /// <summary>Nobody is signed in, so there is nobody who could have a group.</summary>
    SignedOut,

    /// <summary>The saved groups could not be opened or read. They are still on the phone.</summary>
    Locked,
}
