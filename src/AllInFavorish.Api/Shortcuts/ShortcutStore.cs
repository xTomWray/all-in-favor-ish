using System.Globalization;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Shortcuts;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Shortcuts;

/// <summary>Keeps what each person chose for themselves, and the shortcuts that they saved in a group.</summary>
/// <param name="groups">Says who is in a group now.</param>
/// <param name="table">Reads and writes the table.</param>
internal sealed class ShortcutStore(GroupStore groups, Table table)
{
    private const string Choice = "shortcut";

    /// <summary>Reads the choice from a person's settings.</summary>
    /// <param name="settings">The settings, or null when the person never changed any.</param>
    /// <returns>The choice.</returns>
    public static ShortcutChoice ReadChoice(Dictionary<string, AttributeValue>? settings) =>
        settings?.GetValueOrDefault(Choice)?.S is { } choice ? Enum.Parse<ShortcutChoice>(choice) : ShortcutChoice.None;

    /// <summary>Reads a group's ready-made shortcuts and the caller's own ones.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The shortcuts, or null when the caller isn't in the group.</returns>
    public async Task<GroupShortcuts?> FindAsync(Caller caller, Guid groupId, CancellationToken cancellationToken)
    {
        if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is not { } members)
        {
            return null;
        }

        var settings = await table.ReadAllAsync([.. members.Select(item => TableKeys.Settings(item.AccountId))], cancellationToken);
        var choices = members.ToLookup(
            item => ReadChoice(Table.Find(settings, TableKeys.Settings(item.AccountId))), item => item.Member.MembershipId);
        var current = members.Select(item => item.Member.MembershipId).ToHashSet();
        var saved = await table.QueryAsync(
            TableKeys.GroupPartition(groupId), TableKeys.ShortcutPrefix(OwnMembership(members)), cancellationToken);

        return new GroupShortcuts(
            [.. members.Select(item => item.Member)],
            [.. choices[ShortcutChoice.Guys]],
            [.. choices[ShortcutChoice.Girls]],
            [.. saved
                .Select(item => new Shortcut(ReadId(item["shortcutId"].S), item["name"].S, [.. item["people"].SS.Select(ReadId).Where(current.Contains)]))
                .OrderBy(shortcut => shortcut.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(shortcut => shortcut.ShortcutId)]);
    }

    /// <summary>Saves a shortcut for the caller. It replaces an earlier one with the same identifier.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The same for every change and every retry.</param>
    /// <param name="name">A name that was checked.</param>
    /// <param name="people">The chosen members, at least one.</param>
    /// <param name="cancellationToken">Stops waiting. The shortcut may still have been saved.</param>
    /// <returns>Whether it was saved.</returns>
    public async Task<SaveShortcutResult> SaveAsync(
        Caller caller, Guid groupId, Guid shortcutId, string name, IReadOnlySet<Guid> people, CancellationToken cancellationToken)
    {
        if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is not { } members)
        {
            return SaveShortcutResult.NotAMember;
        }

        if (!people.IsSubsetOf(members.Select(item => item.Member.MembershipId)))
        {
            return SaveShortcutResult.MembersChanged;
        }

        // Somebody can leave at this moment. That does no harm, because every read leaves them out.
        await table.SaveAsync(
            TableKeys.Shortcut(groupId, OwnMembership(members), shortcutId),
            new()
            {
                ["shortcutId"] = new(shortcutId.ToString()),
                ["name"] = new(name),
                ["people"] = new() { SS = [.. people.Select(id => id.ToString())] },
            },
            cancellationToken);
        return SaveShortcutResult.Saved;
    }

    /// <summary>Deletes a shortcut of the caller.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The shortcut. Nothing happens when the caller has none with this identifier.</param>
    /// <param name="cancellationToken">Stops waiting. The shortcut may still have been deleted.</param>
    /// <returns>A task that completes once it is gone.</returns>
    public async Task DeleteAsync(Caller caller, Guid groupId, Guid shortcutId, CancellationToken cancellationToken)
    {
        if (await groups.ReadMembersAsync(caller, groupId, cancellationToken) is { } members)
        {
            await table.DeleteAsync(TableKeys.Shortcut(groupId, OwnMembership(members), shortcutId), cancellationToken);
        }
    }

    /// <summary>Reads which ready-made shortcut the caller wants to be in.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The choice.</returns>
    public async Task<ShortcutChoice> ReadChoiceAsync(Caller caller, CancellationToken cancellationToken)
    {
        var key = TableKeys.Settings(caller.AccountId);
        return ReadChoice(Table.Find(await table.ReadAllAsync([key], cancellationToken), key));
    }

    /// <summary>Saves which ready-made shortcut the caller wants to be in.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="choice">The choice. Nothing is kept for <see cref="ShortcutChoice.None"/>.</param>
    /// <param name="cancellationToken">Stops waiting. The choice may still have been saved.</param>
    /// <returns>A task that completes once every later read follows the choice.</returns>
    public Task SaveChoiceAsync(Caller caller, ShortcutChoice choice, CancellationToken cancellationToken) => table.SetTextAsync(
        TableKeys.Settings(caller.AccountId), Choice, choice == ShortcutChoice.None ? null : choice.ToString(), cancellationToken);

    // A person who leaves and returns gets a new membership, and with it no old shortcuts.
    private static Guid OwnMembership(IReadOnlyList<Membership> members) => members.Single(item => item.Member.IsYou).Member.MembershipId;

    private static Guid ReadId(string text) => Guid.Parse(text, CultureInfo.InvariantCulture);
}
