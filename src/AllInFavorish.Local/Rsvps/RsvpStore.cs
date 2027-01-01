using System.Globalization;
using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Local.Rsvps;

/// <summary>Stores events and RSVPs in one account's encrypted database.</summary>
/// <remarks>
/// The confirmed event and the outbox are separate tables, so a waiting choice can never look confirmed. An event has at
/// most one sent command and one later choice.
/// </remarks>
public sealed class RsvpStore : IRsvpStore, IDisposable
{
    private const int SchemaVersion = 2;
    private const string Sent = "sent";
    private const string Review = "review";

    private readonly SqliteConnection _connection;
    private readonly Lock _gate = new();

    /// <summary>Prepares the store on an open encrypted connection and takes ownership of it.</summary>
    /// <param name="connection">A connection from <see cref="AccountDatabaseFactory"/>.</param>
    /// <exception cref="InvalidOperationException">A newer version of the app created this database.</exception>
    public RsvpStore(SqliteConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        Migrate();
    }

    /// <inheritdoc/>
    public LocalRsvp? Find(Guid eventId)
    {
        lock (_gate)
        {
            return Read(eventId, null);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<LocalRsvp> List() => InTransaction(transaction =>
    {
        var ids = new List<Guid>();
        using (var command = Command(transaction, "SELECT event_id FROM event;"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                ids.Add(reader.GetGuid(0));
            }
        }

        return ids.Select(id => Read(id, transaction)!).OrderBy(item => item.Event.StartsAt).ToList();
    });

    /// <inheritdoc/>
    public LocalRsvp Choose(Guid eventId, RsvpAnswer answer) => InTransaction(transaction =>
    {
        var current = ReadEvent(eventId, transaction) ?? throw new InvalidOperationException("The event is not on this phone.");
        if (current.IsCancelled)
        {
            throw new InvalidOperationException("The event is cancelled.");
        }

        if (current.IsOnlyHere)
        {
            var answered = current with
            {
                ConfirmedAnswer = answer,
                GoingCount = answer == RsvpAnswer.Going ? 1 : 0,
                AnswerVersion = current.AnswerVersion + 1,
            };
            Save(answered, transaction);
            return Read(eventId, transaction)!;
        }

        Execute(transaction, "DELETE FROM outbox WHERE event_id = $event AND state <> 'sent';", ("$event", eventId));
        Execute(
            transaction,
            """
            INSERT INTO outbox(operation_id, event_id, answer, schedule_revision, base_answer_version, chosen_for, state)
            VALUES($operation, $event, $answer, $schedule, $base, $chosenFor, 'queued');
            """,
            ("$operation", Guid.NewGuid()),
            ("$event", eventId),
            ("$answer", (int)answer),
            ("$schedule", current.ScheduleRevision),
            ("$base", current.AnswerVersion),
            ("$chosenFor", Format(current.StartsAt)));
        return Read(eventId, transaction)!;
    });

    /// <inheritdoc/>
    public void KeepConfirmed(Guid eventId) => InTransaction(transaction =>
        Execute(transaction, "DELETE FROM outbox WHERE event_id = $event AND state = 'review';", ("$event", eventId)));

    /// <inheritdoc/>
    public void Refresh(EventSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        InTransaction(transaction =>
        {
            Save(snapshot, transaction);
            return 0;
        });
    }

    /// <inheritdoc/>
    public void SavePlan(PlanDraft plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(plan.Title, nameof(plan));
        InTransaction(transaction =>
        {
            var known = ReadEvent(plan.PlanId, transaction);
            if (known is { IsOnlyHere: false })
            {
                throw new InvalidOperationException("Others also have this event.");
            }

            var moved = known is not null && (known.StartsAt != plan.StartsAt || known.Venue != plan.Venue);
            Save(
                new EventSnapshot(
                    plan.PlanId,
                    plan.Title,
                    plan.StartsAt,
                    plan.Venue,
                    HostName: "You",
                    EditVersion: (known?.EditVersion ?? 0) + 1,
                    ScheduleRevision: (known?.ScheduleRevision ?? 1) + (moved ? 1 : 0),
                    IsCancelled: false,
                    GoingCount: known?.GoingCount ?? 1,
                    ConfirmedAnswer: known is null ? RsvpAnswer.Going : known.ConfirmedAnswer,
                    AnswerVersion: known?.AnswerVersion ?? 1,
                    plan.Notes,
                    IsOnlyHere: true,
                    plan.Address),
                transaction);
            return 0;
        });
    }

    /// <inheritdoc/>
    public void DeletePlan(Guid planId) => InTransaction(transaction =>
        Execute(transaction, "DELETE FROM event WHERE event_id = $event AND is_only_here = 1;", ("$event", planId)));

    /// <inheritdoc/>
    public RsvpCommand? TakeNext(IReadOnlySet<Guid> skip)
    {
        ArgumentNullException.ThrowIfNull(skip);
        return InTransaction(transaction =>
        {
            RsvpCommand? next = null;
            using (var command = Command(
                transaction,
                """
                SELECT operation_id, event_id, answer, schedule_revision, base_answer_version FROM outbox AS o
                WHERE state = 'sent'
                   OR (state = 'queued' AND NOT EXISTS (SELECT 1 FROM outbox WHERE event_id = o.event_id AND state = 'sent'))
                ORDER BY sequence;
                """))
            using (var reader = command.ExecuteReader())
            {
                while (next is null && reader.Read())
                {
                    if (!skip.Contains(reader.GetGuid(1)))
                    {
                        next = new RsvpCommand(
                            reader.GetGuid(0), reader.GetGuid(1), (RsvpAnswer)reader.GetInt32(2), reader.GetInt64(3), reader.GetInt64(4));
                    }
                }
            }

            if (next is not null)
            {
                Execute(transaction, "UPDATE outbox SET state = 'sent' WHERE operation_id = $operation;", ("$operation", next.OperationId));
            }

            return next;
        });
    }

    /// <inheritdoc/>
    public void Complete(RsvpCommand command, RsvpOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(command);
        InTransaction(transaction =>
        {
            var state = Scalar(transaction, "SELECT state FROM outbox WHERE operation_id = $operation;", ("$operation", command.OperationId));
            if (state is not Sent)
            {
                return 0; // A late or repeated reply.
            }

            switch (outcome)
            {
                case RsvpOutcome.Accepted accepted:
                    Execute(transaction, "DELETE FROM outbox WHERE operation_id = $operation;", ("$operation", command.OperationId));

                    // A later choice on this phone was made knowing about this one, so it builds on this commit. That is
                    // only true when nobody else has changed the answer since.
                    if (accepted.Current.AnswerVersion == command.BaseAnswerVersion + 1)
                    {
                        Execute(
                            transaction,
                            """
                            UPDATE outbox SET base_answer_version = $version
                            WHERE event_id = $event AND state = 'queued' AND base_answer_version = $base;
                            """,
                            ("$version", accepted.Current.AnswerVersion),
                            ("$event", command.EventId),
                            ("$base", command.BaseAnswerVersion));
                    }

                    Save(accepted.Current, transaction);
                    break;

                case RsvpOutcome.Conflict conflict:
                    // Keep only the latest choice for review.
                    Execute(
                        transaction,
                        """
                        DELETE FROM outbox WHERE operation_id = $operation
                            AND EXISTS (SELECT 1 FROM outbox WHERE event_id = $event AND state <> 'sent');
                        """,
                        ("$operation", command.OperationId),
                        ("$event", command.EventId));
                    Execute(transaction, "UPDATE outbox SET state = 'review' WHERE event_id = $event;", ("$event", command.EventId));
                    Save(conflict.Current, transaction);
                    break;

                case RsvpOutcome.AccessDenied:
                    Execute(transaction, "DELETE FROM outbox WHERE event_id = $event;", ("$event", command.EventId));
                    Execute(transaction, "DELETE FROM event WHERE event_id = $event;", ("$event", command.EventId));
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(outcome));
            }

            return 0;
        });
    }

    /// <summary>Closes the database after any call that is still running.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _connection.Dispose();
        }
    }

    private static string Format(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string value) =>
        DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.None);

    private void Migrate() => InTransaction(transaction =>
    {
        var version = (long)Scalar(transaction, "PRAGMA user_version;")!;
        if (version > SchemaVersion)
        {
            throw new InvalidOperationException("This database was created by a newer version of the app.");
        }

        if (version == 0)
        {
            Execute(
                transaction,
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
                """);
        }

        if (version < 2)
        {
            Execute(
                transaction,
                """
                ALTER TABLE event ADD COLUMN notes TEXT NOT NULL DEFAULT '';
                ALTER TABLE event ADD COLUMN is_only_here INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE event ADD COLUMN address TEXT NOT NULL DEFAULT '';
                PRAGMA user_version = 2;
                """);
        }

        return 0;
    });

    private void Save(EventSnapshot incoming, SqliteTransaction transaction)
    {
        var known = ReadEvent(incoming.EventId, transaction);
        if (known is not null && (incoming.EditVersion < known.EditVersion || incoming.AnswerVersion < known.AnswerVersion))
        {
            return; // Replies can arrive out of order.
        }

        Execute(
            transaction,
            """
            INSERT INTO event VALUES($event, $title, $startsAt, $venue, $host, $edit, $schedule, $cancelled, $going, $answer, $version,
                $notes, $onlyHere, $address)
            ON CONFLICT(event_id) DO UPDATE SET
                title = excluded.title, starts_at = excluded.starts_at, venue = excluded.venue,
                host_name = excluded.host_name, edit_version = excluded.edit_version,
                schedule_revision = excluded.schedule_revision, is_cancelled = excluded.is_cancelled,
                going_count = excluded.going_count, confirmed_answer = excluded.confirmed_answer,
                answer_version = excluded.answer_version, notes = excluded.notes, is_only_here = excluded.is_only_here,
                address = excluded.address;
            """,
            ("$event", incoming.EventId),
            ("$title", incoming.Title),
            ("$startsAt", Format(incoming.StartsAt)),
            ("$venue", incoming.Venue),
            ("$host", incoming.HostName),
            ("$edit", incoming.EditVersion),
            ("$schedule", incoming.ScheduleRevision),
            ("$cancelled", incoming.IsCancelled),
            ("$going", incoming.GoingCount),
            ("$answer", (object?)(int?)incoming.ConfirmedAnswer ?? DBNull.Value),
            ("$version", incoming.AnswerVersion),
            ("$notes", incoming.Notes),
            ("$onlyHere", incoming.IsOnlyHere),
            ("$address", incoming.Address));

        if (incoming.IsCancelled)
        {
            Execute(transaction, "DELETE FROM outbox WHERE event_id = $event;", ("$event", incoming.EventId));
            return;
        }

        // A sent command keeps its place: only the service can say whether it was committed.
        Execute(
            transaction,
            """
            UPDATE outbox SET state = 'review'
            WHERE event_id = $event AND state = 'queued'
              AND (schedule_revision <> $schedule
                   OR (base_answer_version <> $version
                       AND NOT EXISTS (SELECT 1 FROM outbox WHERE event_id = $event AND state = 'sent')));
            """,
            ("$event", incoming.EventId),
            ("$schedule", incoming.ScheduleRevision),
            ("$version", incoming.AnswerVersion));
    }

    private LocalRsvp? Read(Guid eventId, SqliteTransaction? transaction)
    {
        if (ReadEvent(eventId, transaction) is not { } confirmed)
        {
            return null;
        }

        using var command = Command(
            transaction,
            "SELECT state, answer, operation_id, chosen_for FROM outbox WHERE event_id = $event ORDER BY sequence DESC LIMIT 1;",
            ("$event", eventId));
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new LocalRsvp(
                confirmed,
                reader.GetString(0) == Review ? RsvpSyncState.NeedsReview : RsvpSyncState.Pending,
                (RsvpAnswer)reader.GetInt32(1),
                reader.GetGuid(2),
                Parse(reader.GetString(3)))
            : new LocalRsvp(confirmed, RsvpSyncState.Confirmed, null, null, null);
    }

    private EventSnapshot? ReadEvent(Guid eventId, SqliteTransaction? transaction)
    {
        using var command = Command(transaction, "SELECT * FROM event WHERE event_id = $event;", ("$event", eventId));
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new EventSnapshot(
                reader.GetGuid(0),
                reader.GetString(1),
                Parse(reader.GetString(2)),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetInt64(5),
                reader.GetInt64(6),
                reader.GetBoolean(7),
                reader.GetInt32(8),
                reader.IsDBNull(9) ? null : (RsvpAnswer)reader.GetInt32(9),
                reader.GetInt64(10),
                reader.GetString(11),
                reader.GetBoolean(12),
                reader.GetString(13))
            : null;
    }

    private T InTransaction<T>(Func<SqliteTransaction, T> work)
    {
        lock (_gate)
        {
            // Disposing without a commit rolls everything back.
            using var transaction = _connection.BeginTransaction();
            var result = work(transaction);
            transaction.Commit();
            return result;
        }
    }

    private SqliteCommand Command(SqliteTransaction? transaction, string sql, params (string Name, object Value)[] values)
    {
        var command = _connection.CreateCommand();
        command.Transaction = transaction;
#pragma warning disable CA2100 // Every caller passes constant SQL. Values are always parameters.
        command.CommandText = sql;
#pragma warning restore CA2100
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }

    private int Execute(SqliteTransaction transaction, string sql, params (string Name, object Value)[] values)
    {
        using var command = Command(transaction, sql, values);
        return command.ExecuteNonQuery();
    }

    private object? Scalar(SqliteTransaction transaction, string sql, params (string Name, object Value)[] values)
    {
        using var command = Command(transaction, sql, values);
        return command.ExecuteScalar();
    }
}
