using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace AllInFavorish.Local;

/// <summary>Opens one SQLCipher database per account, creating it on first use.</summary>
/// <remarks>
/// The factory never writes an unencrypted store, replaces an unreadable one or creates a new key for a store that
/// already exists. Any of those cases throws <see cref="StorageLockedException"/> and leaves the file as it was.
/// </remarks>
public sealed class AccountDatabaseFactory
{
    private const int KeyBytes = 32;
    private const int NotADatabase = 26;

    private readonly string _directory;
    private readonly IDatabaseKeyStore _keys;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    /// <summary>Creates a factory for one private application directory.</summary>
    /// <param name="directory">A directory excluded from portable backups.</param>
    /// <param name="keys">Platform-protected key storage.</param>
    public AccountDatabaseFactory(string directory, IDatabaseKeyStore keys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(keys);
        _directory = directory;
        _keys = keys;
    }

    /// <summary>Opens the account's encrypted store with its own key.</summary>
    /// <param name="accountId">The stable account identifier. Only a hash of it reaches the disk.</param>
    /// <param name="cancellationToken">Cancels the open. A key that was already saved is reused next time.</param>
    /// <returns>An open connection that the caller disposes.</returns>
    /// <exception cref="StorageLockedException">The store stayed closed and unchanged.</exception>
    public async Task<SqliteConnection> OpenAsync(string accountId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        SqlCipherProvider.Verify();

        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(accountId)));
        var gate = _gates.GetOrAdd(name, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = Path.Combine(_directory, name + ".db");
            var exists = File.Exists(path);
            var key = await _keys.ReadAsync(name, cancellationToken).ConfigureAwait(false);
            if (key is null)
            {
                if (exists)
                {
                    throw new StorageLockedException(StorageLockReason.KeyMissing);
                }

                key = RandomNumberGenerator.GetBytes(KeyBytes);
                await _keys.SaveAsync(name, key, cancellationToken).ConfigureAwait(false);
            }

            try
            {
                Directory.CreateDirectory(_directory);
                return Open(path, exists, key);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static SqliteConnection Open(string path, bool exists, byte[] key)
    {
        if (key.Length != KeyBytes)
        {
            throw new StorageLockedException(StorageLockReason.KeyRejected);
        }

        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = exists ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate,
            Pooling = false, // A pooled handle would keep the key in memory after an account switch.
        }.ToString());
        try
        {
            connection.Open();
            ApplyKey(connection, key);

            // Setting a key always succeeds. Only reading the schema proves that it is right.
            Execute(connection, "SELECT count(*) FROM sqlite_master;");
            Execute(connection, "PRAGMA foreign_keys = ON;");
            Execute(connection, "PRAGMA journal_mode = WAL;");
            return connection;
        }
        catch (SqliteException error) when (error.SqliteErrorCode == NotADatabase)
        {
            connection.Dispose();
            throw new StorageLockedException(StorageLockReason.KeyRejected, error);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void ApplyKey(SqliteConnection connection, ReadOnlySpan<byte> key)
    {
        // SQLCipher reads x'<64 hex digits>' as the raw key and skips passphrase derivation. A byte buffer is used
        // because, unlike a string, it can be cleared.
        Span<byte> literal = stackalloc byte[(KeyBytes * 2) + 3];
        literal[0] = (byte)'x';
        literal[1] = (byte)'\'';
        Convert.TryToHexStringLower(key, literal[2..^1], out _);
        literal[^1] = (byte)'\'';
        try
        {
            var result = raw.sqlite3_key(connection.Handle!, literal);
            SqliteException.ThrowExceptionForRC(result, connection.Handle);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(literal);
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every caller passes a constant.
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteScalar();
    }
}
