namespace AllInFavorish.Core.Shortcuts;

/// <summary>Gives the shortcut screens the service as the account that is signed in on this phone.</summary>
public interface IShortcutSession
{
    /// <summary>Gets the account's shortcuts. Later calls return the same object until the account changes.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The service, or null when nobody is signed in.</returns>
    Task<IShortcutService?> OpenShortcutsAsync(CancellationToken cancellationToken);
}
