using System.Security.Claims;
using System.Text.Encodings.Web;
using AllInFavorish.Api.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Development;

/// <summary>Signs in an invented person who is named in the request, such as <c>Authorization: Bearer test-u07</c>.</summary>
/// <remarks>There is no secret, so this must never run where real people's data is. Release builds don't contain it.</remarks>
/// <param name="people">Everyone who can sign in.</param>
/// <param name="options">The scheme's options.</param>
/// <param name="logger">Creates the handler's log.</param>
/// <param name="encoder">Encodes addresses.</param>
internal sealed class TestSignInHandler(
    TestPeople people, IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>The scheme's name.</summary>
    public const string SchemeName = "TestSignIn";

    private const string Prefix = "Bearer test-";

    /// <inheritdoc/>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (header.Length == 0)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!header.StartsWith(Prefix, StringComparison.Ordinal) || !people.People.TryGetValue(header[Prefix.Length..], out var person))
        {
            return Task.FromResult(AuthenticateResult.Fail("Nobody has this test identity."));
        }

        var identity = new ClaimsIdentity(
            [new Claim(Caller.AccountClaim, person.AccountId), new Claim(Caller.NameClaim, person.DisplayName)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
