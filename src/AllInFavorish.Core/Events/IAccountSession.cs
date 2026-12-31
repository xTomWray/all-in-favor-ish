using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Core.Events;

/// <summary>Gives every screen the state of the account that is signed in on this phone.</summary>
public interface IAccountSession
{
    /// <summary>Opens the account's saved state. Later calls return the same repository.</summary>
    /// <param name="cancellationToken">Stops waiting. It never undoes a finished open.</param>
    /// <returns>The account's repository, or null when nobody is signed in.</returns>
    /// <remarks>Any other failure is an exception. Calling again after one is a new attempt.</remarks>
    Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken);
}
