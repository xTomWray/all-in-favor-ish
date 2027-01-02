using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;

namespace AllInFavorish.Local.Groups;

/// <summary>Calls the shared service's group routes, which docs/openapi.v1.json describes.</summary>
/// <param name="http">Has the service's address and signs in each request. The caller owns it.</param>
public sealed class GroupClient(HttpClient http) : IGroupService
{
    private static readonly Uri Groups = new("v1/groups", UriKind.Relative);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<GroupSummary>> ListAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Groups, cancellationToken).ConfigureAwait(false);
        return (await ServiceAnswer.ReadAsync<GroupList>(response, cancellationToken).ConfigureAwait(false)).Groups;
    }

    /// <inheritdoc/>
    public async Task<GroupDetails?> FindAsync(Guid groupId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(new Uri($"v1/groups/{groupId}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<GroupDetails>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<GroupDetails> CreateAsync(CreateGroupRequest request, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(Groups, request, cancellationToken).ConfigureAwait(false);

        // Only these answers are final. Every other failure, such as an expired sign-in, can pass.
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            throw new GroupRefusedException($"The service refused to create the group ({(int)response.StatusCode}).");
        }

        return await ServiceAnswer.ReadAsync<GroupDetails>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task EndMembershipAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
    {
        using var response = await http
            .DeleteAsync(new Uri($"v1/groups/{groupId}/members/{membershipId}", UriKind.Relative), cancellationToken).ConfigureAwait(false);

        // Not found means that the person isn't in the group, so their own membership is over, too.
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            RequireChanged(response);
        }
    }

    /// <inheritdoc/>
    public async Task TransferAsync(Guid groupId, Guid membershipId, CancellationToken cancellationToken)
    {
        using var response = await http.PutAsJsonAsync(
            new Uri($"v1/groups/{groupId}/owner", UriKind.Relative), new TransferGroupRequest(membershipId), cancellationToken).ConfigureAwait(false);
        RequireChanged(response);
    }

    private static void RequireChanged(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            throw new GroupRefusedException($"The service refused to change the group ({(int)response.StatusCode}).");
        }

        ServiceAnswer.RequireDone(response);
    }
}
