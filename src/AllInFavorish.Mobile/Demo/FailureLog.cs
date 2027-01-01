using System.Diagnostics;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Writes why a request to the local server failed to the device's log. The screens only say that it did.</summary>
/// <param name="inner">Sends the requests.</param>
internal sealed class FailureLog(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Console.WriteLine(
                $"LOCAL SERVER: {request.Method} {request.RequestUri?.AbsolutePath} failed after {watch.ElapsedMilliseconds} ms, " +
                $"canceled: {cancellationToken.IsCancellationRequested}. {error}");
            throw;
        }
    }
}
