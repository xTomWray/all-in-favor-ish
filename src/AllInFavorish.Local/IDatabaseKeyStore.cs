namespace AllInFavorish.Local;

/// <summary>Keeps one random database key per account in platform-protected storage.</summary>
/// <remarks>
/// Implementations use the iOS Keychain or an Android Keystore-backed wrapper. They must not log, back up or
/// synchronize keys. When protected storage is temporarily inaccessible they throw
/// <see cref="StorageLockedException"/> with <see cref="StorageLockReason.KeyUnavailable"/>. They must never report
/// that state as a missing key.
/// </remarks>
public interface IDatabaseKeyStore
{
    /// <summary>Reads the key saved under a name.</summary>
    /// <param name="keyName">The opaque name supplied by the store. It contains no account identifier.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A copy of the key that the caller clears after use, or null when no key was ever saved.</returns>
    ValueTask<byte[]?> ReadAsync(string keyName, CancellationToken cancellationToken);

    /// <summary>Durably saves a new key before any database uses it.</summary>
    /// <param name="keyName">The opaque name supplied by the store.</param>
    /// <param name="key">The key to protect. The caller clears its buffer after this call completes.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes once the key can be read back.</returns>
    ValueTask SaveAsync(string keyName, ReadOnlyMemory<byte> key, CancellationToken cancellationToken);
}
