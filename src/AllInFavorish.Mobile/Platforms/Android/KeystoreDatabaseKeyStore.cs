using System.Security.Cryptography;
using AllInFavorish.Local;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using CipherMode = Javax.Crypto.CipherMode;

namespace AllInFavorish.Mobile;

/// <summary>Wraps each database key with a nonexportable Android Keystore key.</summary>
/// <remarks>
/// MAUI SecureStorage is avoided here because it can discard a value it fails to decrypt, which would make an
/// encrypted store permanently unreadable. Wrapped keys live in the no-backup directory.
/// </remarks>
/// <param name="directory">A directory that Android excludes from backups.</param>
internal sealed class KeystoreDatabaseKeyStore(string directory) : IDatabaseKeyStore
{
    private const string Provider = "AndroidKeyStore";
    private const string Alias = "allinfavorish.database.v1";
    private const string Transformation = "AES/GCM/NoPadding";
    private const int NonceBytes = 12;
    private const int TagBits = 128;

    /// <inheritdoc/>
    public async ValueTask<byte[]?> ReadAsync(string keyName, CancellationToken cancellationToken)
    {
        var path = PathFor(keyName);
        if (!File.Exists(path))
        {
            return null;
        }

        var wrapped = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            var wrappingKey = FindWrappingKey() ?? throw new StorageLockedException(StorageLockReason.KeyMissing);
            using var cipher = Cipher.GetInstance(Transformation)!;
            using var nonce = new GCMParameterSpec(TagBits, wrapped, 0, NonceBytes);
            cipher.Init(CipherMode.DecryptMode, wrappingKey, nonce);
            return cipher.DoFinal(wrapped, NonceBytes, wrapped.Length - NonceBytes);
        }
        catch (GeneralSecurityException error)
        {
            throw Locked(error);
        }
    }

    /// <inheritdoc/>
    public async ValueTask SaveAsync(string keyName, ReadOnlyMemory<byte> key, CancellationToken cancellationToken)
    {
        byte[] wrapped;
        var plain = key.ToArray();
        try
        {
            using var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.EncryptMode, FindWrappingKey() ?? CreateWrappingKey());
            wrapped = [.. cipher.GetIV()!, .. cipher.DoFinal(plain)!];
        }
        catch (GeneralSecurityException error)
        {
            throw Locked(error);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        // Write beside the target first, so an interrupted save never leaves half a key.
        Directory.CreateDirectory(directory);
        var path = PathFor(keyName);
        var pending = path + ".new";
        await using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write))
        {
            await stream.WriteAsync(wrapped, cancellationToken).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
        }

        File.Move(pending, path, overwrite: true);
    }

    private static StorageLockedException Locked(GeneralSecurityException error) => new(
        error is AEADBadTagException or KeyPermanentlyInvalidatedException
            ? StorageLockReason.KeyRejected
            : StorageLockReason.KeyUnavailable,
        error);

    private static IKey? FindWrappingKey()
    {
        using var store = KeyStore.GetInstance(Provider)!;
        store.Load(null);
        return store.GetKey(Alias, null);
    }

    private static ISecretKey CreateWrappingKey()
    {
        using var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Provider)!;
        using var builder = new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt);
        using var specification = builder
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)!
            .Build();
        generator.Init(specification);
        return generator.GenerateKey()!;
    }

    private string PathFor(string keyName) => Path.Combine(directory, keyName + ".key");
}
