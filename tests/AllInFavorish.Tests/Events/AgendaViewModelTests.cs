using System.Globalization;
using AllInFavorish.Core.Events;
using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Events;

public sealed class AgendaViewModelTests : IDisposable
{
    private readonly MemoryStore _store = new();
    private readonly SettableTime _time = new();
    private readonly AgendaViewModel _agenda;

    public AgendaViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var repository = new RsvpRepository(_store, new RsvpSynchronizer(_store, new OfflineService()));
        _agenda = new AgendaViewModel(new EventsViewModel(new OpenSession(repository), new DirectDispatcher(), _time), _time);
    }

    public void Dispose() => _agenda.Dispose();

    [Fact]
    public async Task Plans_AreSplitByAnswerAndDay()
    {
        Add("Past, no answer", 3, null);
        Add("Lunch", 10, RsvpAnswer.Going);
        Add("Picnic", 20, null);
        Add("Far away", 90, null);
        Add("Next month", 33, RsvpAnswer.Maybe);
        Add("Later", 60, RsvpAnswer.Going);

        await _agenda.ActivateAsync();

        Assert.Equal(["Picnic", "Far away"], Titles(_agenda.Unanswered));
        Assert.Equal(["Lunch", "Next month"], Titles(_agenda.ComingUp));
        Assert.Equal(["Past, no answer"], Titles(_agenda.Earlier));
        Assert.False(_agenda.IsMonthEmpty);
    }

    [Fact]
    public async Task APlanEarlierToday_IsStillComingUp()
    {
        Add("Breakfast", 4, RsvpAnswer.Going, hour: 8);

        await _agenda.ActivateAsync();

        Assert.Equal(["Breakfast"], Titles(_agenda.ComingUp));
    }

    [Fact]
    public async Task Calendar_StartsOnTheCulturesFirstWeekday()
    {
        await _agenda.ActivateAsync();

        // January 1, 2027 is a Friday.
        Assert.Equal(AgendaViewModel.CellCount, _agenda.Days.Count);
        Assert.Equal(new DateOnly(2027, 1, 1), _agenda.Days[5].Date);
        Assert.False(_agenda.Days[4].IsInMonth);
        Assert.Equal(new DateOnly(2027, 1, 4), Assert.Single(_agenda.Days, day => day.IsToday).Date);

        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        _agenda.NextMonthCommand.Execute(null);
        _agenda.PreviousMonthCommand.Execute(null);
        Assert.Equal(new DateOnly(2027, 1, 1), _agenda.Days[4].Date);
    }

    [Fact]
    public async Task ADay_ShowsAndSpeaksItsMostUrgentPlan()
    {
        Add("Lunch", 10, RsvpAnswer.Going);
        Add("Dinner", 10, null);
        Add("Concert", 11, RsvpAnswer.CantGo);

        await _agenda.ActivateAsync();

        Assert.Equal(DayMark.NeedsAnswer, Day(10).Mark);
        Assert.Equal("!", Day(10).Sign);
        Assert.Equal("Sunday, January 10, 2027; Lunch, going; Dinner, needs your answer", Day(10).Description);
        Assert.Equal(DayMark.CantGo, Day(11).Mark);
        Assert.Equal("Monday, January 4, 2027, today", Day(4).Description);
    }

    [Fact]
    public async Task Arrows_ShowAnotherMonthAndItsPlans()
    {
        Add("Lunch", 10, RsvpAnswer.Going);
        Add("Soup swap", 37, RsvpAnswer.Going);
        await _agenda.ActivateAsync();

        _agenda.NextMonthCommand.Execute(null);
        Assert.Equal("February 2027", _agenda.MonthText);
        Assert.Equal(["Soup swap"], Titles(_agenda.ComingUp));

        _agenda.NextMonthCommand.Execute(null);
        Assert.Equal("No plans on this phone for March 2027.", _agenda.EmptyText);
        Assert.False(_agenda.HasComingUp);
    }

    [Fact]
    public async Task OneTap_HighlightsTheDaysPlans()
    {
        Add("Lunch", 10, RsvpAnswer.Going);
        Add("Dinner", 11, RsvpAnswer.Going);
        await _agenda.ActivateAsync();

        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, 10));

        Assert.Equal(["Lunch"], _agenda.ComingUp.Where(item => item.IsHighlighted).Select(item => item.Event.Title));
        Assert.True(Day(10).IsSelected);
        Assert.EndsWith("; selected", Day(10).Description, StringComparison.Ordinal);
        Assert.False(_agenda.IsAnswering);
    }

    [Theory]
    [InlineData(200, 10, true)]
    [InlineData(600, 10, false)]
    [InlineData(200, 11, false)]
    public async Task ASecondTap_OpensTheAnswersOnlyWhenQuickAndOnTheSameDay(int milliseconds, int secondDay, bool opens)
    {
        Add("Lunch", 10, RsvpAnswer.Going);
        Add("Dinner", 10, null);
        Add("Concert", 11, null);
        await _agenda.ActivateAsync();

        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, 10));
        _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, secondDay));

        Assert.Equal(opens, _agenda.IsAnswering);
        Assert.Equal(opens ? ["Lunch", "Dinner"] : [], Titles(_agenda.Answering));
    }

    [Fact]
    public async Task ADoubleTapOnADayWithoutPlans_OpensNothing()
    {
        Add("Lunch", 10, RsvpAnswer.Going);
        await _agenda.ActivateAsync();

        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, 12));
        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, 12));

        Assert.False(_agenda.IsAnswering);
    }

    [Fact]
    public async Task ANewAnswer_ClosesThePanelAndMovesThePlan()
    {
        Add("Dinner", 10, null);
        await _agenda.ActivateAsync();
        _agenda.OpenAnswerCommand.Execute(_agenda.Unanswered[0]);

        await AnswerAsync(_agenda.Answering[0], RsvpAnswer.Maybe);
        await WaitUntilAsync(() => !_agenda.IsAnswering);

        Assert.Empty(_agenda.Unanswered);
        Assert.Equal(["Dinner"], Titles(_agenda.ComingUp));
        Assert.Equal(DayMark.Maybe, Day(10).Mark);
        Assert.True(_agenda.ComingUp[0].IsPending);
    }

    [Fact]
    public async Task ADayWithMorePlans_StaysOpenAfterOneAnswer()
    {
        Add("Lunch", 10, null);
        Add("Dinner", 10, null);
        await _agenda.ActivateAsync();
        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, 10));
        _agenda.TapDayCommand.Execute(new DateOnly(2027, 1, 10));

        await AnswerAsync(_agenda.Answering[0], RsvpAnswer.Going);
        await WaitUntilAsync(() => _agenda.Unanswered.Count == 1);

        Assert.Equal(2, _agenda.Answering.Count);
    }

    [Fact]
    public async Task ClosingThePanel_LeavesTheListsOwnAnswerWorking()
    {
        Add("Dinner", 10, null);
        await _agenda.ActivateAsync();
        var card = _agenda.Unanswered[0];
        await card.Rsvp.ActivateAsync(card.Event.EventId);

        _agenda.OpenAnswerCommand.Execute(card);
        _agenda.CloseAnswersCommand.Execute(null);

        Assert.NotNull(card.Rsvp.Current);
    }

    [Fact]
    public async Task ACancelledPlan_AsksForNothing()
    {
        Add("Dinner", 10, null, isCancelled: true);
        await _agenda.ActivateAsync();

        Assert.Empty(_agenda.Unanswered);
        Assert.Equal("Cancelled", _agenda.ComingUp[0].AnswerText);
        _agenda.OpenAnswerCommand.Execute(_agenda.ComingUp[0]);
        Assert.False(_agenda.IsAnswering);
    }

    [Fact]
    public async Task ANewDay_ReturnsToTheCurrentMonth()
    {
        await _agenda.ActivateAsync();
        _agenda.NextMonthCommand.Execute(null);

        _time.Now = _time.Now.AddDays(60);
        await _agenda.ActivateAsync();

        Assert.Equal("March 2027", _agenda.MonthText);
    }

    private static IEnumerable<string> Titles(IEnumerable<EventItemViewModel> items) => items.Select(item => item.Event.Title);

    private static async Task AnswerAsync(EventItemViewModel item, RsvpAnswer answer)
    {
        await item.Rsvp.ActivateAsync(item.Event.EventId);
        await item.Rsvp.ChooseCommand.ExecuteAsync(answer);
    }

    private static async Task WaitUntilAsync(Func<bool> done)
    {
        for (var attempt = 0; attempt < 200 && !done(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(done(), "The change was not shown in time.");
    }

    private CalendarDay Day(int day) => _agenda.Days.Single(cell => cell.IsInMonth && cell.Date.Day == day);

    // Day 1 is January 1, 2027. Later days run on into the next months.
    private void Add(string title, int day, RsvpAnswer? answer, int hour = 19, bool isCancelled = false) => _store.Add(new LocalRsvp(
        new EventSnapshot(
            Guid.NewGuid(),
            title,
            new DateTimeOffset(2027, 1, 1, hour, 0, 0, TimeSpan.Zero).AddDays(day - 1),
            "The Example Kitchen",
            "Robin Sample",
            1,
            1,
            isCancelled,
            0,
            answer,
            0),
        RsvpSyncState.Confirmed,
        null,
        null,
        null));

    private sealed class OpenSession(RsvpRepository repository) : IAccountSession
    {
        public Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult<RsvpRepository?>(repository);
    }

    private sealed class MemoryStore : IRsvpStore
    {
        private readonly Lock _gate = new();
        private readonly List<LocalRsvp> _items = [];

        public void Add(LocalRsvp item) => _items.Add(item);

        public LocalRsvp? Find(Guid eventId) => List().FirstOrDefault(item => item.Event.EventId == eventId);

        public IReadOnlyList<LocalRsvp> List()
        {
            lock (_gate)
            {
                return [.. _items.OrderBy(item => item.Event.StartsAt)];
            }
        }

        public LocalRsvp Choose(Guid eventId, RsvpAnswer answer)
        {
            lock (_gate)
            {
                var index = _items.FindIndex(item => item.Event.EventId == eventId);
                return _items[index] = _items[index] with { State = RsvpSyncState.Pending, LocalAnswer = answer };
            }
        }

        public void KeepConfirmed(Guid eventId) => throw new NotSupportedException();

        public void Refresh(EventSnapshot snapshot) => throw new NotSupportedException();

        public void SavePlan(PlanDraft plan) => throw new NotSupportedException();

        public void DeletePlan(Guid planId) => throw new NotSupportedException();

        public RsvpCommand? TakeNext(IReadOnlySet<Guid> skip) => null;

        public void Complete(RsvpCommand command, RsvpOutcome outcome) => throw new NotSupportedException();
    }

    // The same thread can post again while an update runs, as on a screen's thread.
    private sealed class DirectDispatcher : IUiDispatcher
    {
        private readonly Lock _gate = new();

        public void Post(Action action)
        {
            lock (_gate)
            {
                action();
            }
        }
    }

    private sealed class OfflineService : IRsvpService
    {
        public Task<RsvpOutcome> SendAsync(RsvpCommand command, CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }

    private sealed class SettableTime : TimeProvider
    {
        private long _timestamp;

        public DateTimeOffset Now { get; set; } = new(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow() => Now;

        public override long GetTimestamp() => _timestamp;

        public void Advance(TimeSpan time) => _timestamp += time.Ticks;
    }
}
