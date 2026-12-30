using AllInFavorish.Core.Events;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Local;
using AllInFavorish.Local.Rsvps;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Signs in one synthetic account that has one fictional dinner. Debug builds only.</summary>
/// <param name="databases">Opens the encrypted store.</param>
/// <param name="timeProvider">Supplies today's date when the dinner is first created.</param>
internal sealed class DemoSession(AccountDatabaseFactory databases, TimeProvider timeProvider) : IAccountSession, IDisposable
{
    private const string Account = "synthetic-demo-account";
    private static readonly Guid DinnerId = new("0b9a7c52-3f0e-4d53-9a51-6f1f0f5b7d10");

    private readonly SemaphoreSlim _gate = new(1, 1);
    private RsvpStore? _store;
    private RsvpRepository? _repository;

    /// <inheritdoc/>
    public async Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Opening unlocks a key and reads the disk, so it stays off the main thread.
            return _repository ??= await Task.Run(() => CreateAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Closes the store.</summary>
    public void Dispose()
    {
        _store?.Dispose();
        _gate.Dispose();
    }

    private async Task<RsvpRepository> CreateAsync(CancellationToken cancellationToken)
    {
        var connection = await databases.OpenAsync(Account, cancellationToken).ConfigureAwait(false);
        try
        {
            var store = new RsvpStore(connection);
            if (store.Find(DinnerId) is null)
            {
                store.Refresh(CreateDinner());
            }

            _store = store;
            return new RsvpRepository(store, new RsvpSynchronizer(store, new OfflineRsvpService()));
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    // Half past six in the evening, one week after the first launch.
    private EventSnapshot CreateDinner()
    {
        var startsAt = timeProvider.GetLocalNow().Date.AddDays(7).AddHours(18.5);
        return new EventSnapshot(
            DinnerId,
            "Fictional Friends Dinner",
            new DateTimeOffset(startsAt, timeProvider.LocalTimeZone.GetUtcOffset(startsAt)),
            "The Imaginary Bistro",
            "Alex Example",
            EditVersion: 1,
            ScheduleRevision: 1,
            IsCancelled: false,
            GoingCount: 0,
            ConfirmedAnswer: null,
            AnswerVersion: 0);
    }
}
