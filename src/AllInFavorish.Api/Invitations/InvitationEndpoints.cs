using System.Security.Claims;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Invitations;

/// <summary>The routes for invitations to the app, each with at most one group.</summary>
/// <remarks>No GET request changes anything, so a link preview can't use up an invitation.</remarks>
internal static class InvitationEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapInvitations(this IEndpointRouteBuilder routes)
    {
        var all = routes.MapGroup("/v1/invitations").WithTags("Invitations").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        all.MapGet("/", ListAsync).WithName("ListInvitations");
        all.MapGet("/groups", ListGroupsAsync).WithName("ListInvitationGroups");
        all.MapPut("/{invitationId:guid}", CreateAsync).WithName("CreateInvitation").ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        all.MapDelete("/{invitationId:guid}", WithdrawAsync).WithName("WithdrawInvitation");
        all.MapPost("/open", OpenAsync).WithName("OpenInvitation").ProducesProblem(StatusCodes.Status404NotFound);
        all.MapPost("/{invitationId:guid}/accept", AcceptAsync).WithName("AcceptInvitation")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        all.MapPost("/{invitationId:guid}/confirm", ConfirmAsync).WithName("ConfirmInvitation")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Lists the signed-in person's unfinished invitations.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the invitations.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>What they sent and what is for them.</returns>
    public static async Task<Ok<InvitationList>> ListAsync(ClaimsPrincipal user, InvitationStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(await store.ListAsync(Caller.From(user), cancellationToken));

    /// <summary>Lists the groups that the signed-in person may offer with an invitation.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="rules">Says who may offer a group.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The groups that they own, and those whose owner lets every member do it.</returns>
    public static async Task<Ok<GroupList>> ListGroupsAsync(ClaimsPrincipal user, GroupInviteRules rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(new GroupList(await rules.ListAsync(Caller.From(user), cancellationToken)));

    /// <summary>Invites one person, with at most one group.</summary>
    /// <remarks>
    /// Choose a new invitationId for a new invitation. Sending the same request again returns the same invitation. It works
    /// for seven days and for one person. The answer is 403 when the signed-in person may not offer the group, 404 when they
    /// can't see the invited person, and 409 when an unfinished invitation for the same person and group exists or the
    /// identifier was used for another one.
    /// </remarks>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the invitations.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">Whom to invite, and the group to offer.</param>
    /// <returns>The invitation with the code for its link.</returns>
    public static async Task<Results<Ok<SentInvitation>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        Guid invitationId, CreateInvitationRequest request, ClaimsPrincipal user, InvitationStore store, CancellationToken cancellationToken)
    {
        var name = request.NewPersonName?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (request.FriendshipId is null == string.IsNullOrEmpty(name) || (request.PersonId is not null && request.FriendshipId is null))
        {
            errors["newPersonName"] = ["Name somebody new, or choose a friend or somebody in a friend's list."];
        }
        else if (name?.Length > CreateInvitationRequest.MaxNameLength || name?.Any(char.IsControl) == true)
        {
            errors["newPersonName"] = [$"Use 1 to {CreateInvitationRequest.MaxNameLength} characters on one line."];
        }

        if (request is { FriendshipId: not null, PersonId: null, GroupId: null })
        {
            errors["groupId"] = ["You are friends already, so choose a group."];
        }

        if (invitationId == Guid.Empty)
        {
            errors["invitationId"] = ["Choose a new identifier for each invitation."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        // An empty name next to a friendship means the same as none.
        var clean = request with { NewPersonName = request.FriendshipId is null ? name : null };
        return await store.CreateAsync(Caller.From(user), invitationId, clean, cancellationToken) switch
        {
            CreateInvitationResult.Created created => TypedResults.Ok(created.Invitation),
            CreateInvitationResult.GroupNotAllowed => TypedResults.Problem(
                "You can't offer this group.", statusCode: StatusCodes.Status403Forbidden),
            CreateInvitationResult.PersonNotFound => TypedResults.Problem(
                "You can't see this person, or no longer.", statusCode: StatusCodes.Status404NotFound),
            CreateInvitationResult.AlreadyInvited => TypedResults.Problem(
                "This person already has the same invitation from you.", statusCode: StatusCodes.Status409Conflict),
            _ => TypedResults.Problem("This identifier belongs to another invitation.", statusCode: StatusCodes.Status409Conflict),
        };
    }

    /// <summary>Withdraws an invitation that the signed-in person sent, or refuses whoever accepted it.</summary>
    /// <remarks>Nothing happens when it was finished already. The answer is the same when there is no such invitation.</remarks>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the invitations.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<NoContent> WithdrawAsync(
        Guid invitationId, ClaimsPrincipal user, InvitationStore store, CancellationToken cancellationToken)
    {
        await store.WithdrawAsync(Caller.From(user), invitationId, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Shows the invitation behind a link. This changes nothing.</summary>
    /// <remarks>
    /// The answer is 404, without a reason, when it is unknown, expired, withdrawn, used by somebody else, sent by the
    /// signed-in person, or for another account.
    /// </remarks>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the invitations.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">The code from the link.</param>
    /// <returns>Who sent it and which group it offers.</returns>
    public static async Task<Results<Ok<ReceivedInvitation>, ProblemHttpResult>> OpenAsync(
        OpenInvitationRequest request, ClaimsPrincipal user, InvitationStore store, CancellationToken cancellationToken) =>
        await store.OpenAsync(Caller.From(user), request.Code, cancellationToken) is { } invitation
            ? TypedResults.Ok(invitation)
            : NotFound();

    /// <summary>Accepts an invitation.</summary>
    /// <remarks>
    /// The two become friends, and the recipient joins exactly the offered group if they want to. Both happen together. When
    /// the invitation was for somebody new, the status is waiting, and nothing else changes until the sender confirms. A
    /// retry returns the first answer, even with another choice. The answer is 409, and nothing changes, when joinGroup is
    /// true and the group can't be joined. The recipient can then accept again without it.
    /// </remarks>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the invitations.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">The code and the recipient's choice.</param>
    /// <returns>The invitation with the recorded choice.</returns>
    public static async Task<Results<Ok<ReceivedInvitation>, ProblemHttpResult>> AcceptAsync(
        Guid invitationId, AcceptInvitationRequest request, ClaimsPrincipal user, InvitationStore store, CancellationToken cancellationToken) =>
        Answer(await store.AcceptAsync(Caller.From(user), invitationId, request.Code, request.JoinGroup, cancellationToken));

    /// <summary>Confirms that the right person accepted an invitation for somebody new.</summary>
    /// <remarks>
    /// Only the sender can do this. It makes the two friends, and lets the person join the group if they wanted to. The answer
    /// is 409 when that group can't be joined any more. The person then decides whether to be friends without it.
    /// </remarks>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the invitations.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ProblemHttpResult>> ConfirmAsync(
        Guid invitationId, ClaimsPrincipal user, InvitationStore store, CancellationToken cancellationToken) =>
        await store.ConfirmAsync(Caller.From(user), invitationId, cancellationToken) switch
        {
            AcceptInvitationResult.Done => TypedResults.NoContent(),
            AcceptInvitationResult.GroupUnavailable => GroupUnavailable(),
            _ => NotFound(),
        };

    private static Results<Ok<ReceivedInvitation>, ProblemHttpResult> Answer(AcceptInvitationResult result) => result switch
    {
        AcceptInvitationResult.Done done => TypedResults.Ok(done.Invitation),
        AcceptInvitationResult.GroupUnavailable => GroupUnavailable(),
        _ => NotFound(),
    };

    private static ProblemHttpResult GroupUnavailable() => TypedResults.Problem(
        "The group can't be joined with this invitation any more.", statusCode: StatusCodes.Status409Conflict);

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "This invitation can't be used.", statusCode: StatusCodes.Status404NotFound);
}
