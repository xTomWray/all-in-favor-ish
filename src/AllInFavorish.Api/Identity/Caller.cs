using System.Security.Claims;

namespace AllInFavorish.Api.Identity;

/// <summary>The person who sent a request, as the sign-in proved it. Nothing in the request itself can change it.</summary>
/// <param name="AccountId">The stable account identifier.</param>
/// <param name="DisplayName">The name that other members see.</param>
internal sealed record Caller(string AccountId, string DisplayName)
{
    /// <summary>The claim that holds the account identifier.</summary>
    public const string AccountClaim = "sub";

    /// <summary>The claim that holds the display name.</summary>
    public const string NameClaim = "name";

    /// <summary>Reads the caller from a verified sign-in.</summary>
    /// <param name="user">The request's user. The route must require a signed-in one.</param>
    /// <returns>The caller.</returns>
    public static Caller From(ClaimsPrincipal user) => new(
        user.FindFirstValue(AccountClaim) ?? throw new InvalidOperationException("The sign-in has no account."),
        user.FindFirstValue(NameClaim) ?? throw new InvalidOperationException("The sign-in has no display name."));
}
