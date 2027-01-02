namespace AllInFavorish.Contracts.Groups;

/// <summary>What a group's owner decides for the group.</summary>
/// <param name="AppInvites">Who may offer the group with an invitation to the app. Each group has its own choice.</param>
public sealed record GroupSettings(AppInvitePolicy AppInvites);
