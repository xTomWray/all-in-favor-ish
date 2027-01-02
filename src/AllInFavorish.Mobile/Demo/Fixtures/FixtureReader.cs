using System.Text.Json;
using AllInFavorish.Core.People;

namespace AllInFavorish.Mobile.Demo.Fixtures;

/// <summary>Reports everything that is wrong with a demo file. Nothing was imported.</summary>
/// <param name="problems">What is wrong, with identifiers but never a person's name.</param>
internal sealed class FixtureRejectedException(IReadOnlyList<string> problems)
    : Exception("The demo file was rejected. " + string.Join(" ", problems))
{
    /// <summary>Gets each problem as a sentence.</summary>
    public IReadOnlyList<string> Problems { get; } = problems;
}

/// <summary>Reads a demo file and checks all of it before anything is imported.</summary>
internal static class FixtureReader
{
    private const string SchemaVersion = "allinfavorish.fixture.v1";
    private const int OptionsPerPoll = 4;

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
        PropertyNameCaseInsensitive = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Reads and checks a file.</summary>
    /// <param name="json">The whole file as UTF-8.</param>
    /// <returns>A demo whose references all resolve.</returns>
    /// <exception cref="FixtureRejectedException">The file breaks at least one rule.</exception>
    public static Fixture Read(ReadOnlySpan<byte> json)
    {
        Fixture fixture;
        try
        {
            fixture = JsonSerializer.Deserialize<Fixture>(json, Strict) ?? throw new JsonException("The file is empty.");
        }
        catch (JsonException error)
        {
            throw new FixtureRejectedException([$"The layout is wrong at {error.Path ?? "the start"}."]);
        }

        var problems = new Checker(fixture).Run();
        return problems.Count == 0 ? fixture : throw new FixtureRejectedException(problems);
    }

    /// <summary>Converts a time in the file to an exact moment.</summary>
    /// <param name="local">A time that was checked.</param>
    /// <param name="timeZone">A time zone that was checked.</param>
    /// <returns>The moment, with the offset that applies then.</returns>
    public static DateTimeOffset ToMoment(DateTime local, string timeZone) =>
        new(local, TimeZoneInfo.FindSystemTimeZoneById(timeZone).GetUtcOffset(local));

    private sealed class Checker(Fixture fixture)
    {
        private readonly List<string> _problems = [];
        private readonly HashSet<string> _known = new(StringComparer.Ordinal);

        public List<string> Run()
        {
            Require(fixture.SchemaVersion == SchemaVersion, $"The schema version must be {SchemaVersion}.");
            Require(
                fixture.Profile.Length > 0 && fixture.Profile.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-'),
                "The profile name may contain only letters, digits and dashes.");
            Require(fixture.Clock.Mode == "fixed-test-clock", "The clock must be fixed.");
            CheckTime(fixture.Clock.ReferenceLocal, fixture.Clock.TimeZone, "The clock");
            Require(
                fixture.Safety is
                {
                    ProductionAllowed: false,
                    LiveNotifications: false,
                    ExternalCalendarWrites: false,
                    LiveGeocoding: false,
                    LiveAccountCreation: false,
                    LiveMessages: false,
                    ResetOnlyThisFixture: true,
                },
                "Every live feature must be off, and a reset must be limited to this file.");

            var areas = Ids(fixture.Areas.Select(area => area.Id), "area");
            var users = Ids(fixture.Users.Select(user => user.Id), "user");
            var groups = Ids(fixture.SimulatedState.Groups.Select(group => group.Id), "group");
            Ids(fixture.SimulatedState.Events.Select(item => item.Id), "event");
            Ids(fixture.SimulatedState.Events.SelectMany(item => item.Options ?? []).Select(option => option.Id), "option");

            foreach (var area in fixture.Areas)
            {
                Require(area.Fictional && area.Precision == "town", $"Area {area.Id} must be a fictional town.");
                RequireText(area.Name, $"Area {area.Id}");
            }

            foreach (var user in fixture.Users)
            {
                RequireText(user.DisplayName, $"User {user.Id}");
                Refer(areas, [user.AreaId], $"User {user.Id}");
                Require(user.Picture is null || PersonPicture.IsName(user.Picture), $"User {user.Id} has a picture with a wrong name.");
            }

            CheckFriendships(users);
            Refer(users, fixture.SimulatedState.PrivateFriendsLists ?? [], "The private friends lists");
            CheckCouples(users);
            CheckShortcutChoices(users);
            Refer(users, fixture.SimulatedState.FriendDiscoveryOptOut, "The opt-out list");
            Require(
                fixture.SimulatedState.DefaultUserSettings.FriendDiscovery == "visible_via_mutual_friend",
                "The default friend discovery setting is unknown.");
            foreach (var group in fixture.SimulatedState.Groups)
            {
                CheckGroup(group, users);
            }

            foreach (var item in fixture.SimulatedState.Events)
            {
                CheckEvent(item, users, groups);
            }

            CheckInstructions(users);
            return _problems;
        }

