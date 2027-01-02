namespace AllInFavorish.Contracts.Invitations;

/// <summary>The group that an invitation offers.</summary>
/// <param name="Name">The group's name.</param>
/// <param name="IsAvailable">
/// Whether it can be joined now. False when the sender has left it or may not offer it any more, or when it is gone.
/// </param>
public sealed record OfferedGroup(string Name, bool IsAvailable);
