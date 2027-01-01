using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Shortcuts;
using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Local.Shortcuts;

/// <summary>Calls the shared service's shortcut routes, which docs/openapi.v1.json describes.</summary>
/// <param name="http">Has the service's address and signs in each request. The caller owns it.</param>
public sealed class ShortcutClient(HttpClient http) : IShortcutService
{
    private static readonly Uri Settings = new("v1/settings/shortcut", UriKind.Relative);

    /// <inheritdoc/>
    public async Task<GroupShortcuts?> FindAsync(Guid groupId, CancellationToken cancellationToken)
    {
        using var response = await http
            .GetAsync(new Uri($"v1/groups/{groupId}/shortcuts", UriKind.Relative), cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<GroupShortcuts>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> SaveAsync(Guid groupId, Guid shortcutId, SaveShortcutRequest request, CancellationToken cancellationToken)
    {
        using var response = await http.PutAsJsonAsync(Address(groupId, shortcutId), request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            return false;
        }

        ServiceAnswer.RequireDone(response);
        return true;
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(Guid groupId, Guid shortcutId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(Address(groupId, shortcutId), cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }

    /// <inheritdoc/>
    public async Task<ShortcutChoice> ReadChoiceAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Settings, cancellationToken).ConfigureAwait(false);
        return (await ServiceAnswer.ReadAsync<ShortcutSettings>(response, cancellationToken).ConfigureAwait(false)).Choice;
    }

    /// <inheritdoc/>
    public async Task SaveChoiceAsync(ShortcutChoice choice, CancellationToken cancellationToken)
    {
        using var response = await http
            .PutAsJsonAsync(Settings, new ShortcutSettings(choice), cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }

    private static Uri Address(Guid groupId, Guid shortcutId) => new($"v1/groups/{groupId}/shortcuts/{shortcutId}", UriKind.Relative);
}
