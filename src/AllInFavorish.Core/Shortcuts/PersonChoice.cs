using AllInFavorish.Contracts.Groups;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AllInFavorish.Core.Shortcuts;

/// <summary>A member of the group who can be put into a shortcut.</summary>
/// <param name="member">The member.</param>
public sealed partial class PersonChoice(GroupMember member) : ObservableObject
{
    /// <summary>Gets this person's stay in the group.</summary>
    public Guid MembershipId { get; } = member.MembershipId;

    /// <summary>Gets the name to show.</summary>
    public string Name { get; } = member.IsYou ? $"{member.DisplayName} (you)" : member.DisplayName;

    /// <summary>Gets or sets a value indicating whether the shortcut includes this person.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; set; }
}
