using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Shortcuts;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Shortcuts;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Partners;

/// <summary>Knows who is a couple: two people who chose each other. One choice alone is only a question to the other person.</summary>
/// <param name="table">Reads and writes the table.</param>
internal sealed class Couples(Table table)
{
    /// <summary>The value that holds the account of the chosen person.</summary>
    public const string Chosen = "accountId";

    /// <summary>Puts partners next to each other, in the order that suits the person who looks.</summary>
    /// <param name="members">A group's current members by name. One of them is the person who looks.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>
    /// The same members, with their partner in this group and whether they asked the person who looks. Everybody stands where
    /// their own name belongs, and a couple where the name of its first partner does.
    /// </returns>
    public async Task<IReadOnlyList<Membership>> ArrangeAsync(IReadOnlyList<Membership> members, CancellationToken cancellationToken)
    {
        var items = await table.ReadAllAsync([.. members.Select(item => TableKeys.Partner(item.AccountId))], cancellationToken);
        var choices = members
            .Select(item => (From: item, To: members.FirstOrDefault(other =>
                other.AccountId == Table.Find(items, TableKeys.Partner(item.AccountId))?[Chosen].S)))
            .Where(choice => choice.To is not null)
            .ToDictionary(choice => choice.From, choice => choice.To!);
        if (choices.Count == 0)
        {
            return members;
        }

        var rules = await table.ReadAllAsync(
            [
                .. members.Select(item => TableKeys.Settings(item.AccountId)),
                .. choices
                    .SelectMany(choice => new[] { (A: choice.Key.AccountId, B: choice.Value.AccountId), (A: choice.Value.AccountId, B: choice.Key.AccountId) })
                    .Distinct()
                    .Select(pair => TableKeys.Block(pair.A, pair.B)),
            ],
            cancellationToken);
        var allowed = choices
            .Where(choice => !IsBlocked(rules, choice.Key.AccountId, choice.Value.AccountId))
            .ToDictionary();
        var you = members.Single(item => item.Member.IsYou);
        var yourList = ReadList(you);

        var arranged = new List<Membership[]>();
        foreach (var member in members)
        {
            if (allowed.GetValueOrDefault(member) is not { } partner || allowed.GetValueOrDefault(partner) != member)
            {
                var asksYou = member != you && allowed.GetValueOrDefault(member) == you;
                arranged.Add([member with { Member = member.Member with { AsksYou = asksYou } }]);
            }
            else if (GoesFirst(member, partner))
            {
                arranged.Add([Beside(member, partner), Beside(partner, member)]);
            }
        }

        return [.. arranged
            .OrderBy(together => together[0].Member.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(together => together[0].Member.MembershipId)
            .SelectMany(together => together)];

        ShortcutChoice ReadList(Membership item) => ShortcutStore.ReadChoice(Table.Find(rules, TableKeys.Settings(item.AccountId)));

        // Exactly one of two partners goes first, whichever of them is asked about.
        bool GoesFirst(Membership member, Membership partner)
        {
            var isInYourList = yourList != ShortcutChoice.None && ReadList(member) == yourList;
            var partnerIsInYourList = yourList != ShortcutChoice.None && ReadList(partner) == yourList;
            if (isInYourList != partnerIsInYourList)
            {
                return isInYourList;
            }

            if (member.Member.IsYou || partner.Member.IsYou)
            {
                return member.Member.IsYou;
            }

            return members.First(item => item == member || item == partner) == member;
        }
    }

    /// <summary>Reads whether two people chose each other.</summary>
    /// <param name="accountId">One person.</param>
    /// <param name="otherId">The other one.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>True for a couple. A block between the two hides it.</returns>
    public async Task<bool> AreTogetherAsync(string accountId, string otherId, CancellationToken cancellationToken)
    {
        var items = await table.ReadAllAsync(
            [
                TableKeys.Partner(accountId),
                TableKeys.Partner(otherId),
                TableKeys.Block(accountId, otherId),
                TableKeys.Block(otherId, accountId),
            ],
            cancellationToken);
        return Table.Find(items, TableKeys.Partner(accountId))?[Chosen].S == otherId
            && Table.Find(items, TableKeys.Partner(otherId))?[Chosen].S == accountId
            && !IsBlocked(items, accountId, otherId);
    }

    /// <summary>Removes the choices that two people made for each other. Their choices for anybody else stay.</summary>
    /// <param name="accountId">Who wants this. Their own choice goes last, so that they can try again after a failure.</param>
    /// <param name="otherId">The other person.</param>
    /// <param name="cancellationToken">Stops waiting. The choices may still have been removed.</param>
    /// <returns>A task that completes once neither chose the other.</returns>
    public async Task SeparateAsync(string accountId, string otherId, CancellationToken cancellationToken)
    {
        await table.DeleteWhereAsync(TableKeys.Partner(otherId), Chosen, accountId, cancellationToken);
        await table.DeleteWhereAsync(TableKeys.Partner(accountId), Chosen, otherId, cancellationToken);
    }

    private static Membership Beside(Membership member, Membership partner) =>
        member with { Member = member.Member with { PartnerId = partner.Member.MembershipId } };

    private static bool IsBlocked(List<Dictionary<string, AttributeValue>> items, string first, string second) =>
        Table.Find(items, TableKeys.Block(first, second)) is not null || Table.Find(items, TableKeys.Block(second, first)) is not null;
}
