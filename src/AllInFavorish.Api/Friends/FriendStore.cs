using System.Globalization;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Partners;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Friends;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Friends;

/// <summary>Keeps friendships, blocks and the opt-out in DynamoDB. It never reads groups, and groups never read it.</summary>
/// <param name="database">The DynamoDB client.</param>
/// <param name="table">Reads the table and prepares writes to it.</param>
/// <param name="couples">Separates two partners when one blocks the other.</param>
/// <param name="timeProvider">Supplies the time of each change.</param>
internal sealed class FriendStore(IAmazonDynamoDB database, Table table, Couples couples, TimeProvider timeProvider)
{
    private const string IsListed = "isListed";
    private const string SharesList = "sharesList";
    private const string Picture = "picture";
    private const int Attempts = 5;

    /// <summary>Connects two people without an invitation, which only a test may do.</summary>
    /// <remarks>
    /// No route leads here, so a phone can't make a friend without an invitation. An accepted invitation uses
    /// <see cref="PrepareConnectionAsync"/>, because the friendship and the group must be saved together.
    /// </remarks>
    /// <param name="sender">Who sent the invitation.</param>
    /// <param name="recipient">Who accepted it.</param>
    /// <param name="cancellationToken">Stops waiting. They may still have been connected.</param>
    /// <returns>Their friendship, which a retry doesn't replace, or that a block prevents it.</returns>
    public async Task<ConnectResult> ConnectAsync(Caller sender, Caller recipient, CancellationToken cancellationToken)
    {
        if (sender.AccountId == recipient.AccountId)
        {
            throw new ArgumentException("A friendship needs two different people.", nameof(recipient));
        }

        var friendKey = TableKeys.Friend(sender.AccountId, recipient.AccountId);
        for (var attempt = 1; ; attempt++)
        {
            var friendshipId = Guid.NewGuid();
            try
            {
                await WriteAsync(ConnectionSteps(sender, recipient, friendshipId), cancellationToken);
                return new ConnectResult.Friends(friendshipId);
            }
            catch (TransactionCanceledException)
            {
                var found = await table.ReadAllAsync(
                    [
                        friendKey,
                        TableKeys.Block(sender.AccountId, recipient.AccountId),
                        TableKeys.Block(recipient.AccountId, sender.AccountId),
                    ],
                    cancellationToken);
                if (Table.Find(found, friendKey) is { } friendship)
                {
                    return new ConnectResult.Friends(ReadId(friendship));
                }

                if (found.Count > 0)
                {
                    return new ConnectResult.Blocked();
                }

                // Two requests that run at the same moment can cancel each other.
                if (attempt == Attempts)
                {
                    throw;
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), timeProvider, cancellationToken);
        }
    }

    /// <summary>Prepares the friendship that an accepted invitation makes. Only the invitations may call this.</summary>
    /// <param name="sender">Who sent the invitation.</param>
    /// <param name="recipient">Who accepted it.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>
    /// Steps for the transaction that accepts the invitation. An existing friendship stays as it is. Null when one of the two
    /// blocked the other.
    /// </returns>
    public async Task<List<TransactWriteItem>?> PrepareConnectionAsync(
        Caller sender, Caller recipient, CancellationToken cancellationToken)
    {
        if (await HasBlockAsync(sender.AccountId, recipient.AccountId, cancellationToken))
        {
            return null;
        }

        var friendKey = TableKeys.Friend(sender.AccountId, recipient.AccountId);
        return Table.Find(await table.ReadAllAsync([friendKey], cancellationToken), friendKey) is null
            ? ConnectionSteps(sender, recipient, Guid.NewGuid())
            : [table.Require(friendKey, $"attribute_exists({TableKeys.Partition})"), .. NoBlockSteps(sender.AccountId, recipient.AccountId)];
    }

    /// <summary>Reads whether one of two people blocked the other.</summary>
    /// <param name="accountId">One person.</param>
    /// <param name="otherId">The other person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>True when there is a block in either direction.</returns>
    public async Task<bool> HasBlockAsync(string accountId, string otherId, CancellationToken cancellationToken) =>
        (await table.ReadAllAsync([TableKeys.Block(accountId, otherId), TableKeys.Block(otherId, accountId)], cancellationToken)).Count > 0;

    /// <summary>Prepares checks that stop a transaction when one of two people blocked the other.</summary>
    /// <param name="accountId">One person.</param>
    /// <param name="otherId">The other person.</param>
    /// <returns>Steps of a transaction.</returns>
    public IReadOnlyList<TransactWriteItem> NoBlockSteps(string accountId, string otherId) =>
        [table.RequireAbsent(TableKeys.Block(accountId, otherId)), table.RequireAbsent(TableKeys.Block(otherId, accountId))];

