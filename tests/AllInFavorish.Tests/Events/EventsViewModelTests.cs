using System.Globalization;
using AllInFavorish.Core.Events;
using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Events;

public sealed class EventsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset SevenPm = new(2030, 1, 15, 19, 0, 0, TimeSpan.Zero);

    private readonly ListStore _store = new();
    private readonly StubSession _session = new();
    private readonly EventsViewModel _viewModel;

    public EventsViewModelTests()
    {
        _session.Repository = new RsvpRepository(_store, new RsvpSynchronizer(_store, new OfflineService()));
        _viewModel = new EventsViewModel(_session, new DirectDispatcher(), new PlusTwoHours());
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Agenda_ShowsEveryEventInStoreOrder()
    {
        _store.Items = [Item("Dinner", SevenPm), Item("Picnic", SevenPm.AddDays(1))];

        await _viewModel.ActivateAsync();

        Assert.Equal(EventsState.Ready, _viewModel.State);
        Assert.Equal(["Dinner", "Picnic"], _viewModel.Items.Select(item => item.Event.Title));
        Assert.Equal(string.Empty, _viewModel.StateText);
    }

    [Fact]
    public async Task EventScreen_ShowsOnlyItsEvent()
    {
        var picnic = Item("Picnic", SevenPm.AddDays(1));
        _store.Items = [Item("Dinner", SevenPm), picnic];

        await _viewModel.ActivateAsync(picnic.Event.EventId);

        Assert.Equal("Picnic", Assert.Single(_viewModel.Items).Event.Title);
        Assert.Same(_viewModel.Items[0], _viewModel.First);
    }

    [Fact]
    public async Task EventScreen_SaysWhenItsEventIsGone()
    {
        await _viewModel.ActivateAsync(Guid.NewGuid());

        Assert.Equal(EventsState.Empty, _viewModel.State);
        Assert.Equal("This event is no longer on this phone", _viewModel.StateText);
    }

    [Fact]
    public async Task NobodySignedIn_ShowsAnEmptyAgenda()
    {
        _session.Repository = null;

        await _viewModel.ActivateAsync();

        Assert.Equal(EventsState.Empty, _viewModel.State);
        Assert.Equal("Nothing on your agenda yet", _viewModel.StateText);
    }

    [Fact]
    public async Task AnotherAccount_ReplacesTheItemOfAnEventThatBothCanSee()
    {
        var dinner = Item("Dinner", SevenPm);
        _store.Items = [dinner];
        await _viewModel.ActivateAsync();
        var first = Assert.Single(_viewModel.Items);
        _viewModel.Deactivate();

        var other = new ListStore { Items = [dinner] };
        _session.Repository = new RsvpRepository(other, new RsvpSynchronizer(other, new OfflineService()));
        await _viewModel.ActivateAsync();

        // The old item would send answers to the first account's store.
        Assert.NotSame(first, Assert.Single(_viewModel.Items));
    }

    [Fact]
    public async Task LockedStorage_IsShownAndRetryOpensIt()
    {
        _store.Items = [Item("Dinner", SevenPm)];
        _session.Failure = new IOException("locked");
        await _viewModel.ActivateAsync();
        Assert.Equal(EventsState.Locked, _viewModel.State);
        Assert.True(_viewModel.IsNotReady);

        _session.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);

        Assert.Equal(EventsState.Ready, _viewModel.State);
        Assert.Single(_viewModel.Items);
    }

    [Fact]
    public async Task Retry_ReplacesAnAttemptThatHangs()
    {
        _store.Items = [Item("Dinner", SevenPm)];
        _session.Hang = true;
        var hanging = _viewModel.ActivateAsync();
        Assert.True(_viewModel.IsLoading);
        Assert.True(_viewModel.RetryCommand.CanExecute(null));

        _session.Hang = false;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        await hanging;

        Assert.Equal(EventsState.Ready, _viewModel.State);
    }

    [Fact]
    public async Task AChange_UpdatesAnEventInPlace()
    {
        var dinner = Item("Dinner", SevenPm);
        var picnic = Item("Picnic", SevenPm.AddDays(1));
        _store.Items = [dinner, picnic];
        await _viewModel.ActivateAsync();
        var card = _viewModel.Items[0];

        // The dinner moves to after the picnic, and gets a new title.
        _store.Items = [picnic, dinner with { Event = dinner.Event with { Title = "Late dinner", StartsAt = SevenPm.AddDays(2) } }];
        await _session.Repository!.SyncAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => _viewModel.Items[1].Event.Title == "Late dinner");

        Assert.Same(card, _viewModel.Items[1]);
        Assert.Equal("Picnic", _viewModel.First?.Event.Title);
    }

    [Fact]
    public async Task ARemovedEvent_LeavesTheAgenda()
    {
        var dinner = Item("Dinner", SevenPm);
        _store.Items = [dinner, Item("Picnic", SevenPm.AddDays(1))];
        await _viewModel.ActivateAsync();

        _store.Items = [dinner];
        await _session.Repository!.SyncAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => _viewModel.Items.Count == 1);

        Assert.Equal("Dinner", _viewModel.Items[0].Event.Title);
    }

    [Fact]
    public async Task AClosedScreen_IgnoresChangesAndKeepsItsEvents()
    {
        _store.Items = [Item("Dinner", SevenPm)];
        await _viewModel.ActivateAsync();
        _viewModel.Deactivate();
        var reads = _store.Reads;

        _store.Items = [];
        await _session.Repository!.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(reads, _store.Reads);
        Assert.Single(_viewModel.Items);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task StartTime_UsesTheLocalTimeZoneAndCulture(string cultureName)
    {
        var culture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
        _store.Items = [Item("Dinner", SevenPm.AddHours(4))];

        await _viewModel.ActivateAsync();

        // 23:00 UTC on the 15th is 01:00 on the 16th two hours further east.
        var expected = new DateTime(2030, 1, 16, 1, 0, 0).ToString("f", culture);
        Assert.Equal(expected, _viewModel.First?.StartsAtText);
    }

    [Theory]
    [InlineData("The Example Kitchen", "1 Sample Street", true)]
    [InlineData("", "1 Sample Street", true)]
    [InlineData("The Example Kitchen", "", true)]
    [InlineData("", "", false)]
    public async Task SharedText_HasOnlyTheNameTheTimeAndThePlace(string venue, string address, bool hasPlace)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var dinner = Item("Dinner", SevenPm);
        _store.Items = [dinner with { Event = dinner.Event with { Venue = venue, Address = address, Notes = "Bring cake", GoingCount = 4 } }];

        await _viewModel.ActivateAsync();

        var shown = _viewModel.First!;
        string[] expected = [.. new[] { "Dinner", shown.StartsAtText, venue, address }.Where(line => line.Length > 0)];
        Assert.Equal(expected, shown.ShareText.Split(Environment.NewLine));
        Assert.Equal(hasPlace, shown.HasPlace);
    }

    private static LocalRsvp Item(string title, DateTimeOffset startsAt) => new(
        new EventSnapshot(Guid.NewGuid(), title, startsAt, "The Example Kitchen", "Robin Sample", 1, 1, false, 0, null, 0),
        RsvpSyncState.Confirmed,
        null,
        null,
        null);

    private static async Task WaitUntilAsync(Func<bool> done)
    {
        for (var attempt = 0; attempt < 200 && !done(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(done(), "The change was not shown in time.");
    }

    private sealed class StubSession : IAccountSession
    {
        public RsvpRepository? Repository { get; set; }

        public Exception? Failure { get; set; }

        public bool Hang { get; set; }

        public async Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken)
        {
            if (Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Failure is null ? Repository : throw Failure;
        }
    }

    private sealed class ListStore : IRsvpStore
    {
        private int _reads;

        public IReadOnlyList<LocalRsvp> Items { get; set; } = [];

        public int Reads => _reads;

        public LocalRsvp? Find(Guid eventId) => List().FirstOrDefault(item => item.Event.EventId == eventId);

        public IReadOnlyList<LocalRsvp> List()
        {
            Interlocked.Increment(ref _reads);
            return Items;
        }

        public LocalRsvp Choose(Guid eventId, RsvpAnswer answer) => throw new NotSupportedException();

        public void KeepConfirmed(Guid eventId) => throw new NotSupportedException();

        public void Refresh(EventSnapshot snapshot) => throw new NotSupportedException();

        public void SavePlan(PlanDraft plan) => throw new NotSupportedException();

        public void DeletePlan(Guid planId) => throw new NotSupportedException();

        public RsvpCommand? TakeNext(IReadOnlySet<Guid> skip) => null;

        public void Complete(RsvpCommand command, RsvpOutcome outcome) => throw new NotSupportedException();
    }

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

    private sealed class PlusTwoHours : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test zone", TimeSpan.FromHours(2), "Test zone", "Test zone");
    }
}
