using System.Globalization;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Partners;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Shortcuts;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Development;

/// <summary>Starts the local database before the first request, and adds the table, the demo friends' groups and their friendships, partners and pictures to a new one.</summary>
/// <param name="services">Supplies the database client, which can't be created before the database runs.</param>
/// <param name="database">The database to start.</param>
/// <param name="people">Who belongs to the demo groups, and who is friends with whom.</param>
/// <param name="table">Names the table.</param>
internal sealed class LocalSetup(
    IServiceProvider services, LocalDatabase database, TestPeople people, IOptions<TableOptions> table) : IHostedService
{
    private const int ItemsPerTransaction = 100; // DynamoDB's limit.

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

        foreach (var set in people.Sets)
        {
            await AddAsync(client, set, cancellationToken);
        }
    }

    /// <summary>Deletes everything that the people of one demo file have, and adds what they had at first.</summary>
    /// <remarks>A group that somebody else joined disappears for them too. Nobody outside the file loses anything else.</remarks>
    /// <param name="accountId">Anybody in that file.</param>
    /// <returns>True once it is done, or false when no demo file has this person.</returns>
    public async Task<bool> ResetAsync(string accountId)
    {
        if (people.Sets.SingleOrDefault(set => set.People.Any(person => person.AccountId == accountId)) is not { } found)
        {
            return false;
        }

        // The markers go first. If the server stops halfway, its next start adds everything again.
        var client = services.GetRequiredService<IAmazonDynamoDB>();
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var keys = new HashSet<(string Partition, string Sort)> { Marker(found), CouplesMarker(found) };
        foreach (var partition in found.People.Select(person => TableKeys.AccountPartition(person.AccountId)))
        {
            foreach (var sort in await ReadSortKeysAsync(client, partition))
            {
                keys.Add((partition, sort));
                if (sort.StartsWith(TableKeys.GroupPrefix, StringComparison.Ordinal))
                {
                    groups.Add(sort);
                }
                else if (sort.StartsWith(TableKeys.FriendPrefix, StringComparison.Ordinal))
                {
                    var friend = TableKeys.AccountPartition(sort[TableKeys.FriendPrefix.Length..]);
                    keys.Add((friend, TableKeys.FriendPrefix + partition[TableKeys.AccountPartition(string.Empty).Length..]));
                }
                else if (sort.StartsWith(TableKeys.SentPrefix, StringComparison.Ordinal)
                    || sort.StartsWith(TableKeys.ReceivedPrefix, StringComparison.Ordinal))
                {
                    // An item elsewhere that points to it does no harm, because every read starts at the invitation.
                    var invitation = TableKeys.Invitation(Guid.ParseExact(sort[(sort.IndexOf('#', StringComparison.Ordinal) + 1)..], "N"));
                    keys.Add((invitation[TableKeys.Partition].S, invitation[TableKeys.Sort].S));
                }
            }
        }

        // Everybody may have left one of the first groups, and then nobody's list leads to it.
        groups.UnionWith(found.Groups.Select(group => TableKeys.GroupPartition(group.GroupId)));
        foreach (var group in groups)
        {
            foreach (var sort in await ReadSortKeysAsync(client, group))
            {
                keys.Add((group, sort));
                if (sort.StartsWith(TableKeys.MemberPrefix, StringComparison.Ordinal))
                {
                    keys.Add((TableKeys.AccountPartition(sort[TableKeys.MemberPrefix.Length..]), group));
                }
            }
        }

        foreach (var batch in keys.Chunk(ItemsPerTransaction))
        {
            await client.TransactWriteItemsAsync(new TransactWriteItemsRequest
            {
                TransactItems = [.. batch.Select(key => new TransactWriteItem { Delete = new() { TableName = table.Value.Name, Key = Key(key) } })],
            });
        }

        await AddAsync(client, found, CancellationToken.None);
        return true;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        database.Dispose();
        return Task.CompletedTask;
    }

    // The first file's marker has no profile, because databases from before the second file have it like that.
    private static (string Partition, string Sort) Marker(TestSet set) =>
        ("DEMO", set.Profile == "synthetic-ci" ? "FRIENDSHIPS" : $"FRIENDSHIPS#{set.Profile}");

    // A marker of its own, because databases from before the couples have only the other one.
    private static (string Partition, string Sort) CouplesMarker(TestSet set) => ("DEMO", $"COUPLES#{set.Profile}");

    private async Task AddAsync(IAmazonDynamoDB client, TestSet set, CancellationToken cancellationToken)
    {
        foreach (var group in set.Groups)
        {
            await AddAsync(client, set.Profile, group, cancellationToken);
        }

        await AddFriendshipsAsync(client, set, cancellationToken);
        await AddCouplesAsync(client, set, cancellationToken);
        await SavePicturesAsync(client, set, cancellationToken);
    }

    // Nobody can change a picture yet, so each start writes the demo file's pictures, also over those of an older file.
    private async Task SavePicturesAsync(IAmazonDynamoDB client, TestSet set, CancellationToken cancellationToken)
    {
        foreach (var (person, picture) in set.Pictures)
        {
            var item = TableKeys.Profile(person);
            item["picture"] = new(picture);
            await client.PutItemAsync(new PutItemRequest { TableName = table.Value.Name, Item = item }, cancellationToken);
        }
    }

    // The marker stays when a friendship ends, so that a restart doesn't bring the friendship back. It is written last, so
    // an interrupted start is repeated in full.
    private async Task AddFriendshipsAsync(IAmazonDynamoDB client, TestSet set, CancellationToken cancellationToken)
    {
        var marker = Key(Marker(set));
        var found = await client.GetItemAsync(
            new GetItemRequest { TableName = table.Value.Name, Key = marker, ConsistentRead = true }, cancellationToken);
        if (found.Item is { Count: > 0 })
        {
            return;
        }

        var items = new List<TransactWriteItem>();
        foreach (var (first, second) in set.Friendships)
        {
            var id = TestPeople.StableId(set.Profile, $"{first}/{second}").ToString();
            items.Add(Put(TableKeys.Friend(first, second), Side(id, second)));
            items.Add(Put(TableKeys.Friend(second, first), Side(id, first)));
        }

        foreach (var person in set.OptedOut.Union(set.PrivateLists).Union(set.ShortcutChoices.Keys))
        {
            var settings = new Dictionary<string, AttributeValue>();
            if (set.OptedOut.Contains(person))
            {
                settings["isListed"] = new() { BOOL = false };
            }

            if (set.PrivateLists.Contains(person))
            {
                settings["sharesList"] = new() { BOOL = false };
            }

            if (set.ShortcutChoices.TryGetValue(person, out var choice))
            {
                settings["shortcut"] = new(choice.ToString());
            }

            items.Add(Put(TableKeys.Settings(person), settings));
        }

        items.Add(Put(marker, []));
        foreach (var batch in items.Chunk(ItemsPerTransaction))
        {
            await client.TransactWriteItemsAsync(new TransactWriteItemsRequest { TransactItems = [.. batch] }, cancellationToken);
        }

        Dictionary<string, AttributeValue> Side(string id, string other) => new()
        {
            ["personId"] = new(id),
            ["accountId"] = new(other),
            ["displayName"] = new(people.People[other].DisplayName),
            ["createdAt"] = LongAgo(),
        };
    }

    // Everything in one transaction with the marker, so a couple that ended stays ended after a restart.
    private async Task AddCouplesAsync(IAmazonDynamoDB client, TestSet set, CancellationToken cancellationToken)
    {
        var items = new List<TransactWriteItem> { PutNew(Key(CouplesMarker(set)), []) };
        foreach (var (first, second) in set.Couples)
        {
            items.Add(Choice(first, second));
            items.Add(Choice(second, first));
        }

        // The 12 friends' file is a fixed example without couples. They get one couple in different lists, so that the order
        // follows the viewer, and one question that waits for Taylor.
        if (set.Profile == "synthetic-ci")
        {
            const string Blake = "u06", Dee = "u05", Jules = "u11", Taylor = "u07";
            items.Add(Choice(Blake, Dee));
            items.Add(Choice(Dee, Blake));
            items.Add(Choice(Jules, Taylor));
            items.Add(PutNew(TableKeys.Settings(Blake), new() { ["shortcut"] = new(nameof(ShortcutChoice.Guys)) }));
            items.Add(PutNew(TableKeys.Settings(Dee), new() { ["shortcut"] = new(nameof(ShortcutChoice.Girls)) }));
        }

        await AddNewAsync(client, items, cancellationToken);

        TransactWriteItem Choice(string from, string to) => PutNew(TableKeys.Partner(from), new()
        {
            [Couples.Chosen] = new(to),
            ["displayName"] = new(people.People[to].DisplayName),
            ["chosenAt"] = LongAgo(),
        });
    }

    // A group that is already there stays as it is, with any later change to its members.
    private async Task AddAsync(IAmazonDynamoDB client, string profile, TestGroup group, CancellationToken cancellationToken)
    {
        var joined = LongAgo();
        var items = new List<TransactWriteItem>
        {
            PutNew(TableKeys.Group(group.GroupId), new()
            {
                ["name"] = new(group.Name), ["ownerId"] = new(group.OwnerId), ["createdAt"] = joined,
            }),
        };
        foreach (var member in group.MemberIds)
        {
            items.Add(Put(TableKeys.Member(group.GroupId, member), new()
            {
                ["accountId"] = new(member),
                ["membershipId"] = new(TestPeople.StableId(profile, $"{group.GroupId}/{member}").ToString()),
                ["displayName"] = new(people.People[member].DisplayName),
                ["role"] = new(member == group.OwnerId ? nameof(GroupRole.Owner) : nameof(GroupRole.Member)),
                ["status"] = new("active"),
                ["joinedAt"] = joined,
            }));
            items.Add(Put(TableKeys.AccountGroup(member, group.GroupId), new() { ["groupId"] = new(group.GroupId.ToString()) }));
        }

        await AddNewAsync(client, items, cancellationToken);
        await AddPolicyAsync(client, group, cancellationToken);
    }

    // A database from before invitations has the group without this choice. One that the owner made since stays.
    private async Task AddPolicyAsync(IAmazonDynamoDB client, TestGroup group, CancellationToken cancellationToken)
    {
        try
        {
            await client.UpdateItemAsync(
                new UpdateItemRequest
                {
                    TableName = table.Value.Name,
                    Key = TableKeys.Group(group.GroupId),
                    UpdateExpression = $"SET {GroupInviteRules.Policy} = :policy",
                    ConditionExpression = $"attribute_exists({TableKeys.Partition}) AND attribute_not_exists({GroupInviteRules.Policy})",
                    ExpressionAttributeValues = new() { [":policy"] = new(group.AppInvites.ToString()) },
                },
                cancellationToken);
        }
        catch (ConditionalCheckFailedException)
        {
            // There is a choice already, or the group is gone.
        }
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

    private static Dictionary<string, AttributeValue> Key((string Partition, string Sort) key) =>
        new() { [TableKeys.Partition] = new(key.Partition), [TableKeys.Sort] = new(key.Sort) };

    private async Task<List<string>> ReadSortKeysAsync(IAmazonDynamoDB client, string partition)
    {
        var found = new List<string>();
        Dictionary<string, AttributeValue>? next = null;
        do
        {
            var page = await client.QueryAsync(new QueryRequest
            {
                TableName = table.Value.Name,
                KeyConditionExpression = $"{TableKeys.Partition} = :partition",
                ExpressionAttributeValues = new() { [":partition"] = new(partition) },
                ProjectionExpression = TableKeys.Sort,
                ConsistentRead = true,
                ExclusiveStartKey = next,
            });
            found.AddRange((page.Items ?? []).Select(item => item[TableKeys.Sort].S));
            next = page.LastEvaluatedKey;
        }
        while (next is { Count: > 0 });
        return found;
    }

    private TransactWriteItem Put(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values)
    {
        foreach (var (name, value) in key)
        {
            values[name] = value;
        }

        return new() { Put = new() { TableName = table.Value.Name, Item = values } };
    }

    private TransactWriteItem PutNew(Dictionary<string, AttributeValue> key, Dictionary<string, AttributeValue> values)
    {
        var item = Put(key, values);
        item.Put.ConditionExpression = $"attribute_not_exists({TableKeys.Partition})";
        return item;
    }
}
