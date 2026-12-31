namespace AllInFavorish.Local;

/// <summary>Explains why an account's encrypted store could not be opened.</summary>
public enum StorageLockReason
{
    /// <summary>The device is temporarily refusing access to the key. Retry after the device is unlocked.</summary>
    KeyUnavailable,

    /// <summary>A store exists but its key does not. The store is left untouched for an explicit recovery decision.</summary>
    KeyMissing,

    /// <summary>The store cannot be read with the key held for this account. The file is left untouched.</summary>
    KeyRejected,

    /// <summary>The expected SQLCipher library is missing or a different library was loaded. No file is created.</summary>
    ProviderRejected,
}
