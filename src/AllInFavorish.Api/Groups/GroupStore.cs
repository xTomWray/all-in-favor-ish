using System.Globalization;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Groups;

/// <summary>Keeps groups and memberships in DynamoDB. Every read checks the caller's current membership.</summary>
/// <param name="database">The DynamoDB client.</param>
/// <param name="options">Names the table.</param>
/// <param name="timeProvider">Supplies the time of each change.</param>
internal sealed class GroupStore(IAmazonDynamoDB database, IOptions<TableOptions> options, TimeProvider timeProvider)
{
    private const string Active = "active";
    private const string NotThereYet = $"attribute_not_exists({TableKeys.Partition})";
    private const int KeysPerBatch = 100; // DynamoDB's limit.
    private const int Attempts = 5;

    private readonly string _table = options.Value.Name;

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
        var pointers = await QueryAsync(TableKeys.AccountPartition(caller.AccountId), TableKeys.GroupPrefix, cancellationToken);
        var groupIds = pointers.Select(item => Guid.Parse(item["groupId"].S, CultureInfo.InvariantCulture)).ToList();
        var items = await ReadAllAsync(
            [.. groupIds.SelectMany(id => new[] { TableKeys.Group(id), TableKeys.Member(id, caller.AccountId) })], cancellationToken);

        // The pointers only say where to look. The membership itself decides.
        return [.. groupIds
            .Select(id => Summarize(id, Find(items, TableKeys.Group(id)), Find(items, TableKeys.Member(id, caller.AccountId))))
            .OfType<GroupSummary>()
            .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.GroupId)];
    }

    /// <summary>Finds one group and its current members.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The group, or null when it doesn't exist or the caller isn't a member. The two look the same on purpose.</returns>
    public async Task<GroupDetails?> FindAsync(Caller caller, Guid groupId, CancellationToken cancellationToken)
    {
        var own = await ReadAllAsync([TableKeys.Group(groupId), TableKeys.Member(groupId, caller.AccountId)], cancellationToken);
        if (Summarize(groupId, Find(own, TableKeys.Group(groupId)), Find(own, TableKeys.Member(groupId, caller.AccountId))) is not { } group)
        {
            return null;
        }

        var members = (await QueryAsync(TableKeys.GroupPartition(groupId), TableKeys.MemberPrefix, cancellationToken))
            .Where(IsActive)
            .Select(item => new GroupMember(
                Guid.Parse(item["membershipId"].S, CultureInfo.InvariantCulture),
                item["displayName"].S,
                ReadRole(item),
                item["accountId"].S == caller.AccountId))
            .OrderBy(member => member.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(member => member.MembershipId)
            .ToList();

        // The caller can be removed between the two reads.
        return members.Any(member => member.IsYou) ? new GroupDetails(groupId, group.Name, group.Role, members) : null;
    }

    private static GroupSummary? Summarize(
        Guid groupId, Dictionary<string, AttributeValue>? group, Dictionary<string, AttributeValue>? membership) =>
        group is not null && membership is not null && IsActive(membership)
            ? new GroupSummary(groupId, group["name"].S, ReadRole(membership))
            : null;

    private static bool IsActive(Dictionary<string, AttributeValue> membership) => membership["status"].S == Active;

    private static GroupRole ReadRole(Dictionary<string, AttributeValue> membership) => Enum.Parse<GroupRole>(membership["role"].S);

    private static Dictionary<string, AttributeValue>? Find(
        List<Dictionary<string, AttributeValue>> items, Dictionary<string, AttributeValue> key) =>
        items.Find(item => item[TableKeys.Partition].S == key[TableKeys.Partition].S && item[TableKeys.Sort].S == key[TableKeys.Sort].S);

    private TransactWriteItemsRequest Creation(Caller caller, Guid operationId, string name, Guid groupId, Guid membershipId)
    {
        var now = new AttributeValue(timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        return new TransactWriteItemsRequest
        {
            TransactItems =
            [
                PutNew(TableKeys.Receipt(caller.AccountId, operationId), new()
                {
                    ["kind"] = new("create-group"),
                    ["name"] = new(name),
                    ["groupId"] = new(groupId.ToString()),
                    ["createdAt"] = now,
                }),
                PutNew(TableKeys.Group(groupId), new()
                {
                    ["name"] = new(name),
                    ["ownerId"] = new(caller.AccountId),
                    ["createdAt"] = now,
                }),
                PutNew(TableKeys.Member(groupId, caller.AccountId), new()
                {
                    ["accountId"] = new(caller.AccountId),
                    ["membershipId"] = new(membershipId.ToString()),
                    ["displayName"] = new(caller.DisplayName),
                    ["role"] = new(nameof(GroupRole.Owner)),
                    ["status"] = new(Active),
                    ["joinedAt"] = now,
                }),
                PutNew(TableKeys.AccountGroup(caller.AccountId, groupId), new() { ["groupId"] = new(groupId.ToString()) }),
            ],
        };
    }

    private TransactWriteItem PutNew(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values)
    {
        foreach (var (name, value) in key)
        {
            values[name] = value;
        }

        return new() { Put = new Put { TableName = _table, Item = values, ConditionExpression = NotThereYet } };
    }

    private async Task<CreateGroupResult?> ReadReceiptAsync(
        Caller caller, Guid operationId, string name, CancellationToken cancellationToken)
    {
        var receipts = await ReadAllAsync([TableKeys.Receipt(caller.AccountId, operationId)], cancellationToken);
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

    private async Task<List<Dictionary<string, AttributeValue>>> QueryAsync(
        string partition, string sortPrefix, CancellationToken cancellationToken)
    {
        var found = new List<Dictionary<string, AttributeValue>>();
        Dictionary<string, AttributeValue>? next = null;
        do
        {
            var page = await database.QueryAsync(
                new QueryRequest
                {
                    TableName = _table,
                    KeyConditionExpression = $"{TableKeys.Partition} = :partition AND begins_with({TableKeys.Sort}, :prefix)",
                    ExpressionAttributeValues = new() { [":partition"] = new(partition), [":prefix"] = new(sortPrefix) },
                    ConsistentRead = true,
                    ExclusiveStartKey = next,
                },
                cancellationToken);
            found.AddRange(page.Items ?? []);
            next = page.LastEvaluatedKey;
        }
        while (next is { Count: > 0 });
        return found;
    }

    private async Task<List<Dictionary<string, AttributeValue>>> ReadAllAsync(
        List<Dictionary<string, AttributeValue>> keys, CancellationToken cancellationToken)
    {
        var found = new List<Dictionary<string, AttributeValue>>();
        foreach (var batch in keys.Chunk(KeysPerBatch))
        {
            var waiting = batch.ToList();
            for (var attempt = 1; waiting.Count > 0; attempt++)
            {
                // DynamoDB may leave some keys for later when it is busy. A list with gaps would look like lost groups.
                if (attempt > Attempts)
                {
                    throw new ProvisionedThroughputExceededException("DynamoDB didn't return every item.");
                }

                if (attempt > 1)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt), timeProvider, cancellationToken);
                }

                var answer = await database.BatchGetItemAsync(
                    new BatchGetItemRequest
                    {
                        RequestItems = new() { [_table] = new KeysAndAttributes { Keys = waiting, ConsistentRead = true } },
                    },
                    cancellationToken);
                found.AddRange(answer.Responses?.GetValueOrDefault(_table) ?? []);
                waiting = answer.UnprocessedKeys?.GetValueOrDefault(_table)?.Keys ?? [];
            }
        }

        return found;
    }
}
