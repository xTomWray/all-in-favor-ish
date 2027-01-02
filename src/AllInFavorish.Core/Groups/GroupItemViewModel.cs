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
    [NotifyPropertyChangedFor(nameof(AskText))]
    [NotifyPropertyChangedFor(nameof(HasAsk))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(Hint))]
    public partial LocalGroup Local { get; internal set; } = local;

    /// <summary>Gets the group and its members.</summary>
    public GroupDetails Group => Local.Group;

    /// <summary>Gets a value indicating whether the person is looking at this group.</summary>
    public bool IsCurrent => Local.IsCurrent;

    /// <summary>Gets the person's own role, as a phrase.</summary>
    public string RoleText => Group.Role == GroupRole.Owner ? "You own this group" : "You're a member";

    /// <summary>Gets one row for each member, or for two partners.</summary>
    public IReadOnlyList<MemberRow> Members => MemberRow.From(Group.Members);

    /// <summary>Gets who asked to be shown as this person's partner, or an empty string when nobody did.</summary>
    public string AskText => string.Join(
        "\n", Group.Members.Where(member => member.AsksYou).Select(member => $"{member.DisplayName} asks to be shown as your partner"));

    /// <summary>Gets a value indicating whether <see cref="AskText"/> needs an answer. Only the current group shows it.</summary>
    public bool HasAsk => IsCurrent && AskText.Length > 0;

    /// <summary>Gets the card as one sentence for a screen reader.</summary>
    public string Summary => $"{Group.Name}, {RoleText}{(IsCurrent ? ", current group" : string.Empty)}";

    /// <summary>Gets what a tap does, for a screen reader. Empty for the current group, where a tap does nothing.</summary>
    public string Hint => IsCurrent ? string.Empty : "Switches to this group";
}
