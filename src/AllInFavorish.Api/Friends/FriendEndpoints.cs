using System.Security.Claims;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Friends;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Friends;

/// <summary>The routes for friends, their lists, blocks and the opt-out.</summary>
/// <remarks>There is no route that makes a friend. Only an accepted app invitation does that.</remarks>
internal static class FriendEndpoints
{
    /// <summary>Adds the routes. Each one needs a signed-in person.</summary>
    /// <param name="routes">Where to add them.</param>
    public static void MapFriends(this IEndpointRouteBuilder routes)
    {
        var all = routes.MapGroup("/v1").WithTags("Friends").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        all.MapGet("/friends", ListAsync).WithName("ListFriends");
        all.MapGet("/friends/{friendshipId:guid}", FindAsync).WithName("GetFriend").ProducesProblem(StatusCodes.Status404NotFound);
        all.MapDelete("/friends/{friendshipId:guid}", RemoveAsync).WithName("RemoveFriend");
        all.MapGet("/friends/{friendshipId:guid}/friends", BrowseAsync).WithName("ListFriendsOfFriend")
            .ProducesProblem(StatusCodes.Status404NotFound);
        all.MapGet("/friends/{friendshipId:guid}/friends/{personId:guid}", SelectAsync).WithName("GetFriendOfFriend")
            .ProducesProblem(StatusCodes.Status404NotFound);
        all.MapGet("/blocks", ListBlocksAsync).WithName("ListBlocks");
        all.MapPut("/blocks/{personId:guid}", BlockAsync).WithName("BlockPerson").ProducesProblem(StatusCodes.Status404NotFound);
        all.MapDelete("/blocks/{personId:guid}", UnblockAsync).WithName("UnblockPerson");
        all.MapGet("/settings/friends", ReadSettingsAsync).WithName("GetFriendSettings");
        all.MapPut("/settings/friends", SaveSettingsAsync).WithName("SaveFriendSettings");
    }

    /// <summary>Lists the signed-in person's friends.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the friendships.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The friends by name.</returns>
    public static async Task<Ok<FriendList>> ListAsync(ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(new FriendList(await store.ListAsync(Caller.From(user), cancellationToken)));

    /// <summary>Shows a friend and the groups that both people belong to.</summary>
    /// <remarks>Only the signed-in person's own groups are looked at, so a group of only the friend's stays unknown.</remarks>
    /// <param name="friendshipId">The friendship.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="friends">Keeps the friendships.</param>
    /// <param name="groups">Keeps the groups.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The friend.</returns>
    public static async Task<Results<Ok<FriendProfile>, ProblemHttpResult>> FindAsync(
        Guid friendshipId, ClaimsPrincipal user, FriendStore friends, GroupStore groups, CancellationToken cancellationToken)
    {
        var caller = Caller.From(user);
        return await friends.FindAsync(caller, friendshipId, cancellationToken) is { } found
            ? TypedResults.Ok(new FriendProfile(
                found.Friend, await groups.ListSharedAsync(caller, found.AccountId, cancellationToken), found.FriendCount))
            : NotFound();
    }

    /// <summary>Ends a friendship for both people.</summary>
    /// <remarks>Shared groups stay as they are. The answer is the same when the friendship had already ended.</remarks>
    /// <param name="friendshipId">The friendship.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the friendships.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<NoContent> RemoveAsync(
        Guid friendshipId, ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken)
    {
        await store.RemoveAsync(Caller.From(user), friendshipId, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Lists or searches the friends of a direct friend.</summary>
    /// <remarks>
    /// The signed-in person, people who opted out and people with a block in either direction are left out before the
    /// search, and nothing in the answer tells that somebody was. When the friend keeps the list private, it is empty and
    /// says so.
    /// </remarks>
    /// <param name="friendshipId">The friendship with the direct friend.</param>
    /// <param name="search">A part of a display name. Case, accents and punctuation don't matter. Empty for everybody.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the friendships.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The people by name.</returns>
    public static async Task<Results<Ok<FriendsOfFriend>, ValidationProblem, ProblemHttpResult>> BrowseAsync(
        Guid friendshipId, string? search, ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken)
    {
        if (search?.Length > FriendsOfFriend.MaxSearchLength)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["search"] = [$"Use at most {FriendsOfFriend.MaxSearchLength} characters."] });
        }

        return await store.BrowseAsync(Caller.From(user), friendshipId, search ?? string.Empty, cancellationToken) is { } found
            ? TypedResults.Ok(found)
            : NotFound();
    }

    /// <summary>Checks that a person from a friend's list can still be chosen.</summary>
    /// <remarks>The answer is 404 for everybody whom the list would leave out now, without a reason.</remarks>
    /// <param name="friendshipId">The friendship with the direct friend.</param>
    /// <param name="personId">The person in that friend's list.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the friendships.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The person.</returns>
    public static async Task<Results<Ok<ListedPerson>, ProblemHttpResult>> SelectAsync(
        Guid friendshipId, Guid personId, ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken) =>
        await store.SelectAsync(Caller.From(user), friendshipId, personId, cancellationToken) is { } person
            ? TypedResults.Ok(person)
            : NotFound();

    /// <summary>Lists whom the signed-in person blocked.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the blocks.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The people by name.</returns>
    public static async Task<Ok<BlockList>> ListBlocksAsync(ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(new BlockList(await store.ListBlocksAsync(Caller.From(user), cancellationToken)));

    /// <summary>Blocks a friend, or somebody in a friend's list.</summary>
    /// <remarks>
    /// A friendship between the two ends, and neither finds the other in a friend's list any more. The other person isn't
    /// told. Shared groups stay as they are. Sending the request again changes nothing.
    /// </remarks>
    /// <param name="personId">The friendshipId of a friend, or the personId from a friend's list.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the blocks.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="request">Where the person was found.</param>
    /// <returns>Nothing.</returns>
    public static async Task<Results<NoContent, ProblemHttpResult>> BlockAsync(
        Guid personId, BlockRequest request, ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken) =>
        await store.BlockAsync(Caller.From(user), personId, request.ThroughFriendshipId, cancellationToken)
            ? TypedResults.NoContent()
            : NotFound();

    /// <summary>Lifts a block.</summary>
    /// <remarks>An earlier friendship doesn't come back. The answer is the same when there was no block.</remarks>
    /// <param name="personId">The identifier from the list of blocks.</param>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the blocks.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>Nothing.</returns>
    public static async Task<NoContent> UnblockAsync(
        Guid personId, ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken)
    {
        await store.UnblockAsync(Caller.From(user), personId, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Shows who can see the signed-in person and their friends list.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choice.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The choices. Both are on until the person turns them off.</returns>
    public static async Task<Ok<FriendSettings>> ReadSettingsAsync(
        ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(await store.ReadSettingsAsync(Caller.From(user), cancellationToken));

    /// <summary>Saves who can see the signed-in person and their friends list.</summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="store">Keeps the choice.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="settings">Both choices.</param>
    /// <returns>Nothing. Every later list and search follows the choices.</returns>
    public static async Task<NoContent> SaveSettingsAsync(
        FriendSettings settings, ClaimsPrincipal user, FriendStore store, CancellationToken cancellationToken)
    {
        await store.SaveSettingsAsync(Caller.From(user), settings, cancellationToken);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "You can't see this person, or no longer.", statusCode: StatusCodes.Status404NotFound);
}
