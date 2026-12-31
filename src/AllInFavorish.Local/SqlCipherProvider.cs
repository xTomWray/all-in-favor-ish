using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace AllInFavorish.Local;

/// <summary>Selects SQLCipher as the only SQLite library and confirms its identity.</summary>
internal static class SqlCipherProvider
{
    /// <summary>The SQLCipher release this build is qualified against.</summary>
    internal const string ExpectedVersion = "4.22.0";

    private static readonly Lock Gate = new();
    private static bool _registered;

    /// <summary>Loads SQLCipher and rejects ordinary SQLite or another SQLCipher release.</summary>
    /// <param name="expectedVersion">The required version, without the edition suffix.</param>
    /// <exception cref="StorageLockedException">The library is missing or unexpected.</exception>
    internal static void Verify(string expectedVersion = ExpectedVersion)
    {
        try
        {
            Register();

            // An in-memory connection proves which library answers before any file exists.
            using var probe = new SqliteConnection("Data Source=:memory:;Pooling=False");
            probe.Open();
            using var command = probe.CreateCommand();
            command.CommandText = "PRAGMA cipher_version;";
            var actual = command.ExecuteScalar() as string;
            if (actual?.Split(' ')[0] != expectedVersion)
            {
                throw new StorageLockedException(StorageLockReason.ProviderRejected);
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException or TypeInitializationException or SqliteException)
        {
            throw new StorageLockedException(StorageLockReason.ProviderRejected, error);
        }
    }

    private static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }

            if (OperatingSystem.IsIOS())
            {
                NativeLibrary.SetDllImportResolver(typeof(SQLite3Provider_sqlcipher).Assembly, LoadAppleFramework);
            }

            raw.SetProvider(new SQLite3Provider_sqlcipher());
            _registered = true;
        }
    }

    // The provider asks for "sqlcipher", but Apple's package is a framework with another name inside the app.
    private static IntPtr LoadAppleFramework(string name, Assembly assembly, DllImportSearchPath? searchPath) =>
        name == "sqlcipher"
            ? NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "Frameworks", "SQLCipher.framework", "SQLCipher"))
            : IntPtr.Zero;
}
