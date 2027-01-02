using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AllInFavorish.Api.Identity;

namespace AllInFavorish.Api.Development;

/// <summary>A group that the local database starts with.</summary>
internal sealed record TestGroup(Guid GroupId, string Name, string OwnerId, IReadOnlyList<string> MemberIds);

/// <summary>The invented people who can use the local server. They are the 12 demo friends, and the owner of the dinner.</summary>
/// <param name="People">Each person by account identifier.</param>
/// <param name="Pictures">The names of their pictures, by account identifier. Some people have none.</param>
/// <param name="Groups">The demo friends' groups.</param>
/// <param name="Friendships">Who is friends with whom. This doesn't follow from the groups.</param>
/// <param name="OptedOut">Who doesn't want to be seen in friends' lists.</param>
/// <param name="PrivateLists">Who doesn't let friends see their own friends list.</param>
internal sealed record TestPeople(
    IReadOnlyDictionary<string, Caller> People,
    IReadOnlyDictionary<string, string> Pictures,
    IReadOnlyList<TestGroup> Groups,
    IReadOnlyList<(string First, string Second)> Friendships,
    IReadOnlyList<string> OptedOut,
    IReadOnlyList<string> PrivateLists)
{
    private const string Resource = "synthetic-ci.json";

    /// <summary>Reads the demo file that the app uses too.</summary>
    /// <returns>The people, their groups and their friendships.</returns>
    public static TestPeople Read()
    {
        using var stream = typeof(TestPeople).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException("The demo file is missing from this build.");
        using var file = JsonDocument.Parse(stream);
        var people = file.RootElement.GetProperty("users").EnumerateArray()
            .Select(user => new Caller(Text(user, "id"), Text(user, "displayName")))
            .Append(new Caller("dinner", "Jordan Example"))
            .ToDictionary(person => person.AccountId, StringComparer.Ordinal);
        var pictures = file.RootElement.GetProperty("users").EnumerateArray()
            .Where(user => user.TryGetProperty("picture", out _))
            .ToDictionary(user => Text(user, "id"), user => Text(user, "picture"), StringComparer.Ordinal);
        var state = file.RootElement.GetProperty("simulatedState");
        var groups = state.GetProperty("groups").EnumerateArray()
            .Select(group => new TestGroup(
                StableId(Text(group, "id")),
                Text(group, "name"),
                Text(group, "ownerId"),
                [.. group.GetProperty("memberIds").EnumerateArray().Select(id => id.GetString()!)]))
            .ToList();
        return new TestPeople(
            people,
            pictures,
            groups,
            [.. state.GetProperty("undirectedFriendships").EnumerateArray().Select(pair => (pair[0].GetString()!, pair[1].GetString()!))],
            [.. state.GetProperty("friendDiscoveryOptOut").EnumerateArray().Select(id => id.GetString()!)],
            state.TryGetProperty("privateFriendsLists", out var hidden) ? [.. hidden.EnumerateArray().Select(id => id.GetString()!)] : []);
    }

    /// <summary>Gets an identifier that is the same each time for the same text.</summary>
    /// <param name="text">What to identify.</param>
    /// <returns>The identifier.</returns>
    public static Guid StableId(string text) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"synthetic-ci/{text}")).AsSpan(0, 16));

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;
}
