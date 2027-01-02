using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Partners;
using AllInFavorish.Core.Partners;

namespace AllInFavorish.Local.Partners;

/// <summary>Calls the shared service's partner routes, which docs/openapi.v1.json describes.</summary>
/// <param name="http">Has the service's address and signs in each request. The caller owns it.</param>
public sealed class PartnerClient(HttpClient http) : IPartnerService
{
    /// <inheritdoc/>
    public async Task<GroupPartner?> FindAsync(Guid groupId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address(groupId), cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<GroupPartner>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> AskAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
    {
        using var response = await http
            .PutAsJsonAsync(Address(groupId), new AskPartnerRequest(membershipId), cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            return false;
        }

        ServiceAnswer.RequireDone(response);
        return true;
    }

    /// <inheritdoc/>
    public Task DeclineAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken) =>
        DeleteAsync(new Uri($"v1/groups/{groupId}/partner/asks/{membershipId}", UriKind.Relative), cancellationToken);

    /// <inheritdoc/>
    public Task EndAsync(CancellationToken cancellationToken) => DeleteAsync(new Uri("v1/partner", UriKind.Relative), cancellationToken);

    private static Uri Address(Guid groupId) => new($"v1/groups/{groupId}/partner", UriKind.Relative);

    private async Task DeleteAsync(Uri address, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(address, cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }
}
