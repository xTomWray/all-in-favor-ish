namespace AllInFavorish.Api.Groups;

/// <summary>What came of an attempt to change who belongs to a group or who owns it.</summary>
internal enum MembershipChange
{
    /// <summary>It is as the caller asked, perhaps since an earlier attempt.</summary>
    Done,

    /// <summary>The caller isn't in the group.</summary>
    NotAMember,

    /// <summary>Only the owner can do this.</summary>
    NotTheOwner,

    /// <summary>The owner can't leave while others are in the group. Somebody else has to own it first.</summary>
    OwnerMustTransfer,

    /// <summary>The chosen person isn't in the group.</summary>
    MemberNotFound,
}
