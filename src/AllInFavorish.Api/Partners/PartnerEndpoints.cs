using System.Security.Claims;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Partners;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Partners;

/// <summary>The routes with which two people agree to be shown as partners.</summary>
internal static class PartnerEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapPartners(this IEndpointRouteBuilder routes)
    {
        var all = routes.MapGroup("/v1").WithTags("Partners").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        all.MapGet("/groups/{groupId:guid}/partner", FindAsync).WithName("GetPartner").ProducesProblem(StatusCodes.Status404NotFound);
        all.MapPut("/groups/{groupId:guid}/partner", AskAsync).WithName("AskPartner")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        all.MapDelete("/groups/{groupId:guid}/partner/asks/{membershipId:guid}", DeclineAsync).WithName("DeclinePartner");
        all.MapDelete("/partner", EndAsync).WithName("EndPartner");
    }

    /// <summary>Shows whom the signed-in person chose as their partner, and the members of a group.</summary>
    /// <remarks>A person has at most one choice, for all of their groups.</remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choices.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The choice and the members.</returns>
    public static async Task<Results<Ok<GroupPartner>, ProblemHttpResult>> FindAsync(
        Guid groupId, ClaimsPrincipal user, PartnerStore store, CancellationToken cancellationToken) =>
        await store.FindAsync(Caller.From(user), groupId, cancellationToken) is { } partner ? TypedResults.Ok(partner) : NotFound();

    /// <summary>Asks another member to be shown as partners, or accepts when that member asked first.</summary>
    /// <remarks>
    /// Nobody is shown as a couple before both have sent this. Sending it again changes nothing. The answer is 409, and nothing
    /// is saved, when the signed-in person already chose somebody else or the member can't be chosen.
    /// </remarks>
    /// <param name="groupId">A group that both are in.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choices.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">The other member.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ProblemHttpResult>> AskAsync(
        Guid groupId, AskPartnerRequest request, ClaimsPrincipal user, PartnerStore store, CancellationToken cancellationToken) =>
        await store.AskAsync(Caller.From(user), groupId, request.MembershipId, cancellationToken) switch
        {
            AskPartnerResult.Saved => TypedResults.NoContent(),
            AskPartnerResult.AlreadyChosen => TypedResults.Problem(
                "You already chose somebody else.", statusCode: StatusCodes.Status409Conflict),
            AskPartnerResult.NotPossible => TypedResults.Problem(
                "You can only choose another member of this group.", statusCode: StatusCodes.Status409Conflict),
            _ => NotFound(),
        };

    /// <summary>Refuses a member who asked to be shown as the signed-in person's partner.</summary>
    /// <remarks>The answer is the same when that member didn't ask.</remarks>
    /// <param name="groupId">A group that both are in.</param>
    /// <param name="membershipId">The member who asked.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choices.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<NoContent> DeclineAsync(
        Guid groupId, Guid membershipId, ClaimsPrincipal user, PartnerStore store, CancellationToken cancellationToken)
    {
        await store.DeclineAsync(Caller.From(user), groupId, membershipId, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Takes back the signed-in person's choice. Partners are then no longer shown together anywhere.</summary>
    /// <remarks>The answer is the same when there was no choice.</remarks>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choices.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<NoContent> EndAsync(ClaimsPrincipal user, PartnerStore store, CancellationToken cancellationToken)
    {
        await store.EndAsync(Caller.From(user), cancellationToken);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "You don't have a group with this identifier.", statusCode: StatusCodes.Status404NotFound);
}
