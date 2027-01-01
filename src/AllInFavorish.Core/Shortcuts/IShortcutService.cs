using AllInFavorish.Contracts.Shortcuts;

namespace AllInFavorish.Core.Shortcuts;

/// <summary>The shared service's shortcuts, as the signed-in person may use them.</summary>
/// <remarks>
/// Nothing is saved on the phone, because a saved list could show a choice that somebody has taken back since. A missing or
/// unexpected answer is an <see cref="HttpRequestException"/> or a cancellation. Every change can be sent again.
/// </remarks>
public interface IShortcutService
{
    /// <summary>Reads a group's members, the ready-made shortcuts and the person's own ones.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The shortcuts, or null when the person isn't in the group.</returns>
    Task<GroupShortcuts?> FindAsync(Guid groupId, CancellationToken cancellationToken);

    /// <summary>Saves one of the person's own shortcuts in place of any earlier content.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The same for every change and every retry.</param>
    /// <param name="request">The name and the people.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>False when the group has changed, so that nothing was saved.</returns>
    Task<bool> SaveAsync(Guid groupId, Guid shortcutId, SaveShortcutRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes one of the person's own shortcuts.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The shortcut.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task DeleteAsync(Guid groupId, Guid shortcutId, CancellationToken cancellationToken);

    /// <summary>Reads which ready-made shortcut the person chose to be in.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The choice.</returns>
    Task<ShortcutChoice> ReadChoiceAsync(CancellationToken cancellationToken);

    /// <summary>Saves which ready-made shortcut the person chose to be in.</summary>
    /// <param name="choice">The choice.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once it is saved.</returns>
    Task SaveChoiceAsync(ShortcutChoice choice, CancellationToken cancellationToken);
}
