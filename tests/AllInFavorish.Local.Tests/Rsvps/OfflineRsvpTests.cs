using AllInFavorish.Core.Rsvps;
using AllInFavorish.Local.Rsvps;

namespace AllInFavorish.Local.Tests.Rsvps;

/// <summary>H02 and the client half of H22, on a real encrypted file.</summary>
public sealed class OfflineRsvpTests : IAsyncLifetime
{
    private static readonly Guid Dinner = Guid.Parse("5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d01");
    private static readonly DateTimeOffset SevenPm = new(2027, 1, 8, 19, 0, 0, TimeSpan.FromHours(-5));

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeKeyStore _keys = new();
    private readonly SimulatedRsvpService _service = new(
        new EventSnapshot(Dinner, "Diner", SevenPm, "The Imaginary Bistro", "Alex Example", 1, 7, false, 0, RsvpAnswer.Maybe, 4));

    private RsvpStore _store = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LocalRsvp Shown => _store.Find(Dinner)!;

    public async ValueTask InitializeAsync()
    {
        _store = await OpenAsync();
        _store.Refresh(_service.Current);
    }

    public ValueTask DisposeAsync()
    {
        _store.Dispose();
        Directory.Delete(_directory, recursive: true);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task OfflineChoice_AfterRestart_KeepsItsIdentityAndAddsNothingToTheCount()
    {
        _service.Offline = true;
        var saved = _store.Choose(Dinner, RsvpAnswer.Going);
        Assert.False(await DrainAsync());

        await RestartAsync();

        Assert.Equal(RsvpSyncState.Pending, Shown.State);
        Assert.Equal(RsvpAnswer.Going, Shown.LocalAnswer);
        Assert.Equal(saved.OperationId, Shown.OperationId);
        Assert.Equal(0, Shown.Event.GoingCount);
        Assert.Equal(RsvpAnswer.Maybe, Shown.Event.ConfirmedAnswer);
    }

    [Fact]
    public async Task MovedDinner_NeedsAnExplicitAnswerForTheNewTime()
    {
        var stale = _store.Choose(Dinner, RsvpAnswer.Going);
        _service.MoveTo(SevenPm.AddHours(1));

        await DrainAsync();
        await RestartAsync();

        Assert.Equal(RsvpSyncState.NeedsReview, Shown.State);
        Assert.Equal(SevenPm, Shown.ChosenForStartsAt);
        Assert.Equal(SevenPm.AddHours(1), Shown.Event.StartsAt);
        Assert.Equal(0, _service.Commits);

        await DrainAsync(); // Nothing is resent without a decision.
        Assert.Single(_service.Received);

        var confirmed = _store.Choose(Dinner, RsvpAnswer.Going);
        Assert.NotEqual(stale.OperationId, confirmed.OperationId);
        await DrainAsync();
        AssertConfirmed(RsvpAnswer.Going, version: 5, going: 1);
    }

    [Fact]
    public async Task MovedDinner_LearnedFromARefresh_IsNeverSentWithTheOldTime()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.MoveTo(SevenPm.AddHours(1));

        _store.Refresh(_service.Current);
        await DrainAsync();

        Assert.Equal(RsvpSyncState.NeedsReview, Shown.State);
        Assert.Empty(_service.Received);
    }

    [Fact]
    public async Task LostReply_RetriesTheSameCommandAndCountsOnce()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.LoseNextReply = true;
        Assert.False(await DrainAsync());
        Assert.Equal(RsvpSyncState.Pending, Shown.State);

        await RestartAsync();
        Assert.True(await DrainAsync());

