namespace AllInFavorish.Core.Partners;

/// <summary>Gives the partner screen the service as the account that is signed in on this phone.</summary>
public interface IPartnerSession
{
    /// <summary>Gets the account's partner choices. Later calls return the same object until the account changes.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The service, or null when nobody is signed in.</returns>
    Task<IPartnerService?> OpenPartnersAsync(CancellationToken cancellationToken);
}
