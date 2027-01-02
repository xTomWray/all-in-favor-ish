using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Shortcuts;

namespace AllInFavorish.Api.Development;

/// <summary>A group that the local database starts with.</summary>
internal sealed record TestGroup(Guid GroupId, string Name, string OwnerId, IReadOnlyList<string> MemberIds, AppInvitePolicy AppInvites);

/// <summary>The invented people of one demo file, and how they know each other at first.</summary>
/// <param name="Profile">The file's profile name.</param>
/// <param name="People">Everybody in the file. Nobody is in two files.</param>
/// <param name="Pictures">The names of their pictures, by account identifier. Some people have none.</param>
/// <param name="Groups">Their groups.</param>
/// <param name="Friendships">Who is friends with whom. This doesn't follow from the groups.</param>
/// <param name="OptedOut">Who doesn't want to be seen in friends' lists.</param>
/// <param name="PrivateLists">Who doesn't let friends see their own friends list.</param>
/// <param name="Couples">Who is a couple. A person has at most one partner.</param>
/// <param name="ShortcutChoices">Who chose to be in Guys or Girls. Everybody else chose neither.</param>
internal sealed record TestSet(
    string Profile,
    IReadOnlyList<Caller> People,
    IReadOnlyDictionary<string, string> Pictures,
    IReadOnlyList<TestGroup> Groups,
    IReadOnlyList<(string First, string Second)> Friendships,
    IReadOnlyList<string> OptedOut,
    IReadOnlyList<string> PrivateLists,
    IReadOnlyList<(string First, string Second)> Couples,
    IReadOnlyDictionary<string, ShortcutChoice> ShortcutChoices);

/// <summary>The invented people who can use the local server. They come from the demo files, and one owns the dinner.</summary>
/// <param name="People">Each person by account identifier.</param>
/// <param name="Sets">What each demo file starts with.</param>
internal sealed record TestPeople(IReadOnlyDictionary<string, Caller> People, IReadOnlyList<TestSet> Sets)
{
    // The app uses the same files.
    private static readonly string[] Resources = ["synthetic-ci.json", "synthetic-large.json"];

    /// <summary>Reads the demo files that the app uses too.</summary>
    /// <returns>The people, their groups and their friendships.</returns>
    public static TestPeople Read()
    {
        var sets = Resources.Select(ReadSet).ToList();
        return new TestPeople(
            sets.SelectMany(set => set.People)
                .Append(new Caller("dinner", "Jordan Example"))
                .ToDictionary(person => person.AccountId, StringComparer.Ordinal),
            sets);
    }

    /// <summary>Gets an identifier that is the same each time for the same text. The app's FixtureLoader.EventId makes the same ones.</summary>
    /// <param name="profile">The demo file's profile name.</param>
    /// <param name="text">What to identify in that file.</param>
    /// <returns>The identifier.</returns>
    public static Guid StableId(string profile, string text) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{profile}/{text}")).AsSpan(0, 16));

    private static TestSet ReadSet(string resource)
    {
        using var stream = typeof(TestPeople).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The demo file {resource} is missing from this build.");
        using var file = JsonDocument.Parse(stream);
        var state = file.RootElement.GetProperty("simulatedState");
        var choices = new Dictionary<string, ShortcutChoice>(StringComparer.Ordinal);
        if (state.TryGetProperty("shortcutChoices", out var chosen))
        {
            foreach (var person in Texts(chosen.GetProperty("guys")))
            {
                choices.Add(person, ShortcutChoice.Guys);
            }

            foreach (var person in Texts(chosen.GetProperty("girls")))
            {
                choices.Add(person, ShortcutChoice.Girls);
            }
        }

        var profile = Text(file.RootElement, "profile");
        return new TestSet(
            profile,
            [.. file.RootElement.GetProperty("users").EnumerateArray().Select(user => new Caller(Text(user, "id"), Text(user, "displayName")))],
            file.RootElement.GetProperty("users").EnumerateArray().Where(user => user.TryGetProperty("picture", out _))
                .ToDictionary(user => Text(user, "id"), user => Text(user, "picture"), StringComparer.Ordinal),
            [.. state.GetProperty("groups").EnumerateArray().Select(group => new TestGroup(
                StableId(profile, Text(group, "id")),
                Text(group, "name"),
                Text(group, "ownerId"),
                Texts(group.GetProperty("memberIds")),
                Text(group, "appInvitePolicy") == "all_members" ? AppInvitePolicy.AllMembers : AppInvitePolicy.OwnerOnly))],
            Pairs(state.GetProperty("undirectedFriendships")),
            Texts(state.GetProperty("friendDiscoveryOptOut")),
            state.TryGetProperty("privateFriendsLists", out var lists) ? Texts(lists) : [],
            state.TryGetProperty("couples", out var couples) ? Pairs(couples) : [],
            choices);
    }

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;

    private static List<string> Texts(JsonElement list) => [.. list.EnumerateArray().Select(text => text.GetString()!)];

    private static List<(string First, string Second)> Pairs(JsonElement list) =>
        [.. list.EnumerateArray().Select(pair => (pair[0].GetString()!, pair[1].GetString()!))];
}
