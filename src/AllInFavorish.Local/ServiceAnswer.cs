using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace AllInFavorish.Local;

/// <summary>Reads what the shared service answered.</summary>
internal static class ServiceAnswer
{
    /// <summary>Reads a successful answer. Everything else is an <see cref="HttpRequestException"/>.</summary>
    /// <param name="response">The answer.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The content.</returns>
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        response.EnsureSuccessStatusCode();
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken).ConfigureAwait(false)
                ?? throw new HttpRequestException("The service sent an empty answer.");
        }
        catch (JsonException error)
        {
            // For example the sign-in page of a public Wi-Fi network.
            throw new HttpRequestException("The service sent an answer that this app can't read.", error);
        }
    }

    /// <summary>Checks that the service confirmed a change. It does that with an empty answer.</summary>
    /// <remarks>Any other answer may come from something in between, such as the sign-in page of a public Wi-Fi network.</remarks>
    /// <param name="response">The answer.</param>
    public static void RequireDone(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            throw new HttpRequestException($"The service didn't confirm the change ({(int)response.StatusCode}).");
        }
    }
}
