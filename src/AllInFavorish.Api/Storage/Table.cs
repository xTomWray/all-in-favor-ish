using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Storage;

/// <summary>Reads the table and prepares writes to it. It knows nothing about who may see an item.</summary>
/// <param name="database">The DynamoDB client.</param>
/// <param name="options">Names the table.</param>
/// <param name="timeProvider">Waits between attempts.</param>
internal sealed class Table(IAmazonDynamoDB database, IOptions<TableOptions> options, TimeProvider timeProvider)
{
    private const int KeysPerBatch = 100; // DynamoDB's limit.
    private const int Attempts = 5;
    private static readonly string[] ReservedNames = ["status", "role"];

    private readonly string _table = options.Value.Name;

    /// <summary>Finds an item among those that were read.</summary>
    /// <param name="items">The items.</param>
    /// <param name="key">The item's key.</param>
    /// <returns>The item, or null when it doesn't exist.</returns>
    public static Dictionary<string, AttributeValue>? Find(
        List<Dictionary<string, AttributeValue>> items, Dictionary<string, AttributeValue> key) =>
        items.Find(item => item[TableKeys.Partition].S == key[TableKeys.Partition].S && item[TableKeys.Sort].S == key[TableKeys.Sort].S);

    /// <summary>Prepares an item that must not exist yet.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="values">Everything but the key.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem PutNew(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values) =>
        new() { Put = new Put { TableName = _table, Item = Merge(key, values), ConditionExpression = $"attribute_not_exists({TableKeys.Partition})" } };

    /// <summary>Prepares an item that replaces any earlier one.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="values">Everything but the key.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem Put(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values) =>
        new() { Put = new Put { TableName = _table, Item = Merge(key, values) } };

    /// <summary>Prepares the removal of an item, whether it exists or not.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem Delete(Dictionary<string, AttributeValue> key) =>
        new() { Delete = new Delete { TableName = _table, Key = key } };

    /// <summary>Prepares a change of some values. The item's other values stay, and a missing item is created.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="flags">Each value and its name.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem SetFlags(Dictionary<string, AttributeValue> key, params (string Name, bool Value)[] flags) => new()
    {
        Update = new Update
        {
            TableName = _table,
            Key = key,
            UpdateExpression = "SET " + string.Join(", ", flags.Select((_, index) => $"#name{index} = :value{index}")),
            ExpressionAttributeNames = flags.Index().ToDictionary(flag => $"#name{flag.Index}", flag => flag.Item.Name),
            ExpressionAttributeValues = flags.Index().ToDictionary(
                flag => $":value{flag.Index}", flag => new AttributeValue { BOOL = flag.Item.Value }),
        },
    };

    /// <summary>Prepares a check that stops a transaction when an item exists.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem RequireAbsent(Dictionary<string, AttributeValue> key) => new()
    {
        ConditionCheck = new ConditionCheck
        {
            TableName = _table,
            Key = key,
            ConditionExpression = $"attribute_not_exists({TableKeys.Partition})",
        },
    };

