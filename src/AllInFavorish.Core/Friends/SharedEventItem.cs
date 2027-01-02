namespace AllInFavorish.Core.Friends;

/// <summary>An upcoming event as a row on a friend's profile.</summary>
/// <param name="EventId">Identifies the event.</param>
/// <param name="Title">The event's name.</param>
/// <param name="WhenText">The day and time in the user's time zone.</param>
public sealed record SharedEventItem(Guid EventId, string Title, string WhenText)
{
    /// <summary>Gets the row as one sentence for a screen reader.</summary>
    public string Summary => $"{Title}, {WhenText}";
}
