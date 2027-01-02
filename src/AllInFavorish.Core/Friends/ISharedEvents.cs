using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Core.Friends;

/// <summary>Knows which events on this phone a friend is invited to as well.</summary>
public interface ISharedEvents
{
    /// <summary>Lists the events to which the signed-in person and a friend are both invited, past ones included.</summary>
    /// <param name="friendshipId">The friendship.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>
    /// The events, earliest first, or null when this phone can't tell who else is invited. An invitation says nothing about
    /// the friend's answer.
    /// </returns>
    Task<IReadOnlyList<EventSnapshot>?> ListSharedAsync(Guid friendshipId, CancellationToken cancellationToken);
}