        Assert.Equal(2, _service.Received.Count);
        Assert.Equal(_service.Received[0], _service.Received[1]);
        Assert.Equal(1, _service.Commits);
        AssertConfirmed(RsvpAnswer.Going, version: 5, going: 1);
    }

    [Fact]
    public async Task ChangedPayload_UnderAUsedIdentifier_FailsAndCommitsNothing()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        await DrainAsync();
        var sent = Assert.Single(_service.Received);

        RsvpCommand[] changed =
        [
            sent with { Answer = RsvpAnswer.CantGo },
            sent with { ScheduleRevision = sent.ScheduleRevision + 1 },
            sent with { BaseAnswerVersion = sent.BaseAnswerVersion + 1 },
        ];
        foreach (var command in changed)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => _service.SendAsync(command, Token));
        }

        Assert.Equal(1, _service.Commits);
        AssertConfirmed(RsvpAnswer.Going, version: 5, going: 1);
    }

    [Fact]
    public async Task Suspend_AfterTheCommit_StopsSendingAndResumeCountsOnce()
    {
        using var visible = new CancellationTokenSource();
        var synchronizer = new RsvpSynchronizer(_store, _service);
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.HoldReplies = true;
        var interrupted = synchronizer.DrainAsync(visible.Token);
        Assert.Equal(1, _service.Commits);

        // The app comes back before the interrupted pass has ended.
        var resumed = synchronizer.DrainAsync(Token);
        Assert.Single(_service.Received); // Two passes never send at the same time.
        _service.HoldReplies = false;
        await visible.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => interrupted);
        Assert.True(await resumed);
        Assert.Equal(2, _service.Received.Count);
        Assert.Equal(_service.Received[0], _service.Received[1]);
        Assert.Equal(1, _service.Commits);
        AssertConfirmed(RsvpAnswer.Going, version: 5, going: 1);
    }

    [Fact]
    public async Task Suspended_SendsNothingAndKeepsTheChoice()
    {
        var saved = _store.Choose(Dinner, RsvpAnswer.Going);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new RsvpSynchronizer(_store, _service).DrainAsync(new CancellationToken(canceled: true)));

        Assert.Empty(_service.Received);
        Assert.Equal(saved, Shown);

        // The choice was not frozen, so a later tap still replaces it.
        _store.Choose(Dinner, RsvpAnswer.Maybe);
        await DrainAsync();
        Assert.Equal(RsvpAnswer.Maybe, Assert.Single(_service.Received).Answer);
    }

    [Fact]
    public async Task ChangeOfMind_AfterALostReply_SendsBothInOrder()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.LoseNextReply = true;
        await DrainAsync();

        _store.Choose(Dinner, RsvpAnswer.CantGo);
        Assert.Equal(RsvpAnswer.CantGo, Shown.LocalAnswer);
        await DrainAsync();

        Assert.Equal([RsvpAnswer.Going, RsvpAnswer.Going, RsvpAnswer.CantGo], _service.Received.Select(command => command.Answer));
        AssertConfirmed(RsvpAnswer.CantGo, version: 6, going: 0);
    }

    [Fact]
    public void LateReply_DoesNotEraseANewerTap()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        var sent = _store.TakeNext(new HashSet<Guid>())!;
        var newer = _store.Choose(Dinner, RsvpAnswer.Maybe);
        var reply = new RsvpOutcome.Accepted(_service.Current with { ConfirmedAnswer = RsvpAnswer.Going, AnswerVersion = 5, GoingCount = 1 });

        _store.Complete(sent, reply);
        _store.Complete(sent, reply); // A repeated reply changes nothing.

        Assert.Equal(RsvpSyncState.Pending, Shown.State);
        Assert.Equal(newer.OperationId, Shown.OperationId);
        Assert.Equal(RsvpAnswer.Going, Shown.Event.ConfirmedAnswer);
    }

    [Fact]
    public async Task RapidTaps_BeforeSending_LeaveOnlyTheLatest()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _store.Choose(Dinner, RsvpAnswer.Maybe);
        _store.Choose(Dinner, RsvpAnswer.CantGo);

        await DrainAsync();

        Assert.Equal(RsvpAnswer.CantGo, Assert.Single(_service.Received).Answer);
        AssertConfirmed(RsvpAnswer.CantGo, version: 5, going: 0);
    }

    [Fact]
    public async Task CorrectedTitle_KeepsTheChoice()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.Rename("Dinner");
        _store.Refresh(_service.Current);

        Assert.Equal(RsvpSyncState.Pending, Shown.State);
        await DrainAsync();
        Assert.Equal("Dinner", Shown.Event.Title);
        AssertConfirmed(RsvpAnswer.Going, version: 5, going: 1);
    }

    [Fact]
    public async Task CancelledDinner_SendsNothingAndTakesNoAnswers()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.Cancel();
        _store.Refresh(_service.Current);

        Assert.True(await DrainAsync());

        Assert.Empty(_service.Received);
        Assert.Equal(RsvpSyncState.Confirmed, Shown.State);
        Assert.Throws<InvalidOperationException>(() => _store.Choose(Dinner, RsvpAnswer.Going));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnswerFromAnotherPhone_ShowsBothUntilThePersonDecides(bool keepConfirmed)
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.AnswerElsewhere(RsvpAnswer.CantGo);
        await DrainAsync();
        await RestartAsync();

        Assert.Equal(RsvpSyncState.NeedsReview, Shown.State);
        Assert.Equal(RsvpAnswer.Going, Shown.LocalAnswer);
        Assert.Equal(RsvpAnswer.CantGo, Shown.Event.ConfirmedAnswer);

        if (keepConfirmed)
        {
            _store.KeepConfirmed(Dinner);
            await DrainAsync();
            Assert.Single(_service.Received);
            AssertConfirmed(RsvpAnswer.CantGo, version: 5, going: 0);
        }
        else
        {
            _store.Choose(Dinner, RsvpAnswer.Going);
            _service.LoseNextReply = true;
            await DrainAsync();
            await DrainAsync();
            AssertConfirmed(RsvpAnswer.Going, version: 6, going: 1);
        }
    }

    [Fact]
    public async Task ThirdEditDuringReview_IsShownInsteadOfOverwritten()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.AnswerElsewhere(RsvpAnswer.CantGo);
        await DrainAsync();
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.AnswerElsewhere(RsvpAnswer.Maybe);

        await DrainAsync();

        Assert.Equal(RsvpSyncState.NeedsReview, Shown.State);
        Assert.Equal(RsvpAnswer.Maybe, Shown.Event.ConfirmedAnswer);
        Assert.Equal(2, _service.Commits);
    }

    [Fact]
    public async Task RevokedAccess_RemovesTheEventAndItsQueue()
    {
        _store.Choose(Dinner, RsvpAnswer.Going);
        _service.Revoked = true;

        Assert.True(await DrainAsync());

        Assert.Null(_store.Find(Dinner));
        Assert.Null(_store.TakeNext(new HashSet<Guid>()));
        Assert.Equal(0, _service.Commits);
    }

    [Fact]
    public void List_ReturnsEveryEventEarliestFirst()
    {
        var earlier = _service.Current with { EventId = Guid.NewGuid(), Title = "Lunch", StartsAt = SevenPm.AddDays(-1).ToUniversalTime() };
        _store.Refresh(earlier);
        _store.Choose(Dinner, RsvpAnswer.Going);

        Assert.Equal([earlier, _service.Current], _store.List().Select(item => item.Event));
        Assert.Equal(Shown, _store.List()[1]);
    }

    [Fact]
    public void OlderSnapshot_CannotReplaceANewerOne()
    {
        var old = _service.Current;
        _service.MoveTo(SevenPm.AddHours(1));
        _store.Refresh(_service.Current);

        _store.Refresh(old);

        Assert.Equal(SevenPm.AddHours(1), Shown.Event.StartsAt);
    }

    [Fact]
    public async Task FailedSave_LeavesThePreviousChoiceWhole()
    {
        var first = _store.Choose(Dinner, RsvpAnswer.Going);
        _store.Dispose();
        await using (var connection = await new AccountDatabaseFactory(_directory, _keys).OpenAsync("u01", Token))
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "CREATE TRIGGER fail BEFORE INSERT ON outbox BEGIN SELECT RAISE(ABORT, 'disk full'); END;";
            command.ExecuteNonQuery();
        }

        _store = await OpenAsync();

        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => _store.Choose(Dinner, RsvpAnswer.CantGo));
        Assert.Equal(first, Shown);
    }

    private void AssertConfirmed(RsvpAnswer answer, long version, int going)
    {
        Assert.Equal(RsvpSyncState.Confirmed, Shown.State);
        Assert.Equal(answer, Shown.Event.ConfirmedAnswer);
        Assert.Equal(version, Shown.Event.AnswerVersion);
        Assert.Equal(going, Shown.Event.GoingCount);
        Assert.Equal(_service.Current, Shown.Event);
    }

    private Task<bool> DrainAsync() => new RsvpSynchronizer(_store, _service).DrainAsync(Token);

    private async Task<RsvpStore> OpenAsync() =>
        new(await new AccountDatabaseFactory(_directory, _keys).OpenAsync("u01", Token));

    private async Task RestartAsync()
    {
        _store.Dispose();
        _store = await OpenAsync();
    }
}
