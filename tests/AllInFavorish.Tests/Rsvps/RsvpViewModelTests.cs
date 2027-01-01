using System.Collections.Concurrent;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Rsvps;

/// <summary>H23: one shared RSVP control, tested without a device.</summary>
public sealed class RsvpViewModelTests
{
    private static readonly Guid Dinner = Guid.Parse("5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d01");
    private static readonly DateTimeOffset SevenPm = new(2027, 1, 8, 19, 0, 0, TimeSpan.Zero);

    private readonly FakeRsvpStore _store = new(new LocalRsvp(
        new EventSnapshot(Dinner, "Dinner", SevenPm, "The Imaginary Bistro", "Alex Example", 1, 1, false, 0, null, 0),
        RsvpSyncState.Confirmed, null, null, null));

    private readonly QueueDispatcher _screen = new();
    private readonly RsvpRepository _repository;

    public RsvpViewModelTests() =>
        _repository = new RsvpRepository(_store, new RsvpSynchronizer(_store, new UnusedService()));

    [Fact]
    public async Task OneTap_ShowsPendingInBothViewsFromOneSavedChoice()
    {
        var agenda = await OpenAsync();
        var detail = await OpenAsync();

        await agenda.ChooseCommand.ExecuteAsync(RsvpAnswer.Going);
        await SettleAsync(() => agenda.Current?.State == RsvpSyncState.Pending && detail.Current?.State == RsvpSyncState.Pending);

        Assert.Equal(1, _store.Choices);
        Assert.Equal("You're going · Sends when you're online", agenda.StatusText);
        Assert.Equal(agenda.StatusText, detail.StatusText);
        Assert.Equal("0 going", detail.GoingCountText);
        Assert.Equal((true, false, false), (detail.IsGoing, detail.IsMaybe, detail.IsCantGo));
    }

    [Fact]
    public async Task OneChange_UpdatesAnActiveViewOnceAndAClosedViewNever()
    {
        var open = await OpenAsync();
        var closed = await OpenAsync();
        closed.Deactivate();
        var updates = 0;
        open.PropertyChanged += (_, change) => updates += change.PropertyName == nameof(RsvpViewModel.Current) ? 1 : 0;
        closed.PropertyChanged += (_, _) => Assert.Fail("A closed view was updated.");

        await open.ChooseCommand.ExecuteAsync(RsvpAnswer.Maybe);
        await SettleAsync(() => open.Current?.LocalAnswer == RsvpAnswer.Maybe);
        Assert.True(open.IsMaybe);
        await _repository.SyncAsync(TestContext.Current.CancellationToken); // Announces a change with the same content.
        await SettleAsync(() => true);

        Assert.Equal(1, updates);
        Assert.Null(closed.Current);
    }

