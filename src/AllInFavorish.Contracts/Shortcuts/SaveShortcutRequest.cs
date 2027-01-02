namespace AllInFavorish.Contracts.Shortcuts;

/// <summary>A shortcut's complete content. It replaces any earlier one.</summary>
/// <param name="Name">The name, up to 50 characters. Spaces around it are removed.</param>
/// <param name="MembershipIds">At least one current member of the group.</param>
public sealed record SaveShortcutRequest(string Name, IReadOnlyList<Guid> MembershipIds)
{
    /// <summary>The longest name that the service accepts, in characters.</summary>
    public const int MaxNameLength = 50;
}
