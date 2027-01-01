using System.Security.Claims;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Shortcuts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Shortcuts;

/// <summary>The routes for the ready-made shortcuts and a person's own ones.</summary>
internal static class ShortcutEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapShortcuts(this IEndpointRouteBuilder routes)
    {
        var all = routes.MapGroup("/v1").WithTags("Shortcuts").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        all.MapGet("/groups/{groupId:guid}/shortcuts", FindAsync).WithName("GetShortcuts").ProducesProblem(StatusCodes.Status404NotFound);
        all.MapPut("/groups/{groupId:guid}/shortcuts/{shortcutId:guid}", SaveAsync).WithName("SaveShortcut")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        all.MapDelete("/groups/{groupId:guid}/shortcuts/{shortcutId:guid}", DeleteAsync).WithName("DeleteShortcut");
        all.MapGet("/settings/shortcut", ReadChoiceAsync).WithName("GetShortcutSettings");
        all.MapPut("/settings/shortcut", SaveChoiceAsync).WithName("SaveShortcutSettings");
    }

    /// <summary>Shows who chose Guys or Girls in a group, and the signed-in person's own shortcuts there.</summary>
    /// <remarks>
    /// Guys and Girls hold only people who chose that themselves. Everybody else is in neither, and nothing tells whether
    /// they answered. A person who has left the group is in no shortcut.
    /// </remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the shortcuts.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The members and the shortcuts.</returns>
    public static async Task<Results<Ok<GroupShortcuts>, ProblemHttpResult>> FindAsync(
        Guid groupId, ClaimsPrincipal user, ShortcutStore store, CancellationToken cancellationToken) =>
        await store.FindAsync(Caller.From(user), groupId, cancellationToken) is { } shortcuts ? TypedResults.Ok(shortcuts) : NotFound();

    /// <summary>Saves, renames or changes one of the signed-in person's own shortcuts.</summary>
    /// <remarks>
    /// Choose a new shortcutId for a new shortcut. Sending the request again changes nothing. The answer is 409, and nothing
    /// is saved, when somebody in it isn't in the group any more.
    /// </remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The shortcut.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the shortcuts.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">The name and the people.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> SaveAsync(
        Guid groupId,
        Guid shortcutId,
        SaveShortcutRequest request,
        ClaimsPrincipal user,
        ShortcutStore store,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (name.Length is 0 or > SaveShortcutRequest.MaxNameLength || name.Any(char.IsControl))
        {
            errors["name"] = [$"Use 1 to {SaveShortcutRequest.MaxNameLength} characters on one line."];
        }

        if (request.MembershipIds is not { Count: > 0 })
        {
            errors["membershipIds"] = ["Choose at least one person."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        return await store.SaveAsync(
            Caller.From(user), groupId, shortcutId, name, request.MembershipIds!.ToHashSet(), cancellationToken) switch
        {
            SaveShortcutResult.Saved => TypedResults.NoContent(),
            SaveShortcutResult.MembersChanged => TypedResults.Problem(
                "Somebody in this shortcut isn't in the group.", statusCode: StatusCodes.Status409Conflict),
            _ => NotFound(),
        };
    }

    /// <summary>Deletes one of the signed-in person's own shortcuts.</summary>
    /// <remarks>Nobody leaves the group. The answer is the same when there was no such shortcut.</remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The shortcut.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the shortcuts.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<NoContent> DeleteAsync(
        Guid groupId, Guid shortcutId, ClaimsPrincipal user, ShortcutStore store, CancellationToken cancellationToken)
    {
        await store.DeleteAsync(Caller.From(user), groupId, shortcutId, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Shows which ready-made shortcut includes the signed-in person.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choice.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The choice. It is none until the person makes one.</returns>
    public static async Task<Ok<ShortcutSettings>> ReadChoiceAsync(
        ClaimsPrincipal user, ShortcutStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(new ShortcutSettings(await store.ReadChoiceAsync(Caller.From(user), cancellationToken)));

    /// <summary>Saves which ready-made shortcut includes the signed-in person, in all of their groups.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choice.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="settings">The choice. It can be changed or taken back at any time.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ValidationProblem>> SaveChoiceAsync(
        ShortcutSettings settings, ClaimsPrincipal user, ShortcutStore store, CancellationToken cancellationToken)
    {
        // JSON can also hold a number that means nothing.
        if (!Enum.IsDefined(settings.Choice))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["choice"] = ["Use none, guys or girls."] });
        }

        await store.SaveChoiceAsync(Caller.From(user), settings.Choice, cancellationToken);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "You don't have a group with this identifier.", statusCode: StatusCodes.Status404NotFound);
}
