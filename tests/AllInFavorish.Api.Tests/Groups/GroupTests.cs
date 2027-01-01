using System.Net;
using System.Net.Http.Json;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using Amazon.DynamoDBv2.Model;
using Microsoft.AspNetCore.Hosting;

namespace AllInFavorish.Api.Tests.Groups;

/// <summary>Friend groups through real HTTP requests and a real DynamoDB Local.</summary>
public sealed class GroupTests(LocalServer server)
{
    private static readonly Uri Groups = new("/v1/groups", UriKind.Relative);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NewGroup_HasItsCreatorAsOwnerAndOnlyMember()
    {
        using var sid = server.As("u08");

        using var response = await CreateAsync(sid, Guid.NewGuid(), "  Book club ");
        var created = await ReadAsync<GroupDetails>(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/v1/groups/{created.GroupId}", response.Headers.Location?.ToString());
        Assert.Equal("Book club", created.Name);
        Assert.Equal(GroupRole.Owner, created.Role);
        var member = Assert.Single(created.Members);
        Assert.Equal(("Sid Vale", GroupRole.Owner, true), (member.DisplayName, member.Role, member.IsYou));
        Assert.Contains(await ListAsync(sid), group => group == new GroupSummary(created.GroupId, "Book club", GroupRole.Owner));
        Assert.Equivalent(created, await FindAsync(sid, created.GroupId), strict: true);
    }

    [Fact]
    public async Task Member_SeesTheirOwnRoleAndEveryCurrentMember()
    {
        using var taylor = server.As("u07");
        using var sam = server.As("u01");

        Assert.Contains(await ListAsync(taylor), group => group == new GroupSummary(LocalServer.WeekendCrew, "Weekend Crew", GroupRole.Member));
        var seen = await FindAsync(taylor, LocalServer.WeekendCrew);

        Assert.Equal(10, seen!.Members.Count);
        Assert.Equal("Taylor North", Assert.Single(seen.Members, member => member.IsYou).DisplayName);
        Assert.Equal("Sam Pike", Assert.Single(seen.Members, member => member.Role == GroupRole.Owner).DisplayName);
        Assert.Equal(GroupRole.Owner, (await FindAsync(sam, LocalServer.WeekendCrew))!.Role);
    }

    [Fact]
    public async Task GuessedGroup_LooksExactlyLikeOneThatDoesNotExist()
    {
        using var robin = server.As("u10");

        using var guessed = await robin.GetAsync(Address(LocalServer.WeekendCrew), Token);
        using var missing = await robin.GetAsync(Address(Guid.NewGuid()), Token);

        Assert.Equal(HttpStatusCode.NotFound, guessed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(await WithoutTraceAsync(missing), await WithoutTraceAsync(guessed));
        Assert.DoesNotContain(await ListAsync(robin), group => group.GroupId == LocalServer.WeekendCrew);
    }

    [Fact]
    public async Task Retry_ReturnsTheSameGroup()
    {
        using var ari = server.As("u09");
        var operation = Guid.NewGuid();

        using var first = await CreateAsync(ari, operation, "Hikers");
        using var second = await CreateAsync(ari, operation, "Hikers");

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equivalent(await ReadAsync<GroupDetails>(first), await ReadAsync<GroupDetails>(second), strict: true);
        Assert.Single(await ListAsync(ari), group => group.Name == "Hikers");
    }

    [Fact]
    public async Task SimultaneousRetries_CreateOneGroup()
    {
        using var ari = server.As("u09");
        var operation = Guid.NewGuid();

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => CreateAsync(ari, operation, "Early birds")));

        var groups = await Task.WhenAll(responses.Select(ReadAsync<GroupDetails>));
        Assert.Single(groups.Select(group => group.GroupId).Distinct());
        Assert.Single(await ListAsync(ari), group => group.Name == "Early birds");

        // Nothing is left over from the attempts that lost.
        var saved = await server.Database.ScanAsync(
            new ScanRequest
            {
                TableName = server.Table,
                FilterExpression = "#name = :name",
                ExpressionAttributeNames = new() { ["#name"] = "name" },
                ExpressionAttributeValues = new() { [":name"] = new("Early birds") },
            },
            Token);
        Assert.Equal(["META", $"OPERATION#{operation:N}"], saved.Items.Select(item => item[TableKeys.Sort].S).Order());
    }

    [Fact]
    public async Task SameOperationWithAnotherName_IsRefused()
    {
        using var ari = server.As("u09");
        var operation = Guid.NewGuid();
        using var first = await CreateAsync(ari, operation, "Chess");

        using var second = await CreateAsync(ari, operation, "Checkers");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.DoesNotContain(await ListAsync(ari), group => group.Name == "Checkers");
    }

