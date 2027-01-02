namespace AllInFavorish.Contracts.Friends;

/// <summary>A friend of a friend, as far as the signed-in person may see them.</summary>
/// <param name="PersonId">Identifies this person within this one friend's list. Knowing it gives no access.</param>
/// <param name="DisplayName">The name this person chose to show. Never an email address.</param>
/// <param name="Picture">Names a picture that the app has, or null when this person has none.</param>
public sealed record ListedPerson(Guid PersonId, string DisplayName, string? Picture = null);
