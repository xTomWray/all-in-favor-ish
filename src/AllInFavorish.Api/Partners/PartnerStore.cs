using System.Globalization;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Partners;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Partners;

/// <summary>Keeps whom each person chose as their partner. Nobody can choose for somebody else.</summary>
/// <param name="groups">Says who is in a group now.</param>
/// <param name="couples">Knows which choices match.</param>
/// <param name="table">Reads and writes the table.</param>
/// <param name="timeProvider">Supplies the time of each choice.</param>
internal sealed class PartnerStore(GroupStore groups, Couples couples, Table table, TimeProvider timeProvider)
{
    private const string Name = "displayName";

    /// <summary>Reads the caller's choice and whom they could choose in a group.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The choice and the members, or null when the caller isn't in the group.</returns>
    public async Task<GroupPartner?> FindAsync(Caller caller, Guid groupId, CancellationToken cancellationToken)
    {
        if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is not { } members)
        {
            return null;
        }

        var choice = await ReadChoiceAsync(caller, cancellationToken);
        return new GroupPartner(
            choice?[Name].S,
            choice is not null && await couples.AreTogetherAsync(caller.AccountId, choice[Couples.Chosen].S, cancellationToken),
            [.. members.Select(item => item.Member)]);
    }

    /// <summary>Saves that the caller wants to be shown with another member. This also accepts that member's own wish.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">A group that both are in.</param>
    /// <param name="membershipId">The other member.</param>
    /// <param name="cancellationToken">Stops waiting. The choice may still have been saved.</param>
    /// <returns>Whether it was saved. A block isn't mentioned, because the caller must not learn about it.</returns>
    public async Task<AskPartnerResult> AskAsync(Caller caller, Guid groupId, Guid membershipId, CancellationToken cancellationToken)
    {
        if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is not { } members)
        {
            return AskPartnerResult.NotAMember;
        }

        if (members.FirstOrDefault(item => item.Member.MembershipId == membershipId) is not { Member.IsYou: false } other)
        {
            return AskPartnerResult.NotPossible;
        }

        return await table.SaveWhereAsync(
            TableKeys.Partner(caller.AccountId),
            new()
            {
                [Couples.Chosen] = new(other.AccountId),
                [Name] = new(other.Member.DisplayName),
                ["chosenAt"] = new(timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)),
            },
            Couples.Chosen,
            other.AccountId,
            cancellationToken)
            ? AskPartnerResult.Saved
            : AskPartnerResult.AlreadyChosen;
    }

    /// <summary>Refuses another member's wish to be shown with the caller. This also ends it when they were partners.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">A group that both are in.</param>
    /// <param name="membershipId">The other member. Nothing happens when they didn't ask.</param>
    /// <param name="cancellationToken">Stops waiting. The wish may still have been removed.</param>
    /// <returns>A task that completes once it is gone.</returns>
    public async Task DeclineAsync(Caller caller, Guid groupId, Guid membershipId, CancellationToken cancellationToken)
    {
        var members = await groups.ReadMembersAsync(caller, groupId, cancellationToken) ?? [];
        if (members.FirstOrDefault(item => item.Member.MembershipId == membershipId) is { } other)
        {
            await couples.SeparateAsync(caller.AccountId, other.AccountId, cancellationToken);
        }
    }

    /// <summary>Takes back the caller's choice. If the two were partners, the other person's choice goes too.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops waiting. The choice may still have been removed.</param>
    /// <returns>A task that completes once the caller has no partner.</returns>
    public async Task EndAsync(Caller caller, CancellationToken cancellationToken)
    {
        if (await ReadChoiceAsync(caller, cancellationToken) is { } choice)
        {
            await couples.SeparateAsync(caller.AccountId, choice[Couples.Chosen].S, cancellationToken);
        }
    }

    private async Task<Dictionary<string, AttributeValue>?> ReadChoiceAsync(Caller caller, CancellationToken cancellationToken)
    {
        var key = TableKeys.Partner(caller.AccountId);
        return Table.Find(await table.ReadAllAsync([key], cancellationToken), key);
    }
}
