using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Local.Invitations;

/// <summary>Calls the shared service's invitation routes, which docs/openapi.v1.json describes.</summary>
/// <param name="http">Has the service's address and signs in each request. The caller owns it.</param>
public sealed class InvitationClient(HttpClient http) : IInvitationService
{
    /// <inheritdoc/>
    public async Task<InvitationList> ListAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address("invitations"), cancellationToken).ConfigureAwait(false);
        return await ServiceAnswer.ReadAsync<InvitationList>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<GroupSummary>> ListGroupsAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address("invitations/groups"), cancellationToken).ConfigureAwait(false);
        return (await ServiceAnswer.ReadAsync<GroupList>(response, cancellationToken).ConfigureAwait(false)).Groups;
    }

    /// <inheritdoc/>
    public async Task<SentInvitation> CreateAsync(Guid invitationId, CreateInvitationRequest request, CancellationToken cancellationToken)
    {
        using var response = await http
            .PutAsJsonAsync(Address($"invitations/{invitationId}"), request, cancellationToken).ConfigureAwait(false);
        ThrowIfRefused(response, InvitationRefusal.AlreadyInvited);
        return await ServiceAnswer.ReadAsync<SentInvitation>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task WithdrawAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(Address($"invitations/{invitationId}"), cancellationToken).ConfigureAwait(false);
        ServiceAnswer.RequireDone(response);
    }

    /// <inheritdoc/>
    public async Task ConfirmAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        using var response = await http
            .PostAsync(Address($"invitations/{invitationId}/confirm"), content: null, cancellationToken).ConfigureAwait(false);
        ThrowIfRefused(response, InvitationRefusal.GroupUnavailable);
        ServiceAnswer.RequireDone(response);
    }

    /// <inheritdoc/>
    public async Task<ReceivedInvitation?> OpenAsync(string code, CancellationToken cancellationToken)
    {
        using var response = await http
            .PostAsJsonAsync(Address("invitations/open"), new OpenInvitationRequest(code), cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<ReceivedInvitation>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ReceivedInvitation> AcceptAsync(Guid invitationId, string? code, bool joinGroup, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(
            Address($"invitations/{invitationId}/accept"), new AcceptInvitationRequest(code, joinGroup), cancellationToken).ConfigureAwait(false);
        ThrowIfRefused(response, InvitationRefusal.GroupUnavailable);
        return await ServiceAnswer.ReadAsync<ReceivedInvitation>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<GroupSettings?> ReadSettingsAsync(Guid groupId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address($"groups/{groupId}/settings"), cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await ServiceAnswer.ReadAsync<GroupSettings>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> SaveSettingsAsync(Guid groupId, GroupSettings settings, CancellationToken cancellationToken)
    {
        using var response = await http.PutAsJsonAsync(Address($"groups/{groupId}/settings"), settings, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            return false;
        }

        ServiceAnswer.RequireDone(response);
        return true;
    }

    private static Uri Address(string route) => new($"v1/{route}", UriKind.Relative);

    // Only these answers are final. Every other failure, such as an expired sign-in, can pass.
    private static void ThrowIfRefused(HttpResponseMessage response, InvitationRefusal conflict)
    {
        InvitationRefusal? reason = response.StatusCode switch
        {
            HttpStatusCode.Forbidden => InvitationRefusal.GroupUnavailable,
            HttpStatusCode.BadRequest or HttpStatusCode.NotFound => InvitationRefusal.Unusable,
            HttpStatusCode.Conflict => conflict,
            _ => null,
        };
        if (reason is { } known)
        {
            throw new InvitationRefusedException(known);
        }
    }
}