    /// <summary>Finds the account behind a friend, or behind somebody in a friend's list whom the caller may see now.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="friendshipId">The caller's friendship with the friend.</param>
    /// <param name="personId">The person in that friend's list, or null for the friend.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The person, whose account no answer may contain, or null when the caller may not see them.</returns>
    public async Task<Caller?> FindAccountAsync(Caller caller, Guid friendshipId, Guid? personId, CancellationToken cancellationToken)
    {
        var person = personId is { } id
            ? FindById((await ReadVisibleAsync(caller, friendshipId, cancellationToken))?.People ?? [], id)
            : FindById(await QueryFriendsAsync(caller.AccountId, cancellationToken), friendshipId);
        return person is null ? null : new Caller(ReadAccount(person), ReadName(person));
    }

    /// <summary>Lists the caller's friends. An opt-out doesn't hide anybody from a direct friend.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The friends by name.</returns>
    public async Task<IReadOnlyList<FriendSummary>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        var friends = await QueryFriendsAsync(caller.AccountId, cancellationToken);
        var pictures = await ReadPicturesAsync(friends, cancellationToken);
        return NameText.Sort(
            friends.Select(item => new FriendSummary(ReadId(item), ReadName(item), pictures.GetValueOrDefault(ReadAccount(item)))),
            friend => friend.DisplayName,
            friend => friend.FriendshipId);
    }

    /// <summary>Finds one of the caller's friends.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="friendshipId">The friendship.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The friend, or null when the caller doesn't have this friendship.</returns>
    public async Task<Friendship?> FindAsync(Caller caller, Guid friendshipId, CancellationToken cancellationToken)
    {
        if (await ReadVisibleAsync(caller, friendshipId, cancellationToken) is not { } visible)
        {
            return null;
        }

        var account = ReadAccount(visible.Friendship);
        var pictures = await ReadPicturesAsync([visible.Friendship], cancellationToken);
        return new Friendship(
            account,
            new FriendSummary(friendshipId, ReadName(visible.Friendship), pictures.GetValueOrDefault(account)),
            visible.IsShared ? visible.People.Count : null);
    }

    /// <summary>Ends a friendship for both people. Groups stay as they are.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="friendshipId">The friendship. Nothing happens when the caller doesn't have it.</param>
    /// <param name="cancellationToken">Stops waiting. The friendship may still have ended.</param>
    /// <returns>A task that completes once neither person has it.</returns>
    public Task RemoveAsync(Caller caller, Guid friendshipId, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            if (FindById(await QueryFriendsAsync(caller.AccountId, cancellationToken), friendshipId) is { } friendship)
            {
                // The condition keeps a friendship that the two started again after this read.
                await WriteAsync(
                    [
                        DeleteFriendship(caller.AccountId, ReadAccount(friendship), friendshipId),
                        DeleteFriendship(ReadAccount(friendship), caller.AccountId, friendshipId),
                    ],
                    cancellationToken);
            }

            return true;
        },
        cancellationToken);

    /// <summary>Lists whom a direct friend knows, without the caller and everybody whom the caller may not see.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="friendshipId">The caller's friendship with that friend.</param>
    /// <param name="search">A part of a display name, or an empty text for everybody.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The people by name, or null when the caller doesn't have this friendship.</returns>
    public async Task<FriendsOfFriend?> BrowseAsync(
        Caller caller, Guid friendshipId, string search, CancellationToken cancellationToken)
    {
        if (await ReadVisibleAsync(caller, friendshipId, cancellationToken) is not { } visible)
        {
            return null;
        }

        var people = visible.People;
        if (!string.IsNullOrWhiteSpace(search))
        {
            // A search without a letter or digit, such as "?", finds nobody.
            var wanted = NameText.Simplify(search);
            people = [.. people.Where(item =>
                wanted.Length > 0 && NameText.Simplify(ReadName(item)).Contains(wanted, StringComparison.Ordinal))];
        }

        // Only now, so that nothing about a hidden person is read.
        var pictures = await ReadPicturesAsync(people, cancellationToken);
        return new FriendsOfFriend(
            NameText.Sort(people.Select(item => Listed(item, pictures)), person => person.DisplayName, person => person.PersonId),
            visible.IsShared);
    }

    /// <summary>Checks a choice from a friend's list again, because the list on a phone can be old.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="friendshipId">The caller's friendship with the friend whose list it was.</param>
    /// <param name="personId">The chosen person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The person, or null when the caller may not see them now. The reason stays secret.</returns>
    public async Task<ListedPerson?> SelectAsync(Caller caller, Guid friendshipId, Guid personId, CancellationToken cancellationToken) =>
        FindById((await ReadVisibleAsync(caller, friendshipId, cancellationToken))?.People ?? [], personId) is { } item
            ? Listed(item, await ReadPicturesAsync([item], cancellationToken))
            : null;

    /// <summary>Blocks a friend, or somebody in a friend's list. This ends a friendship and a couple, and prevents a new friendship.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="personId">The friendship, or the person in the friend's list.</param>
    /// <param name="throughFriendshipId">The friend in whose list the person was found, or null for a friend.</param>
    /// <param name="cancellationToken">Stops waiting. The person may still have been blocked.</param>
    /// <returns>True once the person is blocked, also by an earlier attempt. False when the caller can't see such a person.</returns>
    public Task<bool> BlockAsync(Caller caller, Guid personId, Guid? throughFriendshipId, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            var visible = throughFriendshipId is { } through
                ? (await ReadVisibleAsync(caller, through, cancellationToken))?.People ?? []
                : await QueryFriendsAsync(caller.AccountId, cancellationToken);
            if (FindById(visible, personId) is not { } person)
            {
                return FindById(await QueryBlocksAsync(caller, cancellationToken), personId) is not null;
            }

            var other = ReadAccount(person);

            // Before the block, because a retry stops early once the block is there.
            await couples.SeparateAsync(caller.AccountId, other, cancellationToken);
            await WriteAsync(
                [
                    table.Put(TableKeys.Block(caller.AccountId, other), Person(personId, other, ReadName(person))),
                    table.Delete(TableKeys.Friend(caller.AccountId, other)),
                    table.Delete(TableKeys.Friend(other, caller.AccountId)),
                ],
                cancellationToken);
            return true;
        },
        cancellationToken);

    /// <summary>Lists whom the caller blocked.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The people by name.</returns>
    public async Task<IReadOnlyList<BlockedPerson>> ListBlocksAsync(Caller caller, CancellationToken cancellationToken) =>
        NameText.Sort(
            (await QueryBlocksAsync(caller, cancellationToken)).Select(item => new BlockedPerson(ReadId(item), ReadName(item))),
            person => person.DisplayName,
            person => person.PersonId);

    /// <summary>Lifts a block. It doesn't bring a friendship back.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="personId">The identifier that the block was made with. Nothing happens when there is no such block.</param>
    /// <param name="cancellationToken">Stops waiting. The block may still have been lifted.</param>
    /// <returns>A task that completes once the block is gone.</returns>
    public Task UnblockAsync(Caller caller, Guid personId, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            if (FindById(await QueryBlocksAsync(caller, cancellationToken), personId) is { } block)
            {
                await WriteAsync([table.Delete(TableKeys.Block(caller.AccountId, ReadAccount(block)))], cancellationToken);
            }

            return true;
        },
        cancellationToken);

    /// <summary>Reads who can see the caller and their friends list.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The choices, or the defaults.</returns>
    public async Task<FriendSettings> ReadSettingsAsync(Caller caller, CancellationToken cancellationToken)
    {
        var key = TableKeys.Settings(caller.AccountId);
        var saved = Table.Find(await table.ReadAllAsync([key], cancellationToken), key);
        return new FriendSettings(!HasTurnedOff(saved, IsListed), !HasTurnedOff(saved, SharesList));
    }

    /// <summary>Saves who can see the caller and their friends list.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="settings">Both choices.</param>
    /// <param name="cancellationToken">Stops waiting. The choices may still have been saved.</param>
    /// <returns>A task that completes once every later read follows the choices.</returns>
    public Task SaveSettingsAsync(Caller caller, FriendSettings settings, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            await WriteAsync(
                [
                    table.SetFlags(
                        TableKeys.Settings(caller.AccountId),
                        (IsListed, settings.ShowInFriendsLists),
                        (SharesList, settings.ShareFriendsList)),
                ],
                cancellationToken);
            return true;
        },
        cancellationToken);

    private static Guid ReadId(Dictionary<string, AttributeValue> person) => Guid.Parse(person["personId"].S, CultureInfo.InvariantCulture);

    private static string ReadName(Dictionary<string, AttributeValue> person) => person["displayName"].S;

    private static string ReadAccount(Dictionary<string, AttributeValue> person) => person["accountId"].S;

    private static ListedPerson Listed(Dictionary<string, AttributeValue> person, Dictionary<string, string> pictures) =>
        new(ReadId(person), ReadName(person), pictures.GetValueOrDefault(ReadAccount(person)));

    private static bool HasTurnedOff(Dictionary<string, AttributeValue>? settings, string choice) =>
        settings?.GetValueOrDefault(choice) is { BOOL: false };

    private static Dictionary<string, AttributeValue>? FindById(IReadOnlyList<Dictionary<string, AttributeValue>> people, Guid personId) =>
        people.FirstOrDefault(person => ReadId(person) == personId);

    private List<TransactWriteItem> ConnectionSteps(Caller sender, Caller recipient, Guid friendshipId) =>
    [
        table.PutNew(
            TableKeys.Friend(sender.AccountId, recipient.AccountId), Person(friendshipId, recipient.AccountId, recipient.DisplayName)),
        table.PutNew(
            TableKeys.Friend(recipient.AccountId, sender.AccountId), Person(friendshipId, sender.AccountId, sender.DisplayName)),
        .. NoBlockSteps(sender.AccountId, recipient.AccountId),
    ];

    private TransactWriteItem DeleteFriendship(string accountId, string otherId, Guid friendshipId)
    {
        var step = table.Delete(TableKeys.Friend(accountId, otherId));
        step.Delete.ConditionExpression = "personId = :id";
        step.Delete.ExpressionAttributeValues = new() { [":id"] = new(friendshipId.ToString()) };
        return step;
    }

    private Dictionary<string, AttributeValue> Person(Guid personId, string accountId, string displayName) => new()
    {
        ["personId"] = new(personId.ToString()),
        ["accountId"] = new(accountId),
        ["displayName"] = new(displayName),
        ["createdAt"] = new(timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)),
    };

    private Task<List<Dictionary<string, AttributeValue>>> QueryFriendsAsync(string accountId, CancellationToken cancellationToken) =>
        table.QueryAsync(TableKeys.AccountPartition(accountId), TableKeys.FriendPrefix, cancellationToken);

    private Task<List<Dictionary<string, AttributeValue>>> QueryBlocksAsync(Caller caller, CancellationToken cancellationToken) =>
        table.QueryAsync(TableKeys.AccountPartition(caller.AccountId), TableKeys.BlockPrefix, cancellationToken);

    // A person's picture is kept once, so a friendship can't hold an old one.
    private async Task<Dictionary<string, string>> ReadPicturesAsync(
        IReadOnlyList<Dictionary<string, AttributeValue>> people, CancellationToken cancellationToken)
    {
        var profiles = await table.ReadAllAsync([.. people.Select(person => TableKeys.Profile(ReadAccount(person)))], cancellationToken);
        return people.Select(ReadAccount)
            .Select(account => (Account: account, Picture: Table.Find(profiles, TableKeys.Profile(account))?.GetValueOrDefault(Picture)?.S))
            .Where(person => person.Picture is not null)
            .ToDictionary(person => person.Account, person => person.Picture!, StringComparer.Ordinal);
    }

    // The one place that decides who can be seen. Browsing, searching, choosing and blocking all start here.
    private async Task<Visible?> ReadVisibleAsync(
        Caller caller, Guid friendshipId, CancellationToken cancellationToken)
    {
        if (FindById(await QueryFriendsAsync(caller.AccountId, cancellationToken), friendshipId) is not { } friendship)
        {
            return null;
        }

        var people = (await QueryFriendsAsync(ReadAccount(friendship), cancellationToken))
            .Where(person => ReadAccount(person) != caller.AccountId)
            .ToList();
        var ownSide = TableKeys.Friend(caller.AccountId, ReadAccount(friendship));
        var rules = await table.ReadAllAsync(
            [
                ownSide,
                TableKeys.Settings(ReadAccount(friendship)),
                .. people.SelectMany(person => new[]
                {
                    TableKeys.Settings(ReadAccount(person)),
                    TableKeys.Block(caller.AccountId, ReadAccount(person)),
                    TableKeys.Block(ReadAccount(person), caller.AccountId),
                }),
            ],
            cancellationToken);

        // The friendship can end while the friend's list is being read.
        if (Table.Find(rules, ownSide) is not { } current || ReadId(current) != friendshipId)
        {
            return null;
        }

        if (HasTurnedOff(Table.Find(rules, TableKeys.Settings(ReadAccount(friendship))), SharesList))
        {
            return new Visible(friendship, IsShared: false, []);
        }

        return new Visible(friendship, IsShared: true, [.. people.Where(person =>
            !HasTurnedOff(Table.Find(rules, TableKeys.Settings(ReadAccount(person))), IsListed)
            && Table.Find(rules, TableKeys.Block(caller.AccountId, ReadAccount(person))) is null
            && Table.Find(rules, TableKeys.Block(ReadAccount(person), caller.AccountId)) is null)]);
    }

    private async Task WriteAsync(List<TransactWriteItem> steps, CancellationToken cancellationToken) =>
        await database.TransactWriteItemsAsync(new TransactWriteItemsRequest { TransactItems = steps }, cancellationToken);

    // Requests that change the same people at the same moment can cancel each other. Each attempt reads the state again.
    private async Task<T> RetryAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await work();
            }
            catch (TransactionCanceledException) when (attempt < Attempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), timeProvider, cancellationToken);
            }
        }
    }

    // A friend's list as one caller sees it. A private one has nobody in it.
    private sealed record Visible(
        Dictionary<string, AttributeValue> Friendship, bool IsShared, IReadOnlyList<Dictionary<string, AttributeValue>> People);
}