    [Fact]
    public async Task SameOperationFromTwoPeople_CreatesTwoGroups()
    {
        using var ari = server.As("u09");
        using var robin = server.As("u10");
        var operation = Guid.NewGuid();

        using var first = await CreateAsync(ari, operation, "Runners");
        using var second = await CreateAsync(robin, operation, "Runners");

        Assert.NotEqual((await ReadAsync<GroupDetails>(first)).GroupId, (await ReadAsync<GroupDetails>(second)).GroupId);
    }

    [Fact]
    public async Task FormerMember_LosesAccessAndLeavesTheList()
    {
        using var ari = server.As("u09");
        using var blake = server.As("u06");
        var operation = Guid.NewGuid();
        using var response = await CreateAsync(ari, operation, "Former members");
        var groupId = (await ReadAsync<GroupDetails>(response)).GroupId;
        await AddMemberAsync(groupId, "u06", "Blake Elm", "active");
        Assert.Equal(2, (await FindAsync(blake, groupId))!.Members.Count);

        await AddMemberAsync(groupId, "u06", "Blake Elm", "removed");

        // The item that lists the group under Blake is still there, and must not be enough.
        Assert.Null(await FindAsync(blake, groupId));
        Assert.DoesNotContain(await ListAsync(blake), group => group.GroupId == groupId);
        Assert.Single((await FindAsync(ari, groupId))!.Members);

        // A retry checks the membership as it is now, too.
        await AddMemberAsync(groupId, "u09", "Ari Finch", "removed");
        using var retry = await CreateAsync(ari, operation, "Former members");
        Assert.Equal(HttpStatusCode.NotFound, retry.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    [InlineData("123456789012345678901234567890123456789012345678901")]
    public async Task UnusableName_IsRefused(string name)
    {
        using var ari = server.As("u09");

        using var response = await CreateAsync(ari, Guid.NewGuid(), name);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"name\"", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":"No identifier"}""")]
    [InlineData("""{"operationId":"5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d02"}""")]
    public async Task IncompleteRequest_IsRefused(string body)
    {
        using var ari = server.As("u09");
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await ari.PostAsync(Groups, content, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Groups_AreKeptWhenTheServerRestarts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
        try
        {
            GroupDetails created;
            await using (var before = new KeepingServer(folder))
            {
                using var ari = before.As("u09");
                using var response = await CreateAsync(ari, Guid.NewGuid(), "Lasting");
                created = await ReadAsync<GroupDetails>(response);
            }

            await using var after = new KeepingServer(folder);
            using var again = after.As("u09");
            Assert.Equivalent(created, await FindAsync(again, created.GroupId), strict: true);
            Assert.Equal(["Lasting", "Weekend Crew"], (await ListAsync(again)).Select(group => group.Name));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static Uri Address(Guid groupId) => new($"/v1/groups/{groupId}", UriKind.Relative);

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, Guid operation, string name) =>
        client.PostAsJsonAsync(Groups, new CreateGroupRequest(operation, name), Token);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<T>(Token))!;
    }

    private static async Task<IReadOnlyList<GroupSummary>> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<GroupList>(Groups, Token))!.Groups;

    private static async Task<GroupDetails?> FindAsync(HttpClient client, Guid groupId)
    {
        using var response = await client.GetAsync(Address(groupId), Token);
        return response.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync<GroupDetails>(response);
    }

    // Each answer names its own request, which says nothing about the group.
    private static async Task<string> WithoutTraceAsync(HttpResponseMessage response)
    {
        var problem = (await response.Content.ReadFromJsonAsync<Dictionary<string, object>>(Token))!;
        Assert.True(problem.Remove("traceId"));
        return System.Text.Json.JsonSerializer.Serialize(problem);
    }

    // Invitations and removals don't exist yet, so this writes what they will write.
    private async Task AddMemberAsync(Guid groupId, string accountId, string name, string status)
    {
        var member = TableKeys.Member(groupId, accountId);
        member["accountId"] = new(accountId);
        member["membershipId"] = new(Guid.NewGuid().ToString());
        member["displayName"] = new(name);
        member["role"] = new(nameof(GroupRole.Member));
        member["status"] = new(status);
        await server.Database.PutItemAsync(server.Table, member, Token);
        var pointer = TableKeys.AccountGroup(accountId, groupId);
        pointer["groupId"] = new(groupId.ToString());
        await server.Database.PutItemAsync(server.Table, pointer, Token);
    }

    private sealed class KeepingServer(string folder) : LocalServer
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("LocalDatabase:DataFolder", folder);
        }
    }
}