    [Fact]
    public async Task ClosedViews_AreReleasedWhileTheRepositoryLives()
    {
        var closed = new List<WeakReference>();
        for (var visit = 0; visit < 30; visit++)
        {
            closed.Add(await VisitAsync());
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // The runtime may still hold the last visit's completed state machine.
        Assert.InRange(closed.Count(view => view.IsAlive), 0, 1);
        GC.KeepAlive(_repository);
    }

    [Fact]
    public async Task LateRead_AfterLeaving_CannotRepopulateTheScreen()
    {
        _store.ReadsAllowed.Reset();
        var view = NewView();
        var opening = view.ActivateAsync(Dinner);
        view.Deactivate();
        _store.ReadsAllowed.Set();

        await opening;
        _screen.RunAll();

        Assert.Null(view.Current);
    }

    [Fact]
    public async Task QueuedUpdate_RunAfterLeaving_IsIgnored()
    {
        var view = NewView();
        await view.ActivateAsync(Dinner); // The update is queued for the screen and has not run yet.

        view.Deactivate();
        _screen.RunAll();

        Assert.Null(view.Current);
    }

    [Fact]
    public async Task LeavingDuringASave_KeepsTheSavedChoice()
    {
        var view = await OpenAsync();
        _store.SavesAllowed.Reset();
        var saving = view.ChooseCommand.ExecuteAsync(RsvpAnswer.Going);
        Assert.True(view.ChooseCommand.IsRunning);

        view.Deactivate();
        _store.SavesAllowed.Set();
        await saving;
        _screen.RunAll();

        Assert.Equal(1, _store.Choices);
        Assert.Null(view.Current);
        var reopened = await OpenAsync();
        Assert.Equal(RsvpSyncState.Pending, reopened.Current?.State);
    }

    [Fact]
    public async Task SecondTap_DuringASave_IsKeptAndSavedLast()
    {
        var view = await OpenAsync();
        _store.SavesAllowed.Reset();
        var first = view.ChooseCommand.ExecuteAsync(RsvpAnswer.Going);
        Assert.True(view.ChooseCommand.CanExecute(RsvpAnswer.Maybe)); // A disabled button would ignore the tap.
        var second = view.ChooseCommand.ExecuteAsync(RsvpAnswer.Maybe);
        var third = view.ChooseCommand.ExecuteAsync(RsvpAnswer.CantGo);

        _store.SavesAllowed.Set();
        await Task.WhenAll(first, second, third);

        Assert.Equal([RsvpAnswer.Going, RsvpAnswer.Maybe, RsvpAnswer.CantGo], _store.Answers);
        await SettleAsync(() => view.IsCantGo);
    }

    [Fact]
    public async Task FailedSave_OvertakenByANewerTap_ShowsNoError()
    {
        var view = await OpenAsync();
        _store.FailNextSave = true;
        _store.SavesAllowed.Reset();
        var first = view.ChooseCommand.ExecuteAsync(RsvpAnswer.Going);
        var second = view.ChooseCommand.ExecuteAsync(RsvpAnswer.Maybe);

        _store.SavesAllowed.Set();
        await Task.WhenAll(first, second);

        await SettleAsync(() => view.IsMaybe);
        Assert.Null(view.ErrorText);
    }

    [Fact]
    public async Task FailedSave_SaysSoAndCanBeRetried()
    {
        var view = await OpenAsync();
        _store.FailSaves = true;
        await view.ChooseCommand.ExecuteAsync(RsvpAnswer.Going);
        _screen.RunAll();

        Assert.Equal("Your answer wasn't saved. Try again.", view.ErrorText);
        Assert.True(view.HasError);
        Assert.Equal("You haven't replied yet", view.StatusText);
        Assert.False(view.ChooseCommand.IsRunning);

        _store.FailSaves = false;
        await view.ChooseCommand.ExecuteAsync(RsvpAnswer.Going);
        await SettleAsync(() => view.Current?.State == RsvpSyncState.Pending);
        Assert.Null(view.ErrorText);
        Assert.False(view.HasError);
    }

    [Fact]
    public async Task MovedEvent_AsksAboutTheNewTimeAndCanKeepTheConfirmedAnswer()
    {
        _store.Item = new LocalRsvp(
            _store.Item.Event with { StartsAt = SevenPm.AddHours(1), ScheduleRevision = 2 },
            RsvpSyncState.NeedsReview, RsvpAnswer.Going, Guid.NewGuid(), SevenPm);
        var view = await OpenAsync();

        Assert.True(view.NeedsReview);
        Assert.False(view.IsGoing); // Nothing is highlighted until the person decides.
        Assert.Contains("moved from", view.StatusText, StringComparison.Ordinal);

        await view.KeepConfirmedCommand.ExecuteAsync(null);
        await SettleAsync(() => !view.NeedsReview);
        Assert.False(view.KeepConfirmedCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancelledEvent_TakesNoAnswer()
    {
        _store.Refresh(_store.Item.Event with { IsCancelled = true });
        var view = await OpenAsync();

        Assert.False(view.ChooseCommand.CanExecute(RsvpAnswer.Going));
        Assert.Equal("This event is cancelled", view.StatusText);
    }

    private RsvpViewModel NewView() => new(_repository, _screen, new UtcTime());

    private async Task<RsvpViewModel> OpenAsync()
    {
        var view = NewView();
        await view.ActivateAsync(Dinner);
        _screen.RunAll();
        Assert.NotNull(view.Current);
        return view;
    }

    private async Task<WeakReference> VisitAsync()
    {
        var view = await OpenAsync();
        view.Deactivate();
        return new WeakReference(view);
    }

    private async Task SettleAsync(Func<bool> done)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            _screen.RunAll();
            if (done())
            {
                await Task.Delay(20, TestContext.Current.CancellationToken); // Let an unwanted extra update show itself.
                _screen.RunAll();
                return;
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail("The screen never reached the expected state.");
    }

    private sealed class QueueDispatcher : IUiDispatcher
    {
        private readonly ConcurrentQueue<Action> _queue = new();

        public void Post(Action action) => _queue.Enqueue(action);

        public void RunAll()
        {
            while (_queue.TryDequeue(out var action))
            {
                action();
            }
        }
    }

    private sealed class UtcTime : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class UnusedService : IRsvpService
    {
        public Task<RsvpOutcome> SendAsync(RsvpCommand command, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
