using System.Globalization;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Local.Groups;

/// <summary>Stores a person's groups in their account's encrypted database.</summary>
public sealed class GroupStore : IGroupStore, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Lock _gate = new();

    /// <summary>Prepares the store on an open encrypted connection of its own and takes ownership of it.</summary>
    /// <param name="connection">A connection from <see cref="AccountDatabaseFactory"/>.</param>
    /// <exception cref="InvalidOperationException">A newer version of the app created this database.</exception>
    public GroupStore(SqliteConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        try
        {
            AccountDatabaseSchema.Update(connection);
        }
        catch
        {
            // The caller gets no store to dispose, so nobody else would close the file.
            connection.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public GroupsSnapshot Read() => InTransaction(transaction =>
    {
        var members = new Dictionary<Guid, List<GroupMember>>();
        using (var command = Command(
            transaction, "SELECT group_id, membership_id, display_name, role, is_you, partner_id, asks_you FROM friend_group_member ORDER BY position;"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (!members.TryGetValue(reader.GetGuid(0), out var list))
                {
                    members[reader.GetGuid(0)] = list = [];
                }

                list.Add(new GroupMember(
                    reader.GetGuid(1),
                    reader.GetString(2),
                    (GroupRole)reader.GetInt32(3),
                    reader.GetBoolean(4),
                    reader.IsDBNull(5) ? null : reader.GetGuid(5),
                    reader.GetBoolean(6)));
            }
        }

        var groups = new List<LocalGroup>();
        using (var command = Command(transaction, "SELECT group_id, name, role, is_current FROM friend_group;"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var id = reader.GetGuid(0);
                groups.Add(new LocalGroup(
                    new GroupDetails(id, reader.GetString(1), (GroupRole)reader.GetInt32(2), members.GetValueOrDefault(id) ?? []),
                    reader.GetBoolean(3)));
            }
        }

        return new GroupsSnapshot(
            [.. groups.OrderBy(item => item.Group.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Group.GroupId)],
            (string?)Scalar(transaction, "SELECT name FROM group_creation;"));
    });

    /// <inheritdoc/>
    public void Replace(IReadOnlyList<GroupDetails> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        InTransaction(transaction =>
        {
            var waiting = (string?)Scalar(transaction, "SELECT name FROM group_creation;");
            if (waiting is not null && groups.Any(group =>
                group.Role == GroupRole.Owner && group.Name == waiting && !Holds(transaction, group.GroupId)))
            {
                Execute(transaction, "DELETE FROM group_creation;");
            }

            var current = Scalar(transaction, "SELECT group_id FROM friend_group WHERE is_current = 1;") is string id
                ? Guid.Parse(id, CultureInfo.InvariantCulture)
                : (Guid?)null;
            Execute(transaction, "DELETE FROM friend_group;");
            var next = groups.FirstOrDefault(group => group.GroupId == current)
                ?? groups.OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(group => group.GroupId).FirstOrDefault();
            foreach (var group in groups)
            {
                Insert(transaction, group, isCurrent: group == next);
            }

            return 0;
        });
    }

    /// <inheritdoc/>
    public void Switch(Guid groupId) => InTransaction(transaction =>
        Holds(transaction, groupId) ? MakeCurrent(transaction, groupId) : 0);

    /// <inheritdoc/>
    public CreateGroupRequest BeginCreation(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return InTransaction(transaction =>
        {
            if (Scalar(transaction, "SELECT operation_id FROM group_creation WHERE name = $name;", ("$name", name)) is string known)
            {
                return new CreateGroupRequest(Guid.Parse(known, CultureInfo.InvariantCulture), name);
            }

            var request = new CreateGroupRequest(Guid.NewGuid(), name);
            Execute(transaction, "DELETE FROM group_creation;");
            Execute(
                transaction,
                "INSERT INTO group_creation(operation_id, name) VALUES($operation, $name);",
                ("$operation", request.OperationId),
                ("$name", name));
            return request;
        });
    }

    /// <inheritdoc/>
    public void CompleteCreation(GroupDetails group)
    {
        ArgumentNullException.ThrowIfNull(group);
        InTransaction(transaction =>
        {
            Execute(transaction, "DELETE FROM group_creation;");
            Execute(transaction, "DELETE FROM friend_group WHERE group_id = $group;", ("$group", group.GroupId));
            Insert(transaction, group, isCurrent: false);
            return MakeCurrent(transaction, group.GroupId);
        });
    }

    /// <inheritdoc/>
    public void AbandonCreation() => InTransaction(transaction => Execute(transaction, "DELETE FROM group_creation;"));

    /// <summary>Closes the database after any call that is still running.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _connection.Dispose();
        }
    }

    private bool Holds(SqliteTransaction transaction, Guid groupId) =>
        Scalar(transaction, "SELECT 1 FROM friend_group WHERE group_id = $group;", ("$group", groupId)) is not null;

    // Two steps, because at no moment may two groups be current.
    private int MakeCurrent(SqliteTransaction transaction, Guid groupId)
    {
        Execute(transaction, "UPDATE friend_group SET is_current = 0 WHERE is_current = 1;");
        return Execute(transaction, "UPDATE friend_group SET is_current = 1 WHERE group_id = $group;", ("$group", groupId));
    }

    private void Insert(SqliteTransaction transaction, GroupDetails group, bool isCurrent)
    {
        Execute(
            transaction,
            "INSERT INTO friend_group(group_id, name, role, is_current) VALUES($group, $name, $role, $current);",
            ("$group", group.GroupId),
            ("$name", group.Name),
            ("$role", (int)group.Role),
            ("$current", isCurrent));
        for (var position = 0; position < group.Members.Count; position++)
        {
            var member = group.Members[position];
            Execute(
                transaction,
                """
                INSERT INTO friend_group_member(membership_id, group_id, position, display_name, role, is_you, partner_id, asks_you)
                VALUES($membership, $group, $position, $name, $role, $you, $partner, $asks);
                """,
                ("$membership", member.MembershipId),
                ("$group", group.GroupId),
                ("$position", position),
                ("$name", member.DisplayName),
                ("$role", (int)member.Role),
                ("$you", member.IsYou),
                ("$partner", member.PartnerId ?? (object)DBNull.Value),
                ("$asks", member.AsksYou));
        }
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

    private SqliteCommand Command(SqliteTransaction transaction, string sql, params (string Name, object Value)[] values)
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
