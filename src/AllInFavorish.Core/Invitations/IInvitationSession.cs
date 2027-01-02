namespace AllInFavorish.Core.Invitations;

/// <summary>Gives the invitation screens the service as the account that is signed in on this phone.</summary>
public interface IInvitationSession
{
    /// <summary>Gets the account's invitations. Later calls return the same object until the account changes.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The service, or null when nobody is signed in.</returns>
    Task<IInvitationService?> OpenInvitationsAsync(CancellationToken cancellationToken);
}
