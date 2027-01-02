namespace AllInFavorish.Core.Invitations;

/// <summary>A group that the person may offer, or none.</summary>
/// <param name="Name">The name to show.</param>
/// <param name="GroupId">The group, or null for no group.</param>
public sealed record GroupChoice(string Name, Guid? GroupId)
{
    /// <summary>Gets the choice to offer no group.</summary>
    public static GroupChoice NoGroup { get; } = new("No group", null);

    /// <summary>Returns the name, which a list of choices shows.</summary>
    /// <returns>The name.</returns>
    public override string ToString() => Name;
}
