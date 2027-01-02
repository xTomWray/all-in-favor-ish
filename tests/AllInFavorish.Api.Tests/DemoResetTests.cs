using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Local.Invitations;
using AllInFavorish.Local.Partners;

namespace AllInFavorish.Api.Tests;

/// <summary>The larger demo set on the server, and starting it over. No other test class uses its people, because a reset would disturb it.</summary>
public sealed class DemoResetTests(LocalServer server)
{
    private static readonly Uri Reset = new("/development/demo/reset", UriKind.Relative);
    private static readonly Uri Friends = new("/v1/friends", UriKind.Relative);
    private static readonly Uri Blocks = new("/v1/blocks", UriKind.Relative);
    private static readonly Uri Groups = new("/v1/groups", UriKind.Relative);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reset_RestoresFriendsAndGroupsOfThisSetOnly()
    {
        using var alex = server.As("f01");
        using var blair = server.As("f02");
        using var sam = server.As("u01");
        var friends = (await alex.GetFromJsonAsync<FriendList>(Friends, Token))!.Friends;
        var groups = (await alex.GetFromJsonAsync<GroupList>(Groups, Token))!.Groups;
        Assert.Equal(24, friends.Count);
        Assert.Equal(8, groups.Count);

        // Alex's couple comes from the file, like the others in Alex's groups.
        var partners = new PartnerClient(alex);
        var before = await CountCouplesAsync();
        Assert.True(before.Total > 0 && before.HasOwn);
        await partners.EndAsync(Token);
        Assert.False((await CountCouplesAsync()).HasOwn);

        // Alex removes one friend and blocks another. Blair makes a group, and the other demo set makes one too.
        using var removed = await alex.DeleteAsync(new Uri($"/v1/friends/{friends[0].FriendshipId}", UriKind.Relative), Token);
        using var blocked = await alex.PutAsJsonAsync($"/v1/blocks/{friends[1].FriendshipId}", new BlockRequest(null), Token);
        Assert.True(removed.IsSuccessStatusCode && blocked.IsSuccessStatusCode);
        await CreateAsync(blair, "Only until the reset");
        var invitation = await new InvitationClient(blair).CreateAsync(
            Guid.NewGuid(), new CreateInvitationRequest(GroupId: null, "Somebody", FriendshipId: null, PersonId: null), Token);
        Assert.NotNull(await new InvitationClient(sam).OpenAsync(invitation.Code, Token));
        await CreateAsync(sam, "Stays after the reset");
        Assert.Equal(22, (await alex.GetFromJsonAsync<FriendList>(Friends, Token))!.Friends.Count);

        using var answer = await alex.PostAsync(Reset, null, Token);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Equal(friends, (await alex.GetFromJsonAsync<FriendList>(Friends, Token))!.Friends);
        Assert.Equal(groups, (await alex.GetFromJsonAsync<GroupList>(Groups, Token))!.Groups);
        Assert.Equal(before, await CountCouplesAsync());
        Assert.Empty((await alex.GetFromJsonAsync<BlockList>(Blocks, Token))!.Blocked);
        Assert.DoesNotContain((await blair.GetFromJsonAsync<GroupList>(Groups, Token))!.Groups, group => group.Name == "Only until the reset");
        Assert.Null(await new InvitationClient(sam).OpenAsync(invitation.Code, Token));
        Assert.Contains((await sam.GetFromJsonAsync<GroupList>(Groups, Token))!.Groups, group => group.Name == "Stays after the reset");

        async Task<(int Total, bool HasOwn)> CountCouplesAsync()
        {
            var (total, hasOwn) = (0, false);
            foreach (var group in groups)
            {
                var found = (await partners.FindAsync(group.GroupId, Token))!;
                total += found.Members.Count(member => member.PartnerId is not null);
                hasOwn = found.IsConfirmed;
            }

            return (total, hasOwn);
        }
    }

    [Fact]
    public async Task Reset_NeedsAPersonFromADemoFile()
    {
        using var dinner = server.As("dinner");
        using var nobody = server.CreateClient();

        using var notInAFile = await dinner.PostAsync(Reset, null, Token);
        using var refused = await nobody.PostAsync(Reset, null, Token);

        Assert.Equal(HttpStatusCode.NotFound, notInAFile.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    private static async Task CreateAsync(HttpClient client, string name)
    {
        using var answer = await client.PostAsJsonAsync(Groups, new CreateGroupRequest(Guid.NewGuid(), name), Token);
        answer.EnsureSuccessStatusCode();
    }
}
