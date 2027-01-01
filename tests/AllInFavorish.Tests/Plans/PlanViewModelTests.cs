using AllInFavorish.Core.Events;
using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Tests.Rsvps;

namespace AllInFavorish.Tests.Plans;

public sealed class PlanViewModelTests
{
    private static readonly LocalRsvp Picnic = new(
        new EventSnapshot(
            Guid.NewGuid(),
            "Picnic",
            new DateTimeOffset(2030, 6, 1, 17, 30, 0, TimeSpan.Zero),
            "The Imaginary Park",
            "You",
            1,
            1,
            false,
            1,
            RsvpAnswer.Going,
            1,
            "Bring a blanket",
            IsOnlyHere: true,
            "1 Example Street"),
        RsvpSyncState.Confirmed,
        null,
        null,
        null);

    private readonly FakeRsvpStore _store = new(Picnic);
    private readonly Session _session = new();
    private readonly PlanViewModel _viewModel;
    private int _changes;

    public PlanViewModelTests()
    {
        _session.Repository = new RsvpRepository(_store, new RsvpSynchronizer(_store, new NoService()));
        _session.Repository.Changed += (_, _) => _changes++;
        _viewModel = new PlanViewModel(_session, new Clock());
    }

    [Fact]
    public async Task NewPlan_StartsTomorrowEveningAndIsSavedInLocalTime()
    {
        await _viewModel.OpenAsync(null);
        Assert.Equal("New plan", _viewModel.Heading);
        Assert.False(_viewModel.DeleteCommand.CanExecute(null));
        _viewModel.Title = "  Movie night ";

        await _viewModel.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(_store.SavedPlans);
        Assert.Equal("Movie night", saved.Title);

        // It is already 1 March where the person is.
        Assert.Equal(new DateTimeOffset(2030, 3, 2, 19, 0, 0, TimeSpan.FromHours(2)), saved.StartsAt);
        Assert.Equal(PlanResult.Saved, _viewModel.Result);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task SavedPlan_IsShownInLocalTimeAndKeepsItsIdentity()
    {
        await _viewModel.OpenAsync(Picnic.Event.EventId);
        Assert.Equal("Edit plan", _viewModel.Heading);
        Assert.Equal(new TimeSpan(20, 30, 0), _viewModel.Time);
        _viewModel.Venue = string.Empty;

        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(
            new PlanDraft(Picnic.Event.EventId, "Picnic", Picnic.Event.StartsAt, string.Empty, "Bring a blanket", "1 Example Street"),
            Assert.Single(_store.SavedPlans));
    }

    [Fact]
    public async Task PlanWithoutAName_IsNotSaved()
    {
        await _viewModel.OpenAsync(null);
        _viewModel.Title = " ";

        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Give your plan a name.", _viewModel.ErrorText);
        Assert.Empty(_store.SavedPlans);
        Assert.Equal(PlanResult.None, _viewModel.Result);
    }

    [Theory]
    [InlineData(2030, 3, 31, "skip")]
    [InlineData(2030, 10, 27, "twice")]
    public async Task TimeThatTheClockChangeMakesUnclear_IsNotSaved(int year, int month, int day, string reason)
    {
        await _viewModel.OpenAsync(null);
        _viewModel.Title = "Night walk";
        _viewModel.Date = new DateTime(year, month, day);
        _viewModel.Time = new TimeSpan(3, 30, 0);

        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Contains(reason, _viewModel.ErrorText, StringComparison.Ordinal);
        Assert.Empty(_store.SavedPlans);
    }

    [Fact]
    public async Task FailedSave_KeepsWhatWasTypedAndCanBeRepeated()
    {
        await _viewModel.OpenAsync(null);
        _viewModel.Title = "Movie night";
        _store.FailSaves = true;
        await _viewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Your plan wasn't saved. Try again.", _viewModel.ErrorText);
        Assert.Equal("Movie night", _viewModel.Title);

        _store.FailSaves = false;
        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.False(_viewModel.HasError);
        Assert.Equal(PlanResult.Saved, _viewModel.Result);
    }

    [Fact]
    public async Task Delete_RemovesThePlan()
    {
        await _viewModel.OpenAsync(Picnic.Event.EventId);

        await _viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(Picnic.Event.EventId, Assert.Single(_store.DeletedPlans));
        Assert.Equal(PlanResult.Deleted, _viewModel.Result);
        Assert.Equal(1, _changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PlanThatCantBeRead_IsNeverOverwritten(bool locked)
    {
        _session.Failure = locked ? new IOException("locked") : null;
        _store.Item = Picnic with { Event = Picnic.Event with { IsOnlyHere = false } };
        await _viewModel.OpenAsync(Picnic.Event.EventId);
        Assert.True(_viewModel.HasError);
        Assert.False(_viewModel.IsExisting);

        _session.Failure = null;
        _viewModel.Title = "Something else";
        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.NotEqual(Picnic.Event.EventId, Assert.Single(_store.SavedPlans).PlanId);
    }

    private sealed class Session : IAccountSession
    {
        public RsvpRepository? Repository { get; set; }

        public Exception? Failure { get; set; }

        public Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken) =>
            Failure is null ? Task.FromResult(Repository) : Task.FromException<RsvpRepository?>(Failure);
    }

    private sealed class NoService : IRsvpService
    {
        public Task<RsvpOutcome> SendAsync(RsvpCommand command, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    // Helsinki changes its clocks at 03:00 in March and at 04:00 in October.
    private sealed class Clock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Helsinki");

        public override DateTimeOffset GetUtcNow() => new(2030, 2, 28, 23, 0, 0, TimeSpan.Zero);
    }
}
