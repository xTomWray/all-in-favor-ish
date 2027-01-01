using System.Text;
using System.Text.Json.Nodes;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Mobile.Demo.Fixtures;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Local.Tests.Demo;

/// <summary>H14, on real encrypted files. The app compiles the same sources, but only into Debug builds.</summary>
public sealed class FixtureTests : IDisposable
{
    private const string Profile = "synthetic-ci";
    private static readonly byte[] File12 = ReadFixture();
    private static readonly Guid Concert = FixtureLoader.EventId(Profile, "e03");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
    private readonly AccountDatabaseFactory _databases;
    private readonly FixtureLoader _loader;

    public FixtureTests()
    {
        _databases = new AccountDatabaseFactory(_directory, new FakeKeyStore());
        _loader = new FixtureLoader(_databases);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_ImportsTwelvePeopleSevenAreasTenMembersAndThreePlans()
    {
        using var store = (await _loader.LoadAsync(File12, Token)).Store;

        Assert.Equal(new FixtureCounts(12, 7, 10, 3), await CountAsync());
        Assert.Equal(["2", "2", "2", "2", "2", "1", "1"], await RowsAsync(
            "SELECT count(*) FROM fixture_person GROUP BY area_id ORDER BY count(*) DESC;"));
        Assert.Equal(["e01|6", "e02|3", "e03|10"], await RowsAsync(
            "SELECT plan_id || '|' || count(*) FROM fixture_audience GROUP BY plan_id ORDER BY plan_id;"));
        Assert.Equal(
            [
                "2027-01-09T00:00:00.0000000+00:00", "2027-01-09T02:30:00.0000000+00:00",
                "2027-01-10T00:00:00.0000000+00:00", "2027-01-10T02:30:00.0000000+00:00",
            ],
            (await RowsAsync("SELECT starts_at FROM fixture_option ORDER BY id;"))
                .Select(value => DateTimeOffset.Parse(value, null).ToUniversalTime().ToString("O")));
    }

    [Fact]
    public async Task Load_KeepsTheTwoMorgansApartAndSharesNothing()
    {
        using var store = (await _loader.LoadAsync(File12, Token)).Store;

        Assert.Equal(["u04|a02|1", "u12|a07|0"], await RowsAsync(
            """
            SELECT id || '|' || area_id || '|' || (SELECT count(*) FROM fixture_alias WHERE person_id = id)
            FROM fixture_person WHERE display_name LIKE 'Morgan%' ORDER BY id;
            """));
        Assert.Equal(["0"], await RowsAsync(
            "SELECT count(*) FROM fixture_person WHERE shares_location OR shares_free_busy OR syncs_calendar;"));
        Assert.Equal(["u10"], await RowsAsync("SELECT id FROM fixture_person WHERE NOT is_discoverable;"));
    }

    [Fact]
    public async Task Load_ImportsNoOutcomeOfTheWalkthroughs()
    {
        using var store = (await _loader.LoadAsync(File12, Token)).Store;

        // u12 is the person that H03 and H15 invite. Neither result may exist yet.
        Assert.Equal(["0"], await RowsAsync(
            """
            SELECT (SELECT count(*) FROM fixture_membership WHERE person_id = 'u12')
                 + (SELECT count(*) FROM fixture_audience WHERE person_id = 'u12')
                 + (SELECT count(*) FROM fixture_friendship WHERE 'u12' IN (person_id, friend_id) AND 'u07' IN (person_id, friend_id));
            """));
    }

    [Fact]
    public async Task Agenda_ShowsOnlyDatedPlansThatTheViewerMaySee()
    {
        using var store = (await _loader.LoadAsync(File12, Token)).Store;

        // e01 is an open poll without a date, and e02 is a dinner that Taylor was not selected for.
        var shown = Assert.Single(store.List());
        Assert.Equal((Concert, "Open concert", "Sam Pike"), (shown.Event.EventId, shown.Event.Title, shown.Event.HostName));
        Assert.Equal(new DateTimeOffset(2027, 1, 23, 20, 0, 0, TimeSpan.FromHours(-5)), shown.Event.StartsAt);
        Assert.Null(shown.Event.ConfirmedAnswer);
    }

    [Fact]
    public async Task LoadingTwice_ChangesNothingAndKeepsAnAnswer()
    {
        LocalRsvp chosen;
        using (var first = (await _loader.LoadAsync(File12, Token)).Store)
        {
            chosen = first.Choose(Concert, RsvpAnswer.Going);
        }

        var before = await PeopleAndPlansAsync();
        using var second = (await _loader.LoadAsync(File12, Token)).Store;

        Assert.Equal(new FixtureCounts(12, 7, 10, 3), await CountAsync());
        Assert.Equal(before, await PeopleAndPlansAsync());
        Assert.Equal(chosen, Assert.Single(second.List()));
    }

    [Fact]
    public async Task Reset_RestoresOnlyThisProfile()
    {
        var other = Edit(json => json["profile"] = "another-profile");
        using (var otherStore = (await _loader.LoadAsync(other, Token)).Store)
        {
            otherStore.Choose(FixtureLoader.EventId("another-profile", "e03"), RsvpAnswer.Maybe);
        }

        using (var account = await _databases.OpenAsync("someone-else", Token))
        {
            Execute(account, "CREATE TABLE kept(id INTEGER); INSERT INTO kept VALUES(1);");
        }

        using (var store = (await _loader.LoadAsync(File12, Token)).Store)
        {
            store.Choose(Concert, RsvpAnswer.Going);
        }

        var before = await PeopleAndPlansAsync();
        using (var account = await _databases.OpenAsync("synthetic-fixture-" + Profile, Token))
        {
            Execute(account, "UPDATE fixture_person SET display_name = 'Changed';");
        }

        for (var round = 0; round < 2; round++)
        {
            using var store = (await _loader.ResetAsync(File12, Token)).Store;
            Assert.Equal(RsvpSyncState.Confirmed, Assert.Single(store.List()).State);
            Assert.Equal(new FixtureCounts(12, 7, 10, 3), await CountAsync());
            Assert.Equal(before, await PeopleAndPlansAsync());
        }

        using var untouched = (await _loader.LoadAsync(other, Token)).Store;
        Assert.Equal(RsvpAnswer.Maybe, Assert.Single(untouched.List()).LocalAnswer);
        using var alsoUntouched = await _databases.OpenAsync("someone-else", Token);
        Assert.Equal(["1"], Rows(alsoUntouched, "SELECT count(*) FROM kept;"));
    }

    [Fact]
    public async Task InterruptedImport_IsRepeatedInFull()
    {
        (await _loader.LoadAsync(File12, Token)).Store.Dispose();
        using (var account = await _databases.OpenAsync("synthetic-fixture-" + Profile, Token))
        {
            Execute(account, "DELETE FROM fixture_source; DELETE FROM fixture_option;");
        }

        using var store = (await _loader.LoadAsync(File12, Token)).Store;

        Assert.Equal(["4"], await RowsAsync("SELECT count(*) FROM fixture_option;"));
    }

    [Theory]
    [MemberData(nameof(BrokenFiles))]
    public async Task BrokenFile_IsRejectedBeforeAnythingChanges(string problem, string from, string to)
    {
        var text = Encoding.UTF8.GetString(File12);
        var at = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(at >= 0, "The edit does not match the file.");
        var broken = Encoding.UTF8.GetBytes(string.Concat(text.AsSpan(0, at), to, text.AsSpan(at + from.Length)));

        var error = await Assert.ThrowsAsync<FixtureRejectedException>(() => _loader.LoadAsync(broken, Token));
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_directory));