    /// <summary>Prepares a check that stops a transaction unless an item is as expected.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="condition">A DynamoDB condition. Write <c>#status</c> and <c>#role</c> for these two values, whose names are reserved words.</param>
    /// <param name="values">The condition's values, or null when it has none.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem Require(
        Dictionary<string, AttributeValue> key, string condition, Dictionary<string, AttributeValue>? values = null) => new()
        {
            ConditionCheck = new ConditionCheck
            {
                TableName = _table,
                Key = key,
                ConditionExpression = condition,
                ExpressionAttributeNames = NamesIn(condition),
                ExpressionAttributeValues = values,
            },
        };

    /// <summary>Prepares a change of an item, which stops a transaction unless the item is as expected.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="change">A DynamoDB update expression.</param>
    /// <param name="condition">A DynamoDB condition.</param>
    /// <param name="values">The values of both.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem Update(
        Dictionary<string, AttributeValue> key, string change, string condition, Dictionary<string, AttributeValue> values) => new()
        {
            Update = new Update
            {
                TableName = _table,
                Key = key,
                UpdateExpression = change,
                ConditionExpression = condition,
                ExpressionAttributeNames = NamesIn(change + condition),
                ExpressionAttributeValues = values,
            },
        };

    /// <summary>Prepares the removal of an item, which can stop a transaction unless the item is as expected.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="condition">A DynamoDB condition, or null to remove whatever is there.</param>
    /// <param name="values">The condition's values, or null when it has none.</param>
    /// <returns>One step of a transaction.</returns>
    public TransactWriteItem Delete(
        Dictionary<string, AttributeValue> key, string? condition = null, Dictionary<string, AttributeValue>? values = null) => new()
        {
            Delete = new Delete
            {
                TableName = _table,
                Key = key,
                ConditionExpression = condition,
                ExpressionAttributeValues = values,
            },
        };

    /// <summary>Saves an item in place of any earlier one.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="values">Everything but the key.</param>
    /// <param name="cancellationToken">Stops waiting. The item may still have been saved.</param>
    /// <returns>A task that completes once every later read finds it.</returns>
    public Task SaveAsync(
        Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values, CancellationToken cancellationToken) =>
        database.PutItemAsync(new PutItemRequest { TableName = _table, Item = Merge(key, values) }, cancellationToken);

    /// <summary>Removes an item, whether it exists or not.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="cancellationToken">Stops waiting. The item may still have been removed.</param>
    /// <returns>A task that completes once no later read finds it.</returns>
    public Task DeleteAsync(Dictionary<string, AttributeValue> key, CancellationToken cancellationToken) =>
        database.DeleteItemAsync(new DeleteItemRequest { TableName = _table, Key = key }, cancellationToken);

    /// <summary>Saves an item, unless there is one that holds another text.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="values">Everything but the key.</param>
    /// <param name="name">The text's name.</param>
    /// <param name="text">What an earlier item may hold.</param>
    /// <param name="cancellationToken">Stops waiting. The item may still have been saved.</param>
    /// <returns>False when nothing was saved because of the earlier item.</returns>
    public async Task<bool> SaveWhereAsync(
        Dictionary<string, AttributeValue> key,
        Dictionary<string, AttributeValue> values,
        string name,
        string text,
        CancellationToken cancellationToken)
    {
        try
        {
            await database.PutItemAsync(
                new PutItemRequest
                {
                    TableName = _table,
                    Item = Merge(key, values),
                    ConditionExpression = $"attribute_not_exists({TableKeys.Partition}) OR #name = :text",
                    ExpressionAttributeNames = new() { ["#name"] = name },
                    ExpressionAttributeValues = new() { [":text"] = new(text) },
                },
                cancellationToken);
            return true;
        }
        catch (ConditionalCheckFailedException)
        {
            return false;
        }
    }

    /// <summary>Removes an item if it holds a text. Otherwise nothing happens.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="name">The text's name.</param>
    /// <param name="text">What the item has to hold.</param>
    /// <param name="cancellationToken">Stops waiting. The item may still have been removed.</param>
    /// <returns>A task that completes once no later read finds such an item.</returns>
    public async Task DeleteWhereAsync(
        Dictionary<string, AttributeValue> key, string name, string text, CancellationToken cancellationToken)
    {
        try
        {
            await database.DeleteItemAsync(
                new DeleteItemRequest
                {
                    TableName = _table,
                    Key = key,
                    ConditionExpression = "#name = :text",
                    ExpressionAttributeNames = new() { ["#name"] = name },
                    ExpressionAttributeValues = new() { [":text"] = new(text) },
                },
                cancellationToken);
        }
        catch (ConditionalCheckFailedException)
        {
            // There is no item, or it holds something else.
        }
    }

    /// <summary>Changes or removes one text. The item's other values stay, and a missing item is created.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="name">The text's name.</param>
    /// <param name="text">The text, or null to remove it.</param>
    /// <param name="cancellationToken">Stops waiting. The change may still have been saved.</param>
    /// <returns>A task that completes once every later read finds the change.</returns>
    public Task SetTextAsync(
        Dictionary<string, AttributeValue> key, string name, string? text, CancellationToken cancellationToken) =>
        database.UpdateItemAsync(
            new UpdateItemRequest
            {
                TableName = _table,
                Key = key,
                UpdateExpression = text is null ? "REMOVE #name" : "SET #name = :text",
                ExpressionAttributeNames = new() { ["#name"] = name },
                ExpressionAttributeValues = text is null ? null : new() { [":text"] = new(text) },
            },
            cancellationToken);

    /// <summary>Reads every item of a partition whose sort key starts with a text.</summary>
    /// <param name="partition">The partition.</param>
    /// <param name="sortPrefix">The start of the sort keys.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The items, including changes that finished just before.</returns>
    public async Task<List<Dictionary<string, AttributeValue>>> QueryAsync(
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

    /// <summary>Reads items by key.</summary>
    /// <param name="keys">Different keys, as many as needed.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The items that exist, in any order.</returns>
    public async Task<List<Dictionary<string, AttributeValue>>> ReadAllAsync(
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

    // DynamoDB refuses a name that the expression doesn't use.
    private static Dictionary<string, string>? NamesIn(string expression)
    {
        var names = ReservedNames.Where(name => expression.Contains($"#{name}", StringComparison.Ordinal)).ToDictionary(name => $"#{name}");
        return names.Count == 0 ? null : names;
    }

    private static Dictionary<string, AttributeValue> Merge(
        Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values)
    {
        foreach (var (name, value) in key)
        {
            values[name] = value;
        }

        return values;
    }
}
