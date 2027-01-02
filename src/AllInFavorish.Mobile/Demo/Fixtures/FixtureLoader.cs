using System.Security.Cryptography;
using System.Text;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Local;
using AllInFavorish.Local.Rsvps;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Mobile.Demo.Fixtures;

/// <summary>What a demo store holds, counted in the store itself.</summary>
internal sealed record FixtureCounts(int People, int Areas, int Memberships, int Plans);

/// <summary>An open demo store.</summary>
/// <param name="Account">The account whose encrypted database holds the store.</param>
/// <param name="Fixture">The file it came from.</param>
/// <param name="Store">The viewer's events and answers. The caller disposes it.</param>
/// <param name="Counts">What the store holds.</param>
internal sealed record LoadedFixture(string Account, Fixture Fixture, RsvpStore Store, FixtureCounts Counts);

/// <summary>Keeps each demo file in an encrypted store of its own.</summary>
/// <param name="databases">Opens encrypted stores.</param>
internal sealed class FixtureLoader(AccountDatabaseFactory databases)
{
    private const string Schema =
        """
        CREATE TABLE fixture_area(id TEXT NOT NULL PRIMARY KEY, name TEXT NOT NULL) STRICT;
        CREATE TABLE fixture_person(
            id TEXT NOT NULL PRIMARY KEY,
            display_name TEXT NOT NULL,
            area_id TEXT NOT NULL REFERENCES fixture_area(id),
            is_discoverable INTEGER NOT NULL,
            shares_free_busy INTEGER NOT NULL,
            shares_location INTEGER NOT NULL,
            syncs_calendar INTEGER NOT NULL) STRICT;
        CREATE TABLE fixture_alias(person_id TEXT NOT NULL REFERENCES fixture_person(id), alias TEXT NOT NULL) STRICT;
        CREATE TABLE fixture_friendship(
            person_id TEXT NOT NULL REFERENCES fixture_person(id),
            friend_id TEXT NOT NULL REFERENCES fixture_person(id)) STRICT;
        CREATE TABLE fixture_group(
            id TEXT NOT NULL PRIMARY KEY,
            name TEXT NOT NULL,
            owner_id TEXT NOT NULL REFERENCES fixture_person(id),
            app_invite_policy TEXT NOT NULL) STRICT;
        CREATE TABLE fixture_membership(
            group_id TEXT NOT NULL REFERENCES fixture_group(id),
            person_id TEXT NOT NULL REFERENCES fixture_person(id),
            PRIMARY KEY(group_id, person_id)) STRICT;
        CREATE TABLE fixture_plan(
            id TEXT NOT NULL PRIMARY KEY,
            group_id TEXT NOT NULL REFERENCES fixture_group(id),
            title TEXT NOT NULL,
            host_id TEXT NOT NULL REFERENCES fixture_person(id),
            visibility TEXT NOT NULL,
            state TEXT NOT NULL,
            venue TEXT,
            starts_at TEXT,
            closes_at TEXT,
            duration_minutes INTEGER NOT NULL) STRICT;
        CREATE TABLE fixture_audience(
            plan_id TEXT NOT NULL REFERENCES fixture_plan(id),
            person_id TEXT NOT NULL REFERENCES fixture_person(id),
            PRIMARY KEY(plan_id, person_id)) STRICT;
        CREATE TABLE fixture_option(
            id TEXT NOT NULL PRIMARY KEY,
            plan_id TEXT NOT NULL REFERENCES fixture_plan(id),
            starts_at TEXT NOT NULL) STRICT;
        CREATE TABLE fixture_source(sha256 TEXT NOT NULL) STRICT;
        """;

    /// <summary>Opens a file's store and imports the file when the store doesn't hold it yet.</summary>
    /// <remarks>Loading the same file again changes nothing, so an answer that was given in the demo is kept.</remarks>
    /// <param name="json">The whole file as UTF-8.</param>
    /// <param name="cancellationToken">Stops before the store is opened.</param>
    /// <returns>The open store.</returns>
    /// <exception cref="FixtureRejectedException">The file is invalid. No store was opened or changed.</exception>
    public Task<LoadedFixture> LoadAsync(ReadOnlyMemory<byte> json, CancellationToken cancellationToken = default) =>
        OpenAsync(json, startOver: false, viewerId: null, cancellationToken);

