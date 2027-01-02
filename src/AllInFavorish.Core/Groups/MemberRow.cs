using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Core.Groups;

/// <summary>One member as text, or two partners who stand together.</summary>
/// <param name="First">The member, or the partner whom the service put first for this person.</param>
/// <param name="Second">The other partner, or null.</param>
public sealed record MemberRow(string First, string? Second)
{
    /// <summary>Gets a value indicating whether the row holds two partners.</summary>
    public bool IsCouple => Second is not null;

    /// <summary>Gets the row as one phrase for a screen reader, which can't see the line between two partners.</summary>
    public string Summary => IsCouple ? $"{First} and {Second}, partners" : First;

    /// <summary>Makes the rows of a group. The order of the members stays.</summary>
    /// <param name="members">The members, with partners next to each other.</param>
    /// <returns>One row for each couple and for everybody else.</returns>
    internal static IReadOnlyList<MemberRow> From(IReadOnlyList<GroupMember> members)
    {
        var rows = new List<MemberRow>();
        for (var index = 0; index < members.Count; index++)
        {
            var member = members[index];
            if (index + 1 < members.Count && members[index + 1].MembershipId == member.PartnerId)
            {
                rows.Add(new MemberRow(Describe(member), Describe(members[++index])));
            }
            else
            {
                rows.Add(new MemberRow(Describe(member), Second: null));
            }
        }

        return rows;
    }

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
