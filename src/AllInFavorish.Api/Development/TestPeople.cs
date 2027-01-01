using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AllInFavorish.Api.Identity;

namespace AllInFavorish.Api.Development;

/// <summary>A group that the local database starts with.</summary>
internal sealed record TestGroup(Guid GroupId, string Name, string OwnerId, IReadOnlyList<string> MemberIds);

/// <summary>The invented people who can use the local server. They are the 12 demo friends, and the owner of the dinner.</summary>
/// <param name="People">Each person by account identifier.</param>
/// <param name="Groups">The demo friends' groups.</param>
internal sealed record TestPeople(IReadOnlyDictionary<string, Caller> People, IReadOnlyList<TestGroup> Groups)
{
    private const string Resource = "synthetic-ci.json";

    /// <summary>Reads the demo file that the app uses too.</summary>
    /// <returns>The people and their groups.</returns>
    public static TestPeople Read()
    {
        using var stream = typeof(TestPeople).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException("The demo file is missing from this build.");
        using var file = JsonDocument.Parse(stream);
        var people = file.RootElement.GetProperty("users").EnumerateArray()
            .Select(user => new Caller(Text(user, "id"), Text(user, "displayName")))
            .Append(new Caller("dinner", "Jordan Example"))
            .ToDictionary(person => person.AccountId, StringComparer.Ordinal);
        var groups = file.RootElement.GetProperty("simulatedState").GetProperty("groups").EnumerateArray()
            .Select(group => new TestGroup(
                StableId(Text(group, "id")),
                Text(group, "name"),
                Text(group, "ownerId"),
                [.. group.GetProperty("memberIds").EnumerateArray().Select(id => id.GetString()!)]))
            .ToList();
        return new TestPeople(people, groups);
    }

    /// <summary>Gets an identifier that is the same each time for the same text.</summary>
    /// <param name="text">What to identify.</param>
    /// <returns>The identifier.</returns>
    public static Guid StableId(string text) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"synthetic-ci/{text}")).AsSpan(0, 16));

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;
}
