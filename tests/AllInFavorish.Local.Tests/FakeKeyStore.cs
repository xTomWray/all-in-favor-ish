namespace AllInFavorish.Local.Tests;

/// <summary>Stands in for device key storage, including a locked device.</summary>
internal sealed class FakeKeyStore : IDatabaseKeyStore
{
    public Dictionary<string, byte[]> Keys { get; } = [];

    public bool IsLocked { get; set; }

    public int Saves { get; private set; }

    public ValueTask<byte[]?> ReadAsync(string keyName, CancellationToken cancellationToken)
    {
        ThrowIfLocked();
        return ValueTask.FromResult(Keys.TryGetValue(keyName, out var key) ? key.ToArray() : null);
    }

    public ValueTask SaveAsync(string keyName, ReadOnlyMemory<byte> key, CancellationToken cancellationToken)
    {
        ThrowIfLocked();
        Keys[keyName] = key.ToArray();
        Saves++;
        return ValueTask.CompletedTask;
    }

    private void ThrowIfLocked()
    {
        if (IsLocked)
        {
            throw new StorageLockedException(StorageLockReason.KeyUnavailable);
        }
    }
}