        private void CheckFriendships(HashSet<string> users)
        {
            var seen = new HashSet<(string, string)>();
            foreach (var pair in fixture.SimulatedState.UndirectedFriendships)
            {
                Refer(users, pair, "A friendship");
                if (pair.Count != 2 || pair[0] == pair[1])
                {
                    _problems.Add("A friendship needs two different people.");
                    continue;
                }

                var ordered = string.CompareOrdinal(pair[0], pair[1]) < 0 ? (pair[0], pair[1]) : (pair[1], pair[0]);
                Require(seen.Add(ordered), $"The friendship of {ordered.Item1} and {ordered.Item2} is listed twice.");
            }
        }

        private void CheckCouples(HashSet<string> users)
        {
            var couples = fixture.SimulatedState.Couples ?? [];
            Require(couples.All(pair => pair.Count == 2), "A couple needs two people.");
            Refer(users, [.. couples.SelectMany(pair => pair)], "The list of couples");
        }

        private void CheckShortcutChoices(HashSet<string> users)
        {
            if (fixture.SimulatedState.ShortcutChoices is { } choices)
            {
                Refer(users, [.. choices.Guys, .. choices.Girls], "The shortcut choices");
            }
        }

        private void CheckGroup(FixtureGroup group, HashSet<string> users)
        {
            var name = $"Group {group.Id}";
            RequireText(group.Name, name);
            Refer(users, group.MemberIds, name);
            Require(group.MemberIds.Contains(group.OwnerId), $"{name} must include its owner {group.OwnerId}.");
            Require(group.AppInvitePolicy is "all_members" or "owner_only", $"{name} has an unknown invitation policy.");
        }

        private void CheckEvent(FixtureEvent item, HashSet<string> users, HashSet<string> groups)
        {
            var name = $"Event {item.Id}";
            RequireText(item.Title, name);
            RequireTextOrNull(item.Venue, $"The venue of {name}");
            RequireTextOrNull(item.Address, $"The address of {name}");
            RequireTextOrNull(item.Notes, $"The note of {name}");
            Require(item.DurationMinutes > 0, $"{name} needs a duration.");
            Refer(users, [item.HostId], name);
            Refer(groups, [item.GroupId], name);

            // The contract shows only empty lists here, so there is no agreed meaning for an entry.
            Require(item.GuestGrants.Count == 0, $"{name} has guest grants, which the contract does not describe.");

            var members = fixture.SimulatedState.Groups.FirstOrDefault(group => group.Id == item.GroupId)?.MemberIds ?? [];
            var audience = item.MemberAudience.MemberIds ?? members;
            Require(
                item.Visibility == (item.MemberAudience.MemberIds is null ? "group" : "selected"),
                $"{name} has a visibility that does not match its audience.");
            Refer(users, audience, name);
            Require(audience.All(members.Contains), $"{name} selects someone outside its group.");
            Require(audience.Contains(item.HostId), $"{name} must include its host {item.HostId}.");

            if (item.Answers is { } answers)
            {
                IReadOnlyList<string> answered = [.. answers.Going, .. answers.Maybe, .. answers.CantGo];
                Refer(users, answered, $"The answers to {name}");
                Require(answered.All(audience.Contains), $"{name} has an answer from someone who can't see it.");
                Require(item.State != "poll_open", $"{name} has answers before its date is known.");
            }

            switch (item.State)
            {
                case "final" or "cancelled" when item is { StartLocal: { } start, ClosesLocal: null, Options: null }:
                    CheckTime(start, item.TimeZone, name);
                    break;
                case "poll_open" when item is { StartLocal: null, ClosesLocal: { } closes, Options: { } options }:
                    CheckPoll(options, closes, item.TimeZone, name);
                    break;
                default:
                    _problems.Add($"{name} must be final or cancelled with a start, or an open poll with a closing time and options.");
                    break;
            }
        }

