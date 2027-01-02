using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Groups;

/// <summary>Decides who may offer a group with an invitation to the app. The group's owner sets the rule.</summary>
/// <param name="database">The DynamoDB client.</param>
/// <param name="groups">Says who is in a group now.</param>
/// <param name="table">Reads the table and prepares writes to it.</param>
internal sealed class GroupInviteRules(IAmazonDynamoDB database, GroupStore groups, Table table)
{
    /// <summary>The name of the group's value that holds the rule. A group without it follows the strictest one.</summary>
    public const string Policy = "appInvites";

    /// <summary>Reads what the owner decided.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The settings, or null when the caller isn't in the group.</returns>
    public async Task<GroupSettings?> ReadAsync(Caller caller, Guid groupId, CancellationToken cancellationToken)
    {
        var access = await ReadAccessAsync(caller.AccountId, groupId, cancellationToken);
        return access is null ? null : new GroupSettings(access.Policy);
    }

    /// <summary>Saves the owner's decision. It also applies to invitations that were sent before.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="settings">The decision.</param>
    /// <param name="cancellationToken">Stops waiting. The decision may still have been saved.</param>
    /// <returns>True once it is saved, false when the caller is only a member, or null when they aren't in the group.</returns>
    public async Task<bool?> SaveAsync(Caller caller, Guid groupId, GroupSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            await database.TransactWriteItemsAsync(
                new TransactWriteItemsRequest
                {
                    TransactItems =
                    [
                        table.Update(
                            TableKeys.Group(groupId),
                            $"SET {Policy} = :policy",
                            "ownerId = :caller",
                            new() { [":policy"] = new(settings.AppInvites.ToString()), [":caller"] = new(caller.AccountId) }),
                    ],
                },
                cancellationToken);
            return true;
        }
        catch (TransactionCanceledException error) when (error.CancellationReasons.Any(reason => reason.Code == "ConditionalCheckFailed"))
        {
            return await ReadAccessAsync(caller.AccountId, groupId, cancellationToken) is null ? null : false;
        }
    }

    /// <summary>Lists the groups that the caller may offer now.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The groups by name.</returns>
    public async Task<IReadOnlyList<GroupSummary>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        var own = await groups.ListAsync(caller, cancellationToken);
        var items = await table.ReadAllAsync([.. own.Select(group => TableKeys.Group(group.GroupId))], cancellationToken);
        return [.. own.Where(group =>
            group.Role == GroupRole.Owner || ReadPolicy(Table.Find(items, TableKeys.Group(group.GroupId))) == AppInvitePolicy.AllMembers)];
    }

    /// <summary>Finds a group that the caller may offer now.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The group's name and the caller's stay in it, or null when the caller may not offer it.</returns>
    public async Task<(string Name, Guid MembershipId)?> FindAsync(Caller caller, Guid groupId, CancellationToken cancellationToken) =>
        await ReadAccessAsync(caller.AccountId, groupId, cancellationToken) is { MayOffer: true } access
            ? (access.Name, access.MembershipId)
            : null;

    /// <summary>Reads whether a sender may still offer the group of an earlier invitation.</summary>
    /// <param name="senderId">The sender's account.</param>
    /// <param name="membershipId">The stay in the group during which they sent it. A later stay doesn't count.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Whether the group can be joined with that invitation.</returns>
    public async Task<bool> IsAvailableAsync(string senderId, Guid membershipId, Guid groupId, CancellationToken cancellationToken) =>
        await ReadAccessAsync(senderId, groupId, cancellationToken) is { MayOffer: true } access && access.MembershipId == membershipId;

    /// <summary>Prepares the same check for a transaction, so that a change at the last moment stops it.</summary>
    /// <param name="senderId">The sender's account.</param>
    /// <param name="membershipId">The stay in the group during which they sent it.</param>
    /// <param name="groupId">The group.</param>
    /// <returns>Steps of a transaction.</returns>
    public IReadOnlyList<TransactWriteItem> AvailabilitySteps(string senderId, Guid membershipId, Guid groupId) =>
    [
        table.Require(
            TableKeys.Group(groupId),
            $"ownerId = :sender OR {Policy} = :all",
            new() { [":sender"] = new(senderId), [":all"] = new(nameof(AppInvitePolicy.AllMembers)) }),
        table.Require(
            TableKeys.Member(groupId, senderId),
            "#status = :active AND membershipId = :membership",
            new() { [":active"] = new("active"), [":membership"] = new(membershipId.ToString()) }),
    ];

    private static AppInvitePolicy ReadPolicy(Dictionary<string, AttributeValue>? group) =>
        group?.GetValueOrDefault(Policy) is { S: { } policy } ? Enum.Parse<AppInvitePolicy>(policy) : AppInvitePolicy.OwnerOnly;

    private async Task<Access?> ReadAccessAsync(string accountId, Guid groupId, CancellationToken cancellationToken)
    {
        var items = await table.ReadAllAsync([TableKeys.Group(groupId), TableKeys.Member(groupId, accountId)], cancellationToken);
        return Table.Find(items, TableKeys.Group(groupId)) is { } group
            && Table.Find(items, TableKeys.Member(groupId, accountId)) is { } member
            && member["status"].S == "active"
            ? new Access(group["name"].S, ReadPolicy(group), group["ownerId"].S == accountId, Guid.Parse(member["membershipId"].S))
            : null;
    }

    private sealed record Access(string Name, AppInvitePolicy Policy, bool IsOwner, Guid MembershipId)
    {
        public bool MayOffer => IsOwner || Policy == AppInvitePolicy.AllMembers;
    }
}
