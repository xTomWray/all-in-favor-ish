using AllInFavorish.Local;
using Foundation;
using Security;

namespace AllInFavorish.Mobile;

/// <summary>Keeps each database key in the iOS Keychain for this unlocked device only.</summary>
internal sealed class KeychainDatabaseKeyStore : IDatabaseKeyStore
{
    private const string Service = "allinfavorish.database.v1";

    /// <inheritdoc/>
    public ValueTask<byte[]?> ReadAsync(string keyName, CancellationToken cancellationToken)
    {
        using var query = Query(keyName);
        using var data = SecKeyChain.QueryAsData(query, wantPersistentReference: false, out var status);
        return status switch
        {
            SecStatusCode.Success => ValueTask.FromResult<byte[]?>(data!.ToArray()),
            SecStatusCode.ItemNotFound => ValueTask.FromResult<byte[]?>(null),
            _ => throw new StorageLockedException(StorageLockReason.KeyUnavailable),
        };
    }

    /// <inheritdoc/>
    public ValueTask SaveAsync(string keyName, ReadOnlyMemory<byte> key, CancellationToken cancellationToken)
    {
        using var record = Query(keyName);
        record.Accessible = SecAccessible.WhenUnlockedThisDeviceOnly;
        record.Synchronizable = false;
        record.ValueData = NSData.FromArray(key.ToArray());
        return SecKeyChain.Add(record) == SecStatusCode.Success
            ? ValueTask.CompletedTask
            : throw new StorageLockedException(StorageLockReason.KeyUnavailable);
    }

    private static SecRecord Query(string keyName) => new(SecKind.GenericPassword) { Service = Service, Account = keyName };
}
