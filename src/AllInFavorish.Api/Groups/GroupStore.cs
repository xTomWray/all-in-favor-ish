using System.Globalization;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Partners;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Friends;
using AllInFavorish.Contracts.Groups;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Groups;

/// <summary>Keeps groups and memberships in DynamoDB. Every read checks the caller's current membership.</summary>
/// <param name="database">The DynamoDB client.</param>
/// <param name="table">Reads the table and prepares writes to it.</param>
/// <param name="couples">Puts partners next to each other.</param>
/// <param name="timeProvider">Supplies the time of each change.</param>
internal sealed class GroupStore(IAmazonDynamoDB database, Table table, Couples couples, TimeProvider timeProvider)
{
    private const string Active = "active";
    private const int Attempts = 5;

    /// <summary>Creates a group and its owner's membership together, or returns what an earlier attempt created.</summary>
    /// <param name="caller">Becomes the owner.</param>
    /// <param name="operationId">The same for every retry of one intended group.</param>
    /// <param name="name">A name that was checked.</param>
    /// <param name="cancellationToken">Stops waiting. The group may still have been created.</param>
    /// <returns>The group, or why there is none.</returns>
    public async Task<CreateGroupResult> CreateAsync(Caller caller, Guid operationId, string name, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var groupId = Guid.NewGuid();
            var membershipId = Guid.NewGuid();
            try
            {
                await database.TransactWriteItemsAsync(Creation(caller, operationId, name, groupId, membershipId), cancellationToken);
                return new CreateGroupResult.Created(new GroupDetails(
                    groupId, name, GroupRole.Owner, [new GroupMember(membershipId, caller.DisplayName, GroupRole.Owner, IsYou: true)]));
            }
            catch (TransactionCanceledException)
            {
                // Usually an earlier attempt has finished. Two that run at the same moment can also cancel each other
                // before either has, and then there is no receipt yet.
                if (await ReadReceiptAsync(caller, operationId, name, cancellationToken) is { } earlier)
                {
                    return earlier;
                }

                if (attempt == Attempts)
                {
                    throw;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), timeProvider, cancellationToken);
            }
        }
    }

    /// <summary>Lists the groups that the caller belongs to now.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The groups by name.</returns>
    public async Task<IReadOnlyList<GroupSummary>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        var pointers = await table.QueryAsync(TableKeys.AccountPartition(caller.AccountId), TableKeys.GroupPrefix, cancellationToken);
        var groupIds = pointers.Select(item => Guid.Parse(item["groupId"].S, CultureInfo.InvariantCulture)).ToList();
        var items = await table.ReadAllAsync(
            [.. groupIds.SelectMany(id => new[] { TableKeys.Group(id), TableKeys.Member(id, caller.AccountId) })], cancellationToken);

        // The pointers only say where to look. The membership itself decides.
        return [.. groupIds
            .Select(id => Summarize(id, Table.Find(items, TableKeys.Group(id)), Table.Find(items, TableKeys.Member(id, caller.AccountId))))
            .OfType<GroupSummary>()
            .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.GroupId)];
    }

    /// <summary>Lists the groups that the caller and somebody else both belong to now.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="otherAccountId">The other person. The caller must be allowed to know about them.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The groups by name. It starts from the caller's own groups, so others can't appear.</returns>
    public async Task<IReadOnlyList<SharedGroup>> ListSharedAsync(
        Caller caller, string otherAccountId, CancellationToken cancellationToken)
    {
        var own = await ListAsync(caller, cancellationToken);
        var others = await table.ReadAllAsync([.. own.Select(group => TableKeys.Member(group.GroupId, otherAccountId))], cancellationToken);
        return [.. own
            .Where(group => Table.Find(others, TableKeys.Member(group.GroupId, otherAccountId)) is { } membership && IsActive(membership))
            .Select(group => new SharedGroup(group.GroupId, group.Name))];
    }

    /// <summary>Finds one group and its current members.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The group, or null when it doesn't exist or the caller isn't a member. The two look the same on purpose.</returns>
    public async Task<GroupDetails?> FindAsync(Caller caller, Guid groupId, CancellationToken cancellationToken)
    {
        var own = await table.ReadAllAsync([TableKeys.Group(groupId), TableKeys.Member(groupId, caller.AccountId)], cancellationToken);
        if (Summarize(groupId, Table.Find(own, TableKeys.Group(groupId)), Table.Find(own, TableKeys.Member(groupId, caller.AccountId))) is not { } group)
        {
            return null;
        }

        // The caller can be removed between the two reads.
        return await ReadMembersAsync(caller, groupId, cancellationToken) is { } members
            ? new GroupDetails(groupId, group.Name, group.Role, [.. members.Select(item => item.Member)])
            : null;
    }

    /// <summary>Reads the current members of one group.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The members by name, with partners next to each other, or null when the caller isn't one of them.</returns>
    public async Task<IReadOnlyList<Membership>?> ReadMembersAsync(Caller caller, Guid groupId, CancellationToken cancellationToken)
    {
        var members = (await table.QueryAsync(TableKeys.GroupPartition(groupId), TableKeys.MemberPrefix, cancellationToken))
            .Where(IsActive)
            .Select(item => new Membership(
                item["accountId"].S,
                new GroupMember(
                    Guid.Parse(item["membershipId"].S, CultureInfo.InvariantCulture),
                    item["displayName"].S,
                    ReadRole(item),
                    item["accountId"].S == caller.AccountId)))
            .OrderBy(item => item.Member.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Member.MembershipId)
            .ToList();
        return members.Exists(item => item.Member.IsYou) ? await couples.ArrangeAsync(members, cancellationToken) : null;
    }

    /// <summary>Prepares the membership that an accepted invitation makes. Only the invitations may call this.</summary>
    /// <param name="person">Who joins.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Steps for the transaction that accepts the invitation. Somebody who is already a member stays as they are.</returns>
    public async Task<IReadOnlyList<TransactWriteItem>> PrepareJoinAsync(Caller person, Guid groupId, CancellationToken cancellationToken)
    {
        var key = TableKeys.Member(groupId, person.AccountId);
        if (Table.Find(await table.ReadAllAsync([key], cancellationToken), key) is { } membership && IsActive(membership))
        {
            return [table.Require(key, "#status = :active", new() { [":active"] = new(Active) })];
        }

        // Each stay gets its own identifier, so nothing from an earlier one comes back.
        var now = new AttributeValue(timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        var joining = table.Put(key, MemberValues(person, Guid.NewGuid(), GroupRole.Member, now));
        joining.Put.ConditionExpression = $"attribute_not_exists({TableKeys.Partition}) OR #status <> :active";
        joining.Put.ExpressionAttributeNames = new() { ["#status"] = "status" };
        joining.Put.ExpressionAttributeValues = new() { [":active"] = new(Active) };
        return [joining, table.Put(TableKeys.AccountGroup(person.AccountId, groupId), new() { ["groupId"] = new(groupId.ToString()) })];
    }

    private static GroupSummary? Summarize(
        Guid groupId, Dictionary<string, AttributeValue>? group, Dictionary<string, AttributeValue>? membership) =>
        group is not null && membership is not null && IsActive(membership)
            ? new GroupSummary(groupId, group["name"].S, ReadRole(membership))
            : null;

    private static bool IsActive(Dictionary<string, AttributeValue> membership) => membership["status"].S == Active;

    private static GroupRole ReadRole(Dictionary<string, AttributeValue> membership) => Enum.Parse<GroupRole>(membership["role"].S);

    private static Dictionary<string, AttributeValue> MemberValues(Caller person, Guid membershipId, GroupRole role, AttributeValue now) => new()
    {
        ["accountId"] = new(person.AccountId),
        ["membershipId"] = new(membershipId.ToString()),
        ["displayName"] = new(person.DisplayName),
        ["role"] = new(role.ToString()),
        ["status"] = new(Active),
        ["joinedAt"] = now,
    };

    private TransactWriteItemsRequest Creation(Caller caller, Guid operationId, string name, Guid groupId, Guid membershipId)
    {
        var now = new AttributeValue(timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        return new TransactWriteItemsRequest
        {
            TransactItems =
            [
                table.PutNew(TableKeys.Receipt(caller.AccountId, operationId), new()
                {
                    ["kind"] = new("create-group"),
                    ["name"] = new(name),
                    ["groupId"] = new(groupId.ToString()),
                    ["createdAt"] = now,
                }),
                table.PutNew(TableKeys.Group(groupId), new()
                {
                    ["name"] = new(name),
                    ["ownerId"] = new(caller.AccountId),
                    ["createdAt"] = now,
                }),
                table.PutNew(TableKeys.Member(groupId, caller.AccountId), MemberValues(caller, membershipId, GroupRole.Owner, now)),
                table.PutNew(TableKeys.AccountGroup(caller.AccountId, groupId), new() { ["groupId"] = new(groupId.ToString()) }),
            ],
        };
    }

    private async Task<CreateGroupResult?> ReadReceiptAsync(
        Caller caller, Guid operationId, string name, CancellationToken cancellationToken)
    {
        var receipts = await table.ReadAllAsync([TableKeys.Receipt(caller.AccountId, operationId)], cancellationToken);
        if (receipts.Count == 0)
        {
            return null;
        }

        if (receipts[0]["kind"].S != "create-group" || receipts[0]["name"].S != name)
        {
            return new CreateGroupResult.OperationReused();
        }

        var groupId = Guid.Parse(receipts[0]["groupId"].S, CultureInfo.InvariantCulture);
        return await FindAsync(caller, groupId, cancellationToken) is { } group
            ? new CreateGroupResult.Created(group)
            : new CreateGroupResult.NoLongerMember();
    }
}
