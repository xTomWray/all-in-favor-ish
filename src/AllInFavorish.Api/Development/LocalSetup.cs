using System.Globalization;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Development;

/// <summary>Starts the local database before the first request, and adds the table and the demo friends' groups to a new one.</summary>
/// <param name="services">Supplies the database client, which can't be created before the database runs.</param>
/// <param name="database">The database to start.</param>
/// <param name="people">Who belongs to the demo groups.</param>
/// <param name="table">Names the table.</param>
internal sealed class LocalSetup(
    IServiceProvider services, LocalDatabase database, TestPeople people, IOptions<TableOptions> table) : IHostedService
{
    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await database.StartAsync(cancellationToken);
        var client = services.GetRequiredService<IAmazonDynamoDB>();
        var tables = await client.ListTablesAsync(cancellationToken);
        if (tables.TableNames?.Contains(table.Value.Name) != true)
        {
            await client.CreateTableAsync(
                new CreateTableRequest
                {
                    TableName = table.Value.Name,
                    AttributeDefinitions =
                        [new(TableKeys.Partition, ScalarAttributeType.S), new(TableKeys.Sort, ScalarAttributeType.S)],
                    KeySchema = [new(TableKeys.Partition, KeyType.HASH), new(TableKeys.Sort, KeyType.RANGE)],
                    BillingMode = BillingMode.PAY_PER_REQUEST,
                },
                cancellationToken);
        }

        foreach (var group in people.Groups)
        {
            await AddAsync(client, group, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        database.Dispose();
        return Task.CompletedTask;
    }

    // A group that is already there stays as it is, with any later change to its members.
    private async Task AddAsync(IAmazonDynamoDB client, TestGroup group, CancellationToken cancellationToken)
    {
        var joined = new AttributeValue(DateTimeOffset.UnixEpoch.ToString("O", CultureInfo.InvariantCulture));
        var items = new List<TransactWriteItem>
        {
            Put(TableKeys.Group(group.GroupId), new()
            {
                ["name"] = new(group.Name), ["ownerId"] = new(group.OwnerId), ["createdAt"] = joined,
            }),
        };
        foreach (var member in group.MemberIds)
        {
            items.Add(Put(TableKeys.Member(group.GroupId, member), new()
            {
                ["accountId"] = new(member),
                ["membershipId"] = new(TestPeople.StableId($"{group.GroupId}/{member}").ToString()),
                ["displayName"] = new(people.People[member].DisplayName),
                ["role"] = new(member == group.OwnerId ? nameof(GroupRole.Owner) : nameof(GroupRole.Member)),
                ["status"] = new("active"),
                ["joinedAt"] = joined,
            }));
            items.Add(Put(TableKeys.AccountGroup(member, group.GroupId), new() { ["groupId"] = new(group.GroupId.ToString()) }));
        }

        try
        {
            await client.TransactWriteItemsAsync(new TransactWriteItemsRequest { TransactItems = items }, cancellationToken);
        }
        catch (TransactionCanceledException error) when (error.CancellationReasons.Any(reason => reason.Code == "ConditionalCheckFailed"))
        {
            // The group is already there.
        }

        TransactWriteItem Put(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values)
        {
            foreach (var (name, value) in key)
            {
                values[name] = value;
            }

            return new()
            {
                Put = new()
                {
                    TableName = table.Value.Name,
                    Item = values,
                    ConditionExpression = $"attribute_not_exists({TableKeys.Partition})",
                },
            };
        }
    }
}
