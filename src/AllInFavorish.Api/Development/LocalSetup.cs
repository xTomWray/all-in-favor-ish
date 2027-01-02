using System.Globalization;
using AllInFavorish.Api.Partners;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Shortcuts;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Development;

/// <summary>Starts the local database before the first request, and adds the table, the demo friends' groups and their friendships and partners to a new one.</summary>
/// <param name="services">Supplies the database client, which can't be created before the database runs.</param>
/// <param name="database">The database to start.</param>
/// <param name="people">Who belongs to the demo groups, and who is friends with whom.</param>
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

        await AddFriendshipsAsync(client, cancellationToken);
        await AddCouplesAsync(client, cancellationToken);
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        database.Dispose();
        return Task.CompletedTask;
    }

    // The marker stays when a friendship ends, so that a restart doesn't bring the friendship back.
    private async Task AddFriendshipsAsync(IAmazonDynamoDB client, CancellationToken cancellationToken)
    {
        var items = new List<TransactWriteItem> { Put(new() { [TableKeys.Partition] = new("DEMO"), [TableKeys.Sort] = new("FRIENDSHIPS") }, []) };
        foreach (var (first, second) in people.Friendships)
        {
            var id = TestPeople.StableId($"{first}/{second}").ToString();
            items.Add(Put(TableKeys.Friend(first, second), Side(id, second)));
            items.Add(Put(TableKeys.Friend(second, first), Side(id, first)));
        }

        items.AddRange(people.OptedOut.Select(person =>
            Put(TableKeys.Settings(person), new() { ["isListed"] = new() { BOOL = false } })));
        await AddNewAsync(client, items, cancellationToken);

        Dictionary<string, AttributeValue> Side(string id, string other) => new()
        {
            ["personId"] = new(id),
            ["accountId"] = new(other),
            ["displayName"] = new(people.People[other].DisplayName),
            ["createdAt"] = LongAgo(),
        };
    }

    // One couple to look at, in different lists so that the order follows the viewer, and one question that waits for Taylor.
    private async Task AddCouplesAsync(IAmazonDynamoDB client, CancellationToken cancellationToken)
    {
        const string Blake = "u06", Dee = "u05", Jules = "u11", Taylor = "u07";
        var choices = new[] { (From: Blake, To: Dee), (From: Dee, To: Blake), (From: Jules, To: Taylor) };
        List<TransactWriteItem> items =
        [
            Put(new() { [TableKeys.Partition] = new("DEMO"), [TableKeys.Sort] = new("COUPLES") }, []),
            Put(TableKeys.Settings(Blake), new() { ["shortcut"] = new(nameof(ShortcutChoice.Guys)) }),
            Put(TableKeys.Settings(Dee), new() { ["shortcut"] = new(nameof(ShortcutChoice.Girls)) }),
            .. choices.Select(choice => Put(TableKeys.Partner(choice.From), new()
            {
                [Couples.Chosen] = new(choice.To),
                ["displayName"] = new(people.People[choice.To].DisplayName),
                ["chosenAt"] = LongAgo(),
            })),
        ];
        await AddNewAsync(client, items, cancellationToken);
    }

    // A group that is already there stays as it is, with any later change to its members.
    private async Task AddAsync(IAmazonDynamoDB client, TestGroup group, CancellationToken cancellationToken)
    {
        var joined = LongAgo();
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

        await AddNewAsync(client, items, cancellationToken);
    }

    private static AttributeValue LongAgo() => new(DateTimeOffset.UnixEpoch.ToString("O", CultureInfo.InvariantCulture));

    private static async Task AddNewAsync(IAmazonDynamoDB client, List<TransactWriteItem> items, CancellationToken cancellationToken)
    {
        try
        {
            await client.TransactWriteItemsAsync(new TransactWriteItemsRequest { TransactItems = items }, cancellationToken);
        }
        catch (TransactionCanceledException error) when (error.CancellationReasons.Any(reason => reason.Code == "ConditionalCheckFailed"))
        {
            // An earlier start added them.
        }
    }

    private TransactWriteItem Put(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values)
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
