using AllInFavorish.Local;
using Microsoft.Data.Sqlite;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Proves on a real device that SQLCipher is packaged and that a store survives a restart.</summary>
/// <remarks>Debug builds only. It uses a separate synthetic account and prints a count, never a key. The
/// console is used because the debug logger stays silent unless a debugger is attached.</remarks>
internal static class StorageCheck
{
    private const string Account = "synthetic-storage-check";

    /// <summary>Adds one row to an encrypted store and prints how many earlier runs it can still read.</summary>
    /// <param name="services">The application's services.</param>
    /// <returns>A task that completes after the result is printed. It never throws.</returns>
    public static async Task RunAsync(IServiceProvider services)
    {
        try
        {
            string file;
            object? version;
            object? runs;
            var connection = await services.GetRequiredService<AccountDatabaseFactory>().OpenAsync(Account);
            await using (connection)
            {
                file = connection.DataSource;
                version = Scalar(connection, "PRAGMA cipher_version;");
                Scalar(connection, "CREATE TABLE IF NOT EXISTS run(id INTEGER PRIMARY KEY);");
                Scalar(connection, "INSERT INTO run DEFAULT VALUES;");
                runs = Scalar(connection, "SELECT count(*) FROM run;");
            }

            Console.WriteLine(
                $"AifStorageCheck: PASS cipher={version} runs={runs} keyless-read-refused={IsRefusedWithoutKey(file)}");
        }
        catch (Exception error)
        {
            Console.WriteLine($"AifStorageCheck: FAIL {error}");
        }
    }

    private static bool IsRefusedWithoutKey(string file)
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        try
        {
            Scalar(connection, "SELECT count(*) FROM sqlite_master;");
            return false;
        }
        catch (SqliteException error) when (error.SqliteErrorCode == 26)
        {
            return true;
        }
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every caller passes a constant.
        command.CommandText = sql;
#pragma warning restore CA2100
        return command.ExecuteScalar();
    }
}
