using System.ComponentModel;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace AllInFavorish.Api.Development;

/// <summary>Runs Amazon's DynamoDB Local as a child process. It needs Java 17 or later, and no AWS account.</summary>
/// <remarks>
/// The program is downloaded once, and used only when its hash matches. It has no password, and no option to refuse other
/// computers, so only a firewall keeps them out. It must never hold real people's data.
/// </remarks>
/// <param name="options">Says how to run it.</param>
internal sealed class LocalDatabase(IOptions<LocalDatabaseOptions> options) : IDisposable
{
    // DynamoDB Local 3.3.2. To upgrade, change the date and the hash, which is published at the same address plus ".sha256".
    private const string Release = "dynamodb_local_2026-10-14";
    private const string Source = $"https://s3.us-west-2.amazonaws.com/dynamodb-local/v2.x/{Release}.tar.gz";
    private const string Hash = "7a94eb65f81aee270738751a4e5e3e6a7ad02a5d25194f55b83e08ec2ba6342b";
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private Process? _process;
    private string? _data;
    private Uri? _address;

    /// <summary>Gets the address at which this computer reaches the database.</summary>
    /// <exception cref="InvalidOperationException">It has not been started.</exception>
    public Uri Address => _address ?? throw new InvalidOperationException("The local database has not been started.");

    /// <summary>Starts the database and waits until it answers.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes when the database can be used.</returns>
    /// <exception cref="InvalidOperationException">The database can't run on this computer. The message says why.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
            "AllInFavorish",
            "dynamodb");
        var program = await InstallAsync(folder, cancellationToken);
        var port = FreePort();
        var start = new ProcessStartInfo(FindJava())
        {
            WorkingDirectory = program,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
            { "-Djava.library.path=DynamoDBLocal_lib", "-jar", "DynamoDBLocal.jar", "-disableTelemetry", "-sharedDb", "-port", $"{port}" })
        {
            start.ArgumentList.Add(argument);
        }

        if (options.Value.InMemory)
        {
            start.ArgumentList.Add("-inMemory");
        }
        else
        {
            _data = Path.GetFullPath(options.Value.DataFolder ?? Path.Combine(folder, "data"));
            Directory.CreateDirectory(_data);
            start.ArgumentList.Add("-dbPath");
            start.ArgumentList.Add(_data);
        }

        var output = new List<string>();
        try
        {
            _process = Process.Start(start)!;
        }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException("Install Java 17 or later, and set JAVA_HOME. DynamoDB Local needs it.", error);
        }

        // Both streams are read all the time, because a full one would block the database.
        _process.OutputDataReceived += (_, line) => Keep(line.Data);
        _process.ErrorDataReceived += (_, line) => Keep(line.Data);
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        await WaitAsync(port, output, cancellationToken);
        _address = new Uri($"http://127.0.0.1:{port}");

        void Keep(string? line)
        {
            lock (output)
            {
                if (line is not null && output.Count < 50)
                {
                    output.Add(line);
                }
            }
        }
    }

    /// <summary>Stops the database, and returns once its files are closed.</summary>
    /// <remarks>The host and its services may both call this at the same moment. The second call waits for the first.</remarks>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_process is not { } process)
            {
                return;
            }

            if (!process.HasExited)
            {
                WaitForLastWrite();
                process.Kill(entireProcessTree: true);
                process.WaitForExit(TimeSpan.FromSeconds(10));
            }

            process.Dispose();
            _process = null;
        }
    }

    private static async Task<string> InstallAsync(string folder, CancellationToken cancellationToken)
    {
        var program = Path.Combine(folder, Release);
        if (Directory.Exists(program))
        {
            return program;
        }

        Directory.CreateDirectory(folder);
        var mine = Path.Combine(folder, $"{Release}.{Guid.NewGuid():N}");
        var archive = mine + ".tar.gz";
        try
        {
            using (var http = new HttpClient())
            await using (var file = File.Create(archive))
            {
                await using var download = await http.GetStreamAsync(new Uri(Source), cancellationToken);
                await download.CopyToAsync(file, cancellationToken);
            }

            await using (var file = File.OpenRead(archive))
            {
                var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken));
                if (hash != Hash)
                {
                    throw new InvalidOperationException($"DynamoDB Local was not installed, because its hash is {hash}.");
                }

                file.Position = 0;
                Directory.CreateDirectory(mine);
                await using var unpacked = new GZipStream(file, CompressionMode.Decompress);
                await TarFile.ExtractToDirectoryAsync(unpacked, mine, overwriteFiles: false, cancellationToken);
            }

            // The folder gets its real name only when it is complete, so an interrupted start can't leave half a program.
            try
            {
                Directory.Move(mine, program);
            }
            catch (IOException) when (Directory.Exists(program))
            {
                // Another server on this computer was quicker.
                Directory.Delete(mine, recursive: true);
            }

            return program;
        }
        finally
        {
            File.Delete(archive);
        }
    }

    private static string FindJava()
    {
        var name = OperatingSystem.IsWindows() ? "java.exe" : "java";
        return Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } home ? Path.Combine(home, "bin", name) : name;
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    // DynamoDB Local answers a write a few milliseconds before its file has it. Until then SQLite keeps a journal, and the
    // next start would use that to undo a write that was already confirmed.
    private void WaitForLastWrite()
    {
        var watch = Stopwatch.StartNew();
        while (_data is not null && Directory.EnumerateFiles(_data, "*-journal").Any() && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Thread.Sleep(10);
        }
    }

    private async Task WaitAsync(int port, List<string> output, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
                return;
            }
            catch (SocketException) when (!_process!.HasExited && watch.Elapsed < StartLimit)
            {
                await Task.Delay(100, cancellationToken);
            }
            catch (SocketException error)
            {
                string log;
                lock (output)
                {
                    log = string.Join(Environment.NewLine, output);
                }

                throw new InvalidOperationException(
                    $"DynamoDB Local did not start. It needs Java 17 or later.{Environment.NewLine}{log}", error);
            }
        }
    }
}