    /// <summary>Deletes this file's store, with any answers, and imports the file again. Other stores are not touched.</summary>
    /// <param name="json">The whole file as UTF-8.</param>
    /// <param name="cancellationToken">Stops before the store is opened.</param>
    /// <returns>The open store. An earlier one for the same file must be closed before this call.</returns>
    /// <exception cref="FixtureRejectedException">The file is invalid. No store was opened or changed.</exception>
    public Task<LoadedFixture> ResetAsync(ReadOnlyMemory<byte> json, CancellationToken cancellationToken = default) =>
        OpenAsync(json, startOver: true, viewerId: null, cancellationToken);

    /// <summary>Finds the plans to which the viewer and a friend are both invited.</summary>
    /// <param name="fixture">The demo file.</param>
    /// <param name="friendshipId">The friendship, which the local server names after the same file.</param>
    /// <returns>The plans' event identifiers, or null when the friendship isn't in the file, such as one that was made later.</returns>
    public static IReadOnlySet<Guid>? SharedEventIds(Fixture fixture, Guid friendshipId) =>
        fixture.SimulatedState.UndirectedFriendships
            .FirstOrDefault(pair => pair.Contains(fixture.ViewerId) && EventId(fixture.Profile, $"{pair[0]}/{pair[1]}") == friendshipId)
            is { } friendship
            ? fixture.SimulatedState.Events
                .Where(plan => friendship.All(Audience(fixture, plan).Contains))
                .Select(plan => EventId(fixture.Profile, plan.Id))
                .ToHashSet()
            : null;

