using AllInFavorish.Contracts.Groups;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AllInFavorish.Core.Groups;

/// <summary>One group as text for a card.</summary>
/// <param name="local">The group.</param>
public sealed partial class GroupItemViewModel(LocalGroup local) : ObservableObject
{
    /// <summary>Gets the group as this phone last saw it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Group))]
    [NotifyPropertyChangedFor(nameof(IsCurrent))]
    [NotifyPropertyChangedFor(nameof(RoleText))]
    [NotifyPropertyChangedFor(nameof(Members))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(Hint))]
    public partial LocalGroup Local { get; internal set; } = local;

    /// <summary>Gets the group and its members.</summary>
    public GroupDetails Group => Local.Group;

    /// <summary>Gets a value indicating whether the person is looking at this group.</summary>
    public bool IsCurrent => Local.IsCurrent;

    /// <summary>Gets the person's own role, as a phrase.</summary>
    public string RoleText => Group.Role == GroupRole.Owner ? "You own this group" : "You're a member";

    /// <summary>Gets one line for each member.</summary>
    public IReadOnlyList<string> Members => [.. Group.Members.Select(Describe)];

    /// <summary>Gets the card as one sentence for a screen reader.</summary>
    public string Summary => $"{Group.Name}, {RoleText}{(IsCurrent ? ", current group" : string.Empty)}";

    /// <summary>Gets what a tap does, for a screen reader. Empty for the current group, where a tap does nothing.</summary>
    public string Hint => IsCurrent ? string.Empty : "Switches to this group";

    private static string Describe(GroupMember member)
    {
        var notes = new List<string>();
        if (member.IsYou)
        {
            notes.Add("you");
        }

        if (member.Role == GroupRole.Owner)
        {
            notes.Add("owner");
        }

        return notes.Count == 0 ? member.DisplayName : $"{member.DisplayName} ({string.Join(", ", notes)})";
    }
}
