using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Local.Tests;

/// <summary>H17 storage checks against the real SQLCipher library and files on disk.</summary>
public sealed class AccountDatabaseFactoryTests : IDisposable
{
    private const string Marker = "synthetic-pending-rsvp";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeKeyStore _keys = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Open_AfterRestartWithSameKey_ReturnsTheSavedRow()
    {
        await WriteMarkerAsync("u01");

        // A new factory shares no state with the first one, as after a process restart.
        await using var reopened = await NewFactory().OpenAsync("u01", Token);

        Assert.Equal(Marker, Scalar(reopened, "SELECT value FROM sample;"));
        Assert.Equal(1, _keys.Saves);
    }

    [Fact]
    public async Task Open_ReportsTheQualifiedSqlCipherVersion()
    {
        await using var connection = await NewFactory().OpenAsync("u01", Token);

        Assert.StartsWith(SqlCipherProvider.ExpectedVersion, (string)Scalar(connection, "PRAGMA cipher_version;")!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Files_WhileOpenAndAfterClose_ContainNoReadableContent()
    {
        await using (var connection = await NewFactory().OpenAsync("u01", Token))
        {
            Write(connection);
            AssertNoPlaintext();
        }

        AssertNoPlaintext();
    }

    [Fact]
    public async Task Open_WithWrongKey_IsRejectedAndLeavesTheStoreReadable()
    {
        await WriteMarkerAsync("u01");
        var name = Assert.Single(_keys.Keys).Key;
        var correct = _keys.Keys[name];
        var before = Hash();

        _keys.Keys[name] = RandomNumberGenerator.GetBytes(32);
        await AssertLockedAsync(StorageLockReason.KeyRejected);

        Assert.Equal(before, Hash());
        _keys.Keys[name] = correct;
        await using var reopened = await NewFactory().OpenAsync("u01", Token);
        Assert.Equal(Marker, Scalar(reopened, "SELECT value FROM sample;"));
    }

    [Fact]
    public async Task ReadingTheFile_WithoutAnyKey_CannotReachTheSchema()
    {
        await WriteMarkerAsync("u01");
        await using var keyless = new SqliteConnection($"Data Source={DatabaseFile()};Mode=ReadOnly;Pooling=False");
        keyless.Open();

        var error = Assert.Throws<SqliteException>(() => Scalar(keyless, "SELECT count(*) FROM sqlite_master;"));

        Assert.Equal(26, error.SqliteErrorCode);
    }

    [Fact]
    public async Task Open_WhenTheKeyIsGone_NeverReplacesTheStoreOrTheKey()
    {
        await WriteMarkerAsync("u01");
        _keys.Keys.Clear();
        var before = Hash();

        await AssertLockedAsync(StorageLockReason.KeyMissing);

        Assert.Equal(before, Hash());
        Assert.Empty(_keys.Keys);
    }

    [Fact]
    public async Task Open_WhileTheDeviceIsLocked_RecoversAfterUnlock()
    {
        await WriteMarkerAsync("u01");
        _keys.IsLocked = true;
        await AssertLockedAsync(StorageLockReason.KeyUnavailable);

        _keys.IsLocked = false;
        await using var reopened = await NewFactory().OpenAsync("u01", Token);

        Assert.Equal(Marker, Scalar(reopened, "SELECT value FROM sample;"));
    }

    [Fact]
    public async Task FirstOpen_WhileTheDeviceIsLocked_CreatesNoFile()
    {
        _keys.IsLocked = true;

        await AssertLockedAsync(StorageLockReason.KeyUnavailable);

        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task Open_WhenAnUnencryptedFileIsInPlace_RefusesIt()
    {
        await WriteMarkerAsync("u01");
        var path = DatabaseFile();
        File.Delete(path);
        await using (var plain = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            plain.Open();
            Write(plain);
        }

        await AssertLockedAsync(StorageLockReason.KeyRejected);
    }

    [Fact]
    public async Task TwoAccounts_HaveSeparateFilesAndKeysAndCannotReadEachOther()
    {
        await WriteMarkerAsync("u01");
        var first = DatabaseFile();
        await using (var other = await NewFactory().OpenAsync("u02", Token))
        {
            Assert.Equal(0L, Scalar(other, "SELECT count(*) FROM sqlite_master;"));
            Write(other);
        }

        var second = Directory.GetFiles(_directory, "*.db").Single(file => file != first);
        Assert.Equal(2, _keys.Keys.Values.Select(Convert.ToHexString).Distinct().Count());

        // Even a file swapped into the other account's place stays unreadable.
        File.Copy(second, first, overwrite: true);
        await AssertLockedAsync(StorageLockReason.KeyRejected);
    }

    [Fact]
    public async Task FileNamesAndErrors_NeverContainTheAccountIdentifier()
    {
        const string account = "sam.pike@example.test";
        await using (await NewFactory().OpenAsync(account, Token))
        {
        }

        _keys.Keys.Clear();
        var error = await Assert.ThrowsAsync<StorageLockedException>(() => NewFactory().OpenAsync(account, Token));

        Assert.DoesNotContain("sam.pike", error.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.All(Directory.GetFiles(_directory), file => Assert.DoesNotContain("sam.pike", file, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ConcurrentFirstOpens_CreateOneKey()
    {
        var factory = NewFactory();

        var connections = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => factory.OpenAsync("u01", Token), Token)));

        foreach (var connection in connections)
        {
            await connection.DisposeAsync();
        }

        Assert.Equal(1, _keys.Saves);
    }

    [Fact]
    public async Task Open_AfterAKeyWasSavedButNoFileWritten_ReusesThatKey()
    {
        await WriteMarkerAsync("u01");
        File.Delete(DatabaseFile());

        await WriteMarkerAsync("u01");

        Assert.Equal(1, _keys.Saves);
    }

    [Fact]
    public void Verify_WhenTheLibraryIsNotTheExpectedRelease_Refuses()
    {
        var error = Assert.Throws<StorageLockedException>(() => SqlCipherProvider.Verify("0.0.0"));

        Assert.Equal(StorageLockReason.ProviderRejected, error.Reason);
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Tests pass constants only.
        command.CommandText = sql;
#pragma warning restore CA2100
        return command.ExecuteScalar();
    }

    private static void Write(SqliteConnection connection) =>
        Scalar(connection, $"CREATE TABLE sample(value TEXT NOT NULL); INSERT INTO sample VALUES('{Marker}');");

    private AccountDatabaseFactory NewFactory() => new(_directory, _keys);

    private async Task WriteMarkerAsync(string account)
    {
        await using var connection = await NewFactory().OpenAsync(account, Token);
        Write(connection);
    }

    private async Task AssertLockedAsync(StorageLockReason reason)
    {
        var error = await Assert.ThrowsAsync<StorageLockedException>(() => NewFactory().OpenAsync("u01", Token));
        Assert.Equal(reason, error.Reason);
    }

    private string DatabaseFile() => Directory.GetFiles(_directory, "*.db").Single();

    private string Hash() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(DatabaseFile())));

    private void AssertNoPlaintext()
    {
        var files = Directory.GetFiles(_directory);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            var bytes = copy.ToArray();
            Assert.Equal(-1, bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Marker)));
            Assert.Equal(-1, bytes.AsSpan().IndexOf("SQLite format 3"u8));
        }
    }
}
