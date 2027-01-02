using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Core.Friends;

namespace AllInFavorish.Local.Friends;

/// <summary>Calls the shared service's friend routes, which docs/openapi.v1.json describes.</summary>
/// <param name="http">Has the service's address and signs in each request. The caller owns it.</param>
public sealed class FriendClient(HttpClient http) : IFriendService
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<FriendSummary>> ListAsync(CancellationToken cancellationToken) =>
        (await GetAsync<FriendList>("friends", cancellationToken).ConfigureAwait(false)).Friends;

    /// <inheritdoc/>
    public async Task<FriendProfile?> FindAsync(Guid friendshipId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address($"friends/{friendshipId}"), cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<FriendProfile>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<FriendsOfFriend?> BrowseAsync(Guid friendshipId, string search, CancellationToken cancellationToken)
    {
        var address = Address($"friends/{friendshipId}/friends?search={Uri.EscapeDataString(search)}");
        using var response = await http.GetAsync(address, cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<FriendsOfFriend>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(Guid friendshipId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(Address($"friends/{friendshipId}"), cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BlockedPerson>> ListBlocksAsync(CancellationToken cancellationToken) =>
        (await GetAsync<BlockList>("blocks", cancellationToken).ConfigureAwait(false)).Blocked;

    /// <inheritdoc/>
    public async Task<bool> BlockAsync(Guid personId, Guid? throughFriendshipId, CancellationToken cancellationToken)
    {
        using var response = await http
            .PutAsJsonAsync(Address($"blocks/{personId}"), new BlockRequest(throughFriendshipId), cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        ServiceAnswer.RequireDone(response);
        return true;
    }

    /// <inheritdoc/>
    public async Task UnblockAsync(Guid personId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(Address($"blocks/{personId}"), cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }

    /// <inheritdoc/>
    public Task<FriendSettings> ReadSettingsAsync(CancellationToken cancellationToken) =>
        GetAsync<FriendSettings>("settings/friends", cancellationToken);

    /// <inheritdoc/>
    public async Task SaveSettingsAsync(FriendSettings settings, CancellationToken cancellationToken)
    {
        using var response = await http.PutAsJsonAsync(Address("settings/friends"), settings, cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }

    private static Uri Address(string route) => new($"v1/{route}", UriKind.Relative);

    private async Task<T> GetAsync<T>(string route, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address(route), cancellationToken).ConfigureAwait(false);
        return await ServiceAnswer.ReadAsync<T>(response, cancellationToken).ConfigureAwait(false);
    }
}
