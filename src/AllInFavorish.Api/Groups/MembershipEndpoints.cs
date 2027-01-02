using System.Security.Claims;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Groups;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Groups;

/// <summary>The routes that end a membership or hand a group over.</summary>
internal static class MembershipEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapMemberships(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/v1/groups/{groupId:guid}").WithTags("Groups").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapDelete("/members/{membershipId:guid}", EndAsync).WithName("EndMembership");
        group.MapPut("/owner", TransferAsync).WithName("TransferGroup");
    }

    /// <summary>Leaves a group, or removes somebody from it.</summary>
    /// <remarks>
    /// Everybody can end their own membership, and the owner can end every other one. An owner has to hand the group over
    /// before leaving, and otherwise gets 409. An owner who is the last member closes the group. The answer is 403 when a
    /// member tries to remove somebody else.
    /// </remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The member, as the group lists them.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the memberships.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing. The answer is the same when that membership ended before.</returns>
    public static async Task<Results<NoContent, ProblemHttpResult>> EndAsync(
        Guid groupId, Guid membershipId, ClaimsPrincipal user, MembershipStore store, CancellationToken cancellationToken) =>
        Answer(await store.EndAsync(Caller.From(user), groupId, membershipId, cancellationToken));

    /// <summary>Makes another member the group's owner.</summary>
    /// <remarks>
    /// The former owner stays as a member. From now on the new owner decides who may offer the group with an invitation. The
    /// answer is 403 when the signed-in person isn't the owner, and 409 when the chosen person isn't a member any more.
    /// </remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the memberships.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">The next owner.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ProblemHttpResult>> TransferAsync(
        Guid groupId, TransferGroupRequest request, ClaimsPrincipal user, MembershipStore store, CancellationToken cancellationToken) =>
        Answer(await store.TransferAsync(Caller.From(user), groupId, request.MembershipId, cancellationToken));

    private static Results<NoContent, ProblemHttpResult> Answer(MembershipChange change) => change switch
    {
        MembershipChange.Done => TypedResults.NoContent(),
        MembershipChange.NotAMember => TypedResults.Problem(
            "You don't have a group with this identifier.", statusCode: StatusCodes.Status404NotFound),
        MembershipChange.NotTheOwner => TypedResults.Problem(
            "Only the group's owner can do this.", statusCode: StatusCodes.Status403Forbidden),
        MembershipChange.OwnerMustTransfer => TypedResults.Problem(
            "Make somebody else the owner before you leave.", statusCode: StatusCodes.Status409Conflict),
        _ => TypedResults.Problem("This person isn't in the group any more.", statusCode: StatusCodes.Status409Conflict),
    };
}