    /// <summary>Opens the store that one person in the file has on their phone. Each person has their own.</summary>
    /// <param name="json">The whole file as UTF-8.</param>
    /// <param name="startOver">Whether to delete an earlier store first.</param>
    /// <param name="viewerId">Whose phone this is, or null for the person whom the file names.</param>
    /// <param name="cancellationToken">Stops before the store is opened.</param>
    /// <returns>The open store. An earlier one for the same person must be closed before this call.</returns>
    /// <exception cref="FixtureRejectedException">The file is invalid. No store was opened or changed.</exception>
    public async Task<LoadedFixture> OpenAsync(
        ReadOnlyMemory<byte> json, bool startOver, string? viewerId, CancellationToken cancellationToken = default)
    {
        var fixture = FixtureReader.Read(json.Span);
        var hash = Convert.ToHexStringLower(SHA256.HashData(json.Span));
        var account = $"synthetic-fixture-{fixture.Profile}";
        if (viewerId is not null && viewerId != fixture.ViewerId)
        {
            fixture = fixture with { ViewerId = fixture.Users.Single(user => user.Id == viewerId).Id };
            account += $"-{viewerId}";
        }

        var connection = await databases.OpenAsync(account, cancellationToken).ConfigureAwait(false);
        try
        {
            if (startOver || !Holds(connection, hash))
            {
                // Also taken when an import was interrupted or the file has changed since.
                Delete(connection);
                connection = await databases.OpenAsync(account, CancellationToken.None).ConfigureAwait(false);
                var store = new RsvpStore(connection);
                foreach (var snapshot in VisibleEvents(fixture))
                {
                    store.Refresh(snapshot);
                }

                Import(connection, fixture, hash);
                return new LoadedFixture(account, fixture, store, Count(connection));
            }

            return new LoadedFixture(account, fixture, new RsvpStore(connection), Count(connection));
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Gets the event identifier that the app uses for a plan. It is the same after every import.</summary>
    /// <param name="profile">The file's profile name.</param>
    /// <param name="planId">The plan's identifier in the file.</param>
    /// <returns>An identifier that no other profile shares.</returns>
    public static Guid EventId(string profile, string planId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{profile}/{planId}")).AsSpan(0, 16));

    private static void Delete(SqliteConnection connection)
    {
        var path = connection.DataSource;
        connection.Dispose();
        foreach (var file in new[] { path + "-wal", path + "-shm", path })
        {
            File.Delete(file);
        }
    }

    // An open poll has no date yet, so it can't be an agenda event.
    private static IEnumerable<EventSnapshot> VisibleEvents(Fixture fixture) =>
        from plan in fixture.SimulatedState.Events
        let start = plan.StartLocal
        where start.HasValue && Audience(fixture, plan).Contains(fixture.ViewerId)
        let answer = ViewerAnswer(fixture, plan)
        select new EventSnapshot(
            EventId(fixture.Profile, plan.Id),
            plan.Title,
            FixtureReader.ToMoment(start.Value, plan.TimeZone),
            plan.Venue ?? "No venue in the demo file",
            fixture.Users.Single(user => user.Id == plan.HostId).DisplayName,
            EditVersion: 1,
            ScheduleRevision: 1,
            IsCancelled: plan.State == "cancelled",
            GoingCount: plan.Answers?.Going.Count ?? 0,
            ConfirmedAnswer: answer,
            AnswerVersion: answer is null ? 0 : 1,
            Notes: plan.Notes ?? string.Empty,
            Address: plan.Address ?? string.Empty);

    private static RsvpAnswer? ViewerAnswer(Fixture fixture, FixtureEvent plan) => plan.Answers switch
    {
        { } answers when answers.Going.Contains(fixture.ViewerId) => RsvpAnswer.Going,
        { } answers when answers.Maybe.Contains(fixture.ViewerId) => RsvpAnswer.Maybe,
        { } answers when answers.CantGo.Contains(fixture.ViewerId) => RsvpAnswer.CantGo,
        _ => null,
    };

    private static IReadOnlyList<string> Audience(Fixture fixture, FixtureEvent plan) =>
        plan.MemberAudience.MemberIds ?? fixture.SimulatedState.Groups.Single(group => group.Id == plan.GroupId).MemberIds;

    // The source row comes last in the same transaction, so a store that has it is complete.
    private static void Import(SqliteConnection connection, Fixture fixture, string hash)
    {
        var state = fixture.SimulatedState;
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, Schema);
        foreach (var area in fixture.Areas)
        {
            Insert("fixture_area", area.Id, area.Name);
        }

        foreach (var user in fixture.Users)
        {
            Insert(
                "fixture_person",
                user.Id,
                user.DisplayName,
                user.AreaId,
                !state.FriendDiscoveryOptOut.Contains(user.Id),
                state.DefaultUserSettings.ShareFreeBusy,
                state.DefaultUserSettings.ShareLocation,
                state.DefaultUserSettings.ExternalCalendarSync);
            foreach (var alias in user.Aliases)
            {
                Insert("fixture_alias", user.Id, alias);
            }
        }

        foreach (var pair in state.UndirectedFriendships)
        {
            Insert("fixture_friendship", pair[0], pair[1]);
        }

        foreach (var group in state.Groups)
        {
            Insert("fixture_group", group.Id, group.Name, group.OwnerId, group.AppInvitePolicy);
            foreach (var member in group.MemberIds)
            {
                Insert("fixture_membership", group.Id, member);
            }
        }

        foreach (var plan in state.Events)
        {
            Insert(
                "fixture_plan",
                plan.Id,
                plan.GroupId,
                plan.Title,
                plan.HostId,
                plan.Visibility,
                plan.State,
                plan.Venue,
                Moment(plan.StartLocal, plan),
                Moment(plan.ClosesLocal, plan),
                plan.DurationMinutes);
            foreach (var person in Audience(fixture, plan))
            {
                Insert("fixture_audience", plan.Id, person);
            }

            foreach (var option in plan.Options ?? [])
            {
                Insert("fixture_option", option.Id, plan.Id, Moment(option.StartLocal, plan));
            }
        }

        Insert("fixture_source", hash);
        transaction.Commit();

        static string? Moment(DateTime? local, FixtureEvent plan) =>
            local is { } time ? FixtureReader.ToMoment(time, plan.TimeZone).ToString("O") : null;

        void Insert(string table, params object?[] values) => Execute(
            connection,
            transaction,
            $"INSERT INTO {table} VALUES({string.Join(", ", values.Select((_, index) => $"${index}"))});",
            values);
    }

    private static bool Holds(SqliteConnection connection, string hash) =>
        Scalar(connection, "SELECT count(*) FROM sqlite_master WHERE name = 'fixture_source';") == 1
        && Scalar(connection, "SELECT count(*) FROM fixture_source WHERE sha256 = $0;", hash) == 1;

    private static FixtureCounts Count(SqliteConnection connection) => new(
        Scalar(connection, "SELECT count(*) FROM fixture_person;"),
        Scalar(connection, "SELECT count(*) FROM fixture_area;"),
        Scalar(connection, "SELECT count(*) FROM fixture_membership;"),
        Scalar(connection, "SELECT count(*) FROM fixture_plan;"));

    private static int Scalar(SqliteConnection connection, string sql, params object?[] values)
    {
        using var command = Command(connection, null, sql, values);
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql, params object?[] values)
    {
        using var command = Command(connection, transaction, sql, values);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? transaction, string sql, object?[] values)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
#pragma warning disable CA2100 // The text is built from constants in this file. Values are always parameters.
        command.CommandText = sql;
#pragma warning restore CA2100
        for (var index = 0; index < values.Length; index++)
        {
            command.Parameters.AddWithValue($"${index}", values[index] ?? DBNull.Value);
        }

        return command;
    }
}