        private void CheckPoll(IReadOnlyList<FixtureOption> options, DateTime closes, string timeZone, string name)
        {
            CheckTime(closes, timeZone, name);
            foreach (var option in options)
            {
                CheckTime(option.StartLocal, timeZone, $"Option {option.Id}");
                Require(option.StartLocal > closes, $"Option {option.Id} starts before the poll closes.");
            }

            Require(
                options.Count == OptionsPerPoll && options.DistinctBy(option => option.StartLocal).Count() == OptionsPerPoll,
                $"{name} needs four different options.");
        }

        // These sections are instructions for a tester, so only their references matter.
        private void CheckInstructions(HashSet<string> users)
        {
            CheckReferences(fixture.ContextOnly, "contextOnly", isReference: false);
            CheckReferences(fixture.Walkthrough, "walkthrough", isReference: false);
            CheckReferences(fixture.AppInvitationScenarios, "appInvitationScenarios", isReference: false);
            var viewer = fixture.Walkthrough.ValueKind == JsonValueKind.Object
                && fixture.Walkthrough.TryGetProperty("actorId", out var actor)
                && actor.ValueKind == JsonValueKind.String
                    ? actor.GetString()
                    : null;
            Require(viewer is not null && users.Contains(viewer), "The walkthrough needs an actor from the user list.");
        }

        private void CheckReferences(JsonElement element, string path, bool isReference)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        var name = property.Name;
                        CheckReferences(property.Value, $"{path}.{name}", name != "scenarioId" && IsReferenceName(name));
                    }

                    break;
                case JsonValueKind.Array:
                    foreach (var entry in element.EnumerateArray())
                    {
                        CheckReferences(entry, path, isReference);
                    }

                    break;
                case JsonValueKind.String when isReference:
                    Require(_known.Contains(element.GetString()!), $"{path} refers to something that is not in the file.");
                    break;
                default:
                    break;
            }
        }

        private static bool IsReferenceName(string name) =>
            name.EndsWith("Id", StringComparison.Ordinal)
            || name.EndsWith("Ids", StringComparison.Ordinal)
            || name.EndsWith("IdsInOrder", StringComparison.Ordinal)
            || name is "couplePairs" or "openFriendsOf" or "firstNameMatches" or "aliasMatches" or "alreadyInvitedDisabled"
                or "optedOutAbsent" or "hiddenSelf" or "policySetBy" or "attemptAttach";

        private HashSet<string> Ids(IEnumerable<string> ids, string kind)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                RequireText(id, $"An {kind} identifier");
                Require(_known.Add(id), $"The identifier {id} is used twice.");
                found.Add(id);
            }

            return found;
        }

        private void Refer(HashSet<string> known, IReadOnlyList<string> ids, string name)
        {
            foreach (var id in ids.Where(id => !known.Contains(id)))
            {
                _problems.Add($"{name} refers to {id}, which is not in the file.");
            }

            Require(ids.Distinct(StringComparer.Ordinal).Count() == ids.Count, $"{name} lists someone twice.");
        }

        private void CheckTime(DateTime local, string timeZone, string name)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone))
            {
                _problems.Add($"{name} has an unknown time zone.");
                return;
            }

            // A clock change skips or repeats an hour, and a time inside it doesn't name one moment.
            Require(
                local.Kind == DateTimeKind.Unspecified && !zone.IsInvalidTime(local) && !zone.IsAmbiguousTime(local),
                $"{name} has a time that is not one exact local time.");
        }

        private void RequireText(string text, string name) =>
            Require(!string.IsNullOrWhiteSpace(text), $"{name} has no text.");

        private void RequireTextOrNull(string? text, string name) =>
            Require(text is null || !string.IsNullOrWhiteSpace(text), $"{name} has no text.");

        private void Require(bool rule, string problem)
        {
            if (!rule)
            {
                _problems.Add(problem);
            }
        }
    }
}
