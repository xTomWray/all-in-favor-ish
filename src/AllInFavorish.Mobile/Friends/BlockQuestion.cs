namespace AllInFavorish.Mobile.Friends;

/// <summary>Asks before somebody is blocked, with the same words everywhere.</summary>
internal static class BlockQuestion
{
    /// <summary>Asks whether to block a person.</summary>
    /// <param name="page">The page that is on screen.</param>
    /// <param name="name">The person's name.</param>
    /// <returns>True when the answer is to block.</returns>
    public static Task<bool> AskAsync(Page page, string name) => page.DisplayAlertAsync(
        $"Block {name}?",
        "You can't be friends, and you won't find each other in friends' lists. They aren't told. Your shared groups stay as they are.",
        "Block",
        "Cancel");
}
