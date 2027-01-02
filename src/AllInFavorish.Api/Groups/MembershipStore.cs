using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Groups;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Groups;

/// <summary>Lets members leave, and lets the owner remove somebody or hand the group over.</summary>
/// <remarks>
/// A membership is deleted and never reused. Whatever was tied to its identifier, such as an invitation that the person
/// sent or a shortcut, therefore stays without effect when they join again.
/// </remarks>
/// <param name="database">The DynamoDB client.</param>
/// <param name="groups">Says who is in a group now.</param>
/// <param name="table">Reads the table and prepares writes to it.</param>
/// <param name="timeProvider">Waits between attempts.</param>
internal sealed class MembershipStore(IAmazonDynamoDB database, GroupStore groups, Table table, TimeProvider timeProvider)
{
    private const int Attempts = 5;

    /// <summary>Ends a membership: the caller's own, or as the owner that of somebody else.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The stay to end.</param>
    /// <param name="cancellationToken">Stops waiting. It may still have ended.</param>
    /// <returns>What came of it. An owner who leaves as the last member closes the group.</returns>
    public Task<MembershipChange> EndAsync(Caller caller, Guid groupId, Guid membershipId, CancellationToken cancellationToken) =>
        RetryAsync(
            async () =>
            {
                if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is not { } members)
                {
                    return MembershipChange.NotAMember;
                }

                var own = members.Single(item => item.Member.IsYou).Member;
                var target = members.SingleOrDefault(item => item.Member.MembershipId == membershipId);
                if (own.MembershipId != membershipId && own.Role != GroupRole.Owner)
                {
                    return MembershipChange.NotTheOwner;
                }

                if (target is null)
                {
                    return MembershipChange.Done;
                }

                var closes = own.MembershipId == membershipId && own.Role == GroupRole.Owner;
                if (closes && members.Count > 1)
                {
                    return MembershipChange.OwnerMustTransfer;
                }

                // Somebody can accept an invitation just before the last member closes the group. They then belong to nothing,
                // because every read needs the group itself. An owner can change at any moment, so the transaction checks again who it is.
                var group = TableKeys.Group(groupId);
                var owner = new Dictionary<string, AttributeValue> { [":owner"] = new(own.Role == GroupRole.Owner ? caller.AccountId : target.AccountId) };
                await WriteAsync(
                    [
                        own.Role != GroupRole.Owner
                            ? table.Require(group, "ownerId <> :owner", owner)
                            : closes ? table.Delete(group, "ownerId = :owner", owner) : table.Require(group, "ownerId = :owner", owner),
                        table.Delete(
                            TableKeys.Member(groupId, target.AccountId),
                            "membershipId = :membership",
                            new() { [":membership"] = new(membershipId.ToString()) }),
                        table.Delete(TableKeys.AccountGroup(target.AccountId, groupId)),
                    ],
                    cancellationToken);

                // Nobody can read these any more. A failure here leaves only text behind, so it isn't worth a transaction.
                foreach (var shortcut in await table.QueryAsync(
                    TableKeys.GroupPartition(groupId), TableKeys.ShortcutPrefix(membershipId), cancellationToken))
                {
                    await table.DeleteAsync(
                        new() { [TableKeys.Partition] = shortcut[TableKeys.Partition], [TableKeys.Sort] = shortcut[TableKeys.Sort] },
                        cancellationToken);
                }

                return MembershipChange.Done;
            },
            cancellationToken);

    /// <summary>Makes another member the owner. The caller stays as a member.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The next owner's stay in the group.</param>
    /// <param name="cancellationToken">Stops waiting. The group may still have been handed over.</param>
    /// <returns>What came of it.</returns>
    public Task<MembershipChange> TransferAsync(Caller caller, Guid groupId, Guid membershipId, CancellationToken cancellationToken) =>
        RetryAsync(
            async () =>
            {
                if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is not { } members)
                {
                    return MembershipChange.NotAMember;
                }

                var next = members.SingleOrDefault(item => item.Member.MembershipId == membershipId);
                if (next?.Member.Role == GroupRole.Owner)
                {
                    return MembershipChange.Done;
                }

                if (members.Single(item => item.Member.IsYou).Member.Role != GroupRole.Owner)
                {
                    return MembershipChange.NotTheOwner;
                }

                if (next is null)
                {
                    return MembershipChange.MemberNotFound;
                }

                await WriteAsync(
                    [
                        table.Update(
                            TableKeys.Group(groupId),
                            "SET ownerId = :next",
                            "ownerId = :caller",
                            new() { [":next"] = new(next.AccountId), [":caller"] = new(caller.AccountId) }),
                        ChangeRole(groupId, next.AccountId, membershipId, GroupRole.Owner),
                        ChangeRole(
                            groupId, caller.AccountId, members.Single(item => item.Member.IsYou).Member.MembershipId, GroupRole.Member),
                    ],
                    cancellationToken);
                return MembershipChange.Done;
            },
            cancellationToken);

    private TransactWriteItem ChangeRole(Guid groupId, string accountId, Guid membershipId, GroupRole role) => table.Update(
        TableKeys.Member(groupId, accountId),
        "SET #role = :role",
        "membershipId = :membership",
        new() { [":role"] = new(role.ToString()), [":membership"] = new(membershipId.ToString()) });

    private async Task WriteAsync(List<TransactWriteItem> steps, CancellationToken cancellationToken) =>
        await database.TransactWriteItemsAsync(new TransactWriteItemsRequest { TransactItems = steps }, cancellationToken);

    // A cancelled transaction means that something changed after it was read. Each attempt reads and decides again.
    private async Task<MembershipChange> RetryAsync(Func<Task<MembershipChange>> work, CancellationToken cancellationToken)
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
}