        // A reset with a broken file must not cost the good one either.
        using (var store = (await _loader.LoadAsync(File12, Token)).Store)
        {
            store.Choose(Concert, RsvpAnswer.Going);
        }

        await Assert.ThrowsAsync<FixtureRejectedException>(() => _loader.ResetAsync(broken, Token));
        using var kept = (await _loader.LoadAsync(File12, Token)).Store;
        Assert.Equal(RsvpAnswer.Going, Assert.Single(kept.List()).LocalAnswer);
    }

    public static TheoryData<string, string, string> BrokenFiles => new()
    {
        { "u01 is used twice", "\"id\": \"u02\"", "\"id\": \"u01\"" },
        { "e01 is used twice", "\"id\": \"e02\"", "\"id\": \"e01\"" },
        { "o01 is used twice", "\"id\": \"o02\"", "\"id\": \"o01\"" },
        { "User u12 refers to a99", "\"displayName\": \"Morgan Reed\",\n      \"aliases\": [],\n      \"areaId\": \"a07\"", "\"displayName\": \"Morgan Reed\",\n      \"aliases\": [],\n      \"areaId\": \"a99\"" },
        { "Group g01 refers to u99", "\"u08\",\n          \"u09\",\n          \"u11\"", "\"u08\",\n          \"u09\",\n          \"u99\"" },
        { "must include its owner u12", "\"ownerId\": \"u01\"", "\"ownerId\": \"u12\"" },
        { "Event e01 refers to g02", "\"groupId\": \"g01\"", "\"groupId\": \"g02\"" },
        { "selects someone outside its group", "\"u04\",\n          \"u07\",\n          \"u11\"", "\"u04\",\n          \"u07\",\n          \"u12\"" },
        { "must include its host u08", "\"hostId\": \"u01\"", "\"hostId\": \"u08\"" },
        { "four different options", "\"startLocal\": \"2027-01-08T21:30:00\"", "\"startLocal\": \"2027-01-08T19:00:00\"" },
        { "starts before the poll closes", "\"startLocal\": \"2027-01-08T21:30:00\"", "\"startLocal\": \"2027-01-05T11:00:00\"" },
        { "not one exact local time", "\"startLocal\": \"2027-01-23T20:00:00\"", "\"startLocal\": \"2027-03-14T02:30:00\"" },
        { "unknown time zone", "\"timeZone\": \"America/New_York\"", "\"timeZone\": \"America/Nowhere\"" },
        { "Every live feature must be off", "\"liveMessages\": false", "\"liveMessages\": true" },
        { "a reset must be limited", "\"resetOnlyThisFixture\": true", "\"resetOnlyThisFixture\": false" },
        { "must be a fictional town", "\"fictional\": true", "\"fictional\": false" },
        { "guest grants", "\"guestGrants\": []", "\"guestGrants\": [\"u12\"]" },
        { "walkthrough.targetId refers", "\"targetId\": \"u12\"", "\"targetId\": \"u99\"" },
        { "walkthrough.expected.hiddenSelf refers", "\"hiddenSelf\": [\n        \"u07\"", "\"hiddenSelf\": [\n        \"u77\"" },
        { "appInvitationScenarios.recipientId refers", "\"recipientId\": \"u12\"", "\"recipientId\": \"u99\"" },
        { "schema version", "allinfavorish.fixture.v1", "allinfavorish.fixture.v2" },
        { "layout is wrong at $.profile", "\"profile\": \"synthetic-ci\"", "\"profile\": null" },
        { "layout is wrong", "\"handling\":", "\"profile\": \"twice\", \"handling\":" },
        { "layout is wrong", "\"handling\":", "\"phone\": \"none\", \"handling\":" },
    };

    [Fact]
    public async Task TruncatedFile_IsRejected()
    {
        await Assert.ThrowsAsync<FixtureRejectedException>(() => _loader.LoadAsync(File12.AsMemory(0, File12.Length / 2), Token));
        await Assert.ThrowsAsync<FixtureRejectedException>(() => _loader.LoadAsync(ReadOnlyMemory<byte>.Empty, Token));
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void Clock_StandsStillInTheFilesTimeZoneUntilItRunsAgain()
    {
        var clock = new DemoClock();
        clock.Stop(FixtureReader.Read(File12).Clock);

        var noon = new DateTimeOffset(2027, 1, 4, 12, 0, 0, TimeSpan.FromHours(-5));
        Assert.Equal(noon, clock.GetLocalNow());
        Assert.Equal(noon.Offset, clock.GetLocalNow().Offset);

        clock.Run();
        Assert.Equal(TimeZoneInfo.Local, clock.LocalTimeZone);
        Assert.InRange(clock.GetUtcNow(), DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    // Git may check the file out with other line endings, and the edits above span lines.
    private static byte[] ReadFixture()
    {
        using var stream = typeof(FixtureTests).Assembly.GetManifestResourceStream("synthetic-ci.json")!;
        using var reader = new StreamReader(stream);
        return Encoding.UTF8.GetBytes(reader.ReadToEnd().ReplaceLineEndings("\n"));
    }

    private static byte[] Edit(Action<JsonObject> change)
    {
        var json = JsonNode.Parse(File12)!.AsObject();
        change(json);
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every caller passes a constant.
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    private static List<string> Rows(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every caller passes a constant.
        command.CommandText = sql;
#pragma warning restore CA2100
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add(reader.GetValue(0).ToString()!);
        }

        return rows;
    }

    private async Task<List<string>> RowsAsync(string sql)
    {
        using var connection = await _databases.OpenAsync("synthetic-fixture-" + Profile, Token);
        return Rows(connection, sql);
    }

    private async Task<FixtureCounts> CountAsync()
    {
        var counts = await RowsAsync(
            """
            SELECT count(*) FROM fixture_person UNION ALL SELECT count(*) FROM fixture_area
            UNION ALL SELECT count(*) FROM fixture_membership UNION ALL SELECT count(*) FROM fixture_plan;
            """);
        var numbers = counts.Select(int.Parse).ToArray();
        return new FixtureCounts(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    private Task<List<string>> PeopleAndPlansAsync() => RowsAsync(
        "SELECT id || display_name || area_id FROM fixture_person UNION SELECT id || title FROM fixture_plan;");
}
