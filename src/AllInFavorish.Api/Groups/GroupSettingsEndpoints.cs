using System.Security.Claims;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Groups;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Groups;

/// <summary>The routes for what a group's owner decides.</summary>
internal static class GroupSettingsEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapGroupSettings(this IEndpointRouteBuilder routes)
    {
        var settings = routes.MapGroup("/v1/groups/{groupId:guid}/settings").WithTags("Groups").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status404NotFound);
        settings.MapGet("/", ReadAsync).WithName("GetGroupSettings");
        settings.MapPut("/", SaveAsync).WithName("SaveGroupSettings").ProducesProblem(StatusCodes.Status403Forbidden);
    }

    /// <summary>Shows who may offer a group with an invitation to the app.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="rules">Keeps the settings.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The settings. Every member can see them.</returns>
    public static async Task<Results<Ok<GroupSettings>, ProblemHttpResult>> ReadAsync(
        Guid groupId, ClaimsPrincipal user, GroupInviteRules rules, CancellationToken cancellationToken) =>
        await rules.ReadAsync(Caller.From(user), groupId, cancellationToken) is { } settings ? TypedResults.Ok(settings) : NotFound();

    /// <summary>Saves who may offer a group with an invitation to the app.</summary>
    /// <remarks>
    /// Only the owner can do this. The choice also counts for invitations that were sent before and not accepted yet.
    /// Invitations to single events don't follow it.
    /// </remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="rules">Keeps the settings.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="settings">The choice.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> SaveAsync(
        Guid groupId, GroupSettings settings, ClaimsPrincipal user, GroupInviteRules rules, CancellationToken cancellationToken)
    {
        // JSON can also hold a number that means nothing.
        if (!Enum.IsDefined(settings.AppInvites))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["appInvites"] = ["Use ownerOnly or allMembers."] });
        }

        return await rules.SaveAsync(Caller.From(user), groupId, settings, cancellationToken) switch
        {
            true => TypedResults.NoContent(),
            false => TypedResults.Problem("Only the group's owner can change this.", statusCode: StatusCodes.Status403Forbidden),
            null => NotFound(),
        };
    }

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "You don't have a group with this identifier.", statusCode: StatusCodes.Status404NotFound);
}
