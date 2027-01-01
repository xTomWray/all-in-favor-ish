namespace AllInFavorish.Core.Groups;

/// <summary>Everything that this phone knows about the person's groups.</summary>
/// <param name="Groups">The groups by name.</param>
/// <param name="UnconfirmedName">
/// The name of a group that was sent to the service without an answer, or null. The service may have created it.
/// </param>
public sealed record GroupsSnapshot(IReadOnlyList<LocalGroup> Groups, string? UnconfirmedName);
