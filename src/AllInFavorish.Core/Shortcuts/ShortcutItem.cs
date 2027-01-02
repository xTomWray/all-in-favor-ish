using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Shortcuts;

namespace AllInFavorish.Core.Shortcuts;

/// <summary>One shortcut as text for a card.</summary>
/// <param name="Name">The shortcut's name.</param>
/// <param name="PeopleText">Who is in it, or that nobody is.</param>
/// <param name="ShortcutId">Identifies the person's own shortcut. Null for a ready-made one, which nobody can edit.</param>
public sealed record ShortcutItem(string Name, string PeopleText, Guid? ShortcutId)
{
    internal static ShortcutItem ReadyMade(string name, IReadOnlyList<Guid> people, GroupShortcuts group) =>
        new(name, Describe(people, group, "Nobody has chosen this yet"), ShortcutId: null);

    internal static ShortcutItem Own(Shortcut shortcut, GroupShortcuts group) =>
        new(shortcut.Name, Describe(shortcut.MembershipIds, group, "Nobody in it is still in the group"), shortcut.ShortcutId);

    private static string Describe(IReadOnlyList<Guid> people, GroupShortcuts group, string nobody) =>
        people.Count == 0
            ? nobody
            : string.Join(", ", group.Members.Where(member => people.Contains(member.MembershipId)).Select(NameOf));

    private static string NameOf(GroupMember member) => member.IsYou ? $"{member.DisplayName} (you)" : member.DisplayName;
}
