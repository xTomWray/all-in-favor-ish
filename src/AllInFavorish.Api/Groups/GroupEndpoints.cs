using System.Security.Claims;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Groups;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Groups;

/// <summary>The routes for private friend groups.</summary>
internal static class GroupEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapGroups(this IEndpointRouteBuilder routes)
    {
        var groups = routes.MapGroup("/v1/groups").WithTags("Groups").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        groups.MapPost("/", CreateAsync).WithName("CreateGroup").ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status404NotFound);
        groups.MapGet("/", ListAsync).WithName("ListGroups");
        groups.MapGet("/{groupId:guid}", FindAsync).WithName("GetGroup").ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Creates a private group that the signed-in person owns.</summary>
    /// <remarks>
    /// The group and the owner's membership are saved together. Sending the same operationId and name again returns the same
    /// group. The same operationId with another name is refused with 409. When the person has left the group since, the
    /// answer is 404.
    /// </remarks>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the groups.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">The name, for example "Weekend hikers", and an identifier for retries.</param>
    /// <returns>The group with its first member.</returns>
    // OpenAPI describes the request body with the last parameter above that isn't in the address, so that is "request".
    public static async Task<Results<Created<GroupDetails>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateGroupRequest request, ClaimsPrincipal user, GroupStore store, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (name.Length is 0 or > CreateGroupRequest.MaxNameLength || name.Any(char.IsControl))
        {
            errors["name"] = [$"Use 1 to {CreateGroupRequest.MaxNameLength} characters on one line."];
        }

        if (request.OperationId == Guid.Empty)
        {
            errors["operationId"] = ["Choose a new identifier for each group."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        return await store.CreateAsync(Caller.From(user), request.OperationId, name, cancellationToken) switch
        {
            CreateGroupResult.Created created => TypedResults.Created($"/v1/groups/{created.Group.GroupId}", created.Group),
            CreateGroupResult.OperationReused => TypedResults.Problem(
                "This operationId already created a group with another name.", statusCode: StatusCodes.Status409Conflict),
            _ => NotFound(),
        };
    }

    /// <summary>Lists the groups that the signed-in person belongs to now.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the groups.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The groups by name, each with the person's own role.</returns>
    public static async Task<Ok<GroupList>> ListAsync(ClaimsPrincipal user, GroupStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(new GroupList(await store.ListAsync(Caller.From(user), cancellationToken)));

    /// <summary>Shows one group and its current members.</summary>
    /// <remarks>The answer is 404 both for a group that doesn't exist and for one that the person doesn't belong to.</remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the groups.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The group and its members by name.</returns>
    public static async Task<Results<Ok<GroupDetails>, ProblemHttpResult>> FindAsync(
        Guid groupId, ClaimsPrincipal user, GroupStore store, CancellationToken cancellationToken) =>
        await store.FindAsync(Caller.From(user), groupId, cancellationToken) is { } group ? TypedResults.Ok(group) : NotFound();

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "You don't have a group with this identifier.", statusCode: StatusCodes.Status404NotFound);
}
