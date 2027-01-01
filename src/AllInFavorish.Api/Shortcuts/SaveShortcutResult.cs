namespace AllInFavorish.Api.Shortcuts;

/// <summary>What happened to a shortcut that somebody wanted to save.</summary>
internal enum SaveShortcutResult
{
    /// <summary>It is saved.</summary>
    Saved,

    /// <summary>Nothing was saved, because the caller isn't in the group.</summary>
    NotAMember,

    /// <summary>Nothing was saved, because somebody in it isn't in the group, or no longer.</summary>
    MembersChanged,
}
