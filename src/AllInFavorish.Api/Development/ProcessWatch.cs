using System.Diagnostics;

namespace AllInFavorish.Api.Development;

/// <summary>Stops the server when the process that needs it is gone, even when that process was killed.</summary>
/// <param name="processId">The process to watch.</param>
/// <param name="lifetime">Stops the server.</param>
internal sealed class ProcessWatch(int processId, IHostApplicationLifetime lifetime) : BackgroundService
{
    /// <summary>The configuration value with the identifier of the process.</summary>
    public const string Setting = "StopWithProcess";

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            await process.WaitForExitAsync(stoppingToken);
        }
        catch (ArgumentException)
        {
            // It has already ended.
        }

        lifetime.StopApplication();
    }
}
