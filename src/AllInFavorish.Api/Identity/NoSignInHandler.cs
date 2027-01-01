using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Identity;

/// <summary>Refuses everybody. It stands in until ID-01 adds the real sign-in, so a deployed server stays closed.</summary>
/// <param name="options">The scheme's options.</param>
/// <param name="logger">Creates the handler's log.</param>
/// <param name="encoder">Encodes addresses.</param>
internal sealed class NoSignInHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>The scheme's name.</summary>
    public const string SchemeName = "NoSignIn";

    /// <inheritdoc/>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
