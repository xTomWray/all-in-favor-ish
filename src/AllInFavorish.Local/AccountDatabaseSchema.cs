using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Local;

/// <summary>Creates and updates the tables of an account's database. Every store in that database shares this schema.</summary>
public static class AccountDatabaseSchema
{
    // One entry per version. Never change an entry that a release contains: add the next one.
    private static readonly string[] Versions =
    [
        // 1: events and the answers that wait to be sent.
        """
            CREATE TABLE event(
                event_id TEXT NOT NULL PRIMARY KEY,
                title TEXT NOT NULL,
                starts_at TEXT NOT NULL,
                venue TEXT NOT NULL,
                host_name TEXT NOT NULL,
                edit_version INTEGER NOT NULL,
                schedule_revision INTEGER NOT NULL,
                is_cancelled INTEGER NOT NULL,
                going_count INTEGER NOT NULL,
                confirmed_answer INTEGER,
                answer_version INTEGER NOT NULL) STRICT;
            CREATE TABLE outbox(
                sequence INTEGER PRIMARY KEY AUTOINCREMENT,
                operation_id TEXT NOT NULL UNIQUE,
                event_id TEXT NOT NULL REFERENCES event(event_id),
                answer INTEGER NOT NULL,
                schedule_revision INTEGER NOT NULL,
                base_answer_version INTEGER NOT NULL,
                chosen_for TEXT NOT NULL,
                state TEXT NOT NULL CHECK(state IN ('queued', 'sent', 'review'))) STRICT;
            CREATE UNIQUE INDEX outbox_one_sent ON outbox(event_id) WHERE state = 'sent';
            CREATE UNIQUE INDEX outbox_one_later ON outbox(event_id) WHERE state <> 'sent';
        """,

        // 2: plans that exist only on this phone.
        """
            ALTER TABLE event ADD COLUMN notes TEXT NOT NULL DEFAULT '';
            ALTER TABLE event ADD COLUMN is_only_here INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE event ADD COLUMN address TEXT NOT NULL DEFAULT '';
        """,
    ];

    /// <summary>Brings the database to this app's version. What it holds is kept.</summary>
    /// <param name="connection">A connection from <see cref="AccountDatabaseFactory"/>.</param>
    /// <exception cref="InvalidOperationException">A newer version of the app created this database.</exception>
    /// <remarks>All missing versions are added together, so a failure leaves the database as it was.</remarks>
    public static void Update(SqliteConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        var version = (int)(long)command.ExecuteScalar()!;
        if (version > Versions.Length)
        {
            throw new InvalidOperationException("This database was created by a newer version of the app.");
        }

        if (version == Versions.Length)
        {
            return;
        }

#pragma warning disable CA2100 // Every statement is a constant above, and a PRAGMA takes no parameters.
        command.CommandText = string.Join('\n', Versions[version..])
            + string.Create(CultureInfo.InvariantCulture, $"\nPRAGMA user_version = {Versions.Length};");
#pragma warning restore CA2100
        command.ExecuteNonQuery();
        transaction.Commit();
    }
}
