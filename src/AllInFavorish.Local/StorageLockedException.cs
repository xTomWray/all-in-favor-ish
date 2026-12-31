namespace AllInFavorish.Local;

/// <summary>Reports that an encrypted store stayed closed and unchanged.</summary>
/// <remarks>Messages never contain the account identifier, the key or the file path.</remarks>
public sealed class StorageLockedException : Exception
{
    /// <summary>Creates the exception for one lock reason.</summary>
    /// <param name="reason">Why the store stayed closed.</param>
    /// <param name="innerException">The underlying failure, when there is one.</param>
    public StorageLockedException(StorageLockReason reason, Exception? innerException = null)
        : base($"The encrypted store is locked: {reason}.", innerException) => Reason = reason;

    /// <summary>Gets why the store stayed closed.</summary>
    public StorageLockReason Reason { get; }
}
