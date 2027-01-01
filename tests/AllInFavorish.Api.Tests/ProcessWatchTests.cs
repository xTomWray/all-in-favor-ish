using System.Diagnostics;
using AllInFavorish.Api.Development;
using Microsoft.Extensions.Hosting;

namespace AllInFavorish.Api.Tests;

public sealed class ProcessWatchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EndOfTheProcess_StopsTheServer()
    {
        using var lifetime = new StubLifetime();
        using var process = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true })!;
        using var watch = new ProcessWatch(process.Id, lifetime);

        await watch.StartAsync(Token);

        await lifetime.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(60), Token);
    }

    [Fact]
    public async Task RunningProcess_KeepsTheServer()
    {
        using var lifetime = new StubLifetime();
        using var watch = new ProcessWatch(Environment.ProcessId, lifetime);

        await watch.StartAsync(Token);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Token);

        Assert.False(lifetime.Stopped.Task.IsCompleted);
        await watch.StopAsync(Token);
    }

    private sealed class StubLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _never = new();

        public TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken ApplicationStarted => _never.Token;

        public CancellationToken ApplicationStopping => _never.Token;

        public CancellationToken ApplicationStopped => _never.Token;

        public void StopApplication() => Stopped.TrySetResult();

        public void Dispose() => _never.Dispose();
    }
}
