using System.Globalization;
using AllInFavorish.Core.Agenda;

namespace AllInFavorish.Tests.Agenda;

public class AgendaViewModelTests
{
    [Fact]
    public async Task Loading_shows_the_event_without_a_reply()
    {
        var viewModel = Create(new StubSource(TestEvents.Dinner));

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Equal(TestEvents.Dinner, viewModel.CurrentEvent);
        Assert.True(viewModel.HasEvent);
        Assert.False(viewModel.IsEmpty);
        Assert.Equal(RsvpStatus.NoReply, viewModel.RsvpStatus);
        Assert.Equal("You haven't replied yet", viewModel.RsvpStatusText);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("en-GB")]
    [InlineData("de-DE")]
    public async Task Start_time_uses_the_local_time_zone_and_culture(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.CurrentCulture = culture;
        var viewModel = Create(new StubSource(TestEvents.Dinner), utcOffset: TimeSpan.FromHours(2));

        await viewModel.LoadCommand.ExecuteAsync(null);

        // 23:30 UTC on the 15th is 01:30 on the 16th two hours further east.
        var expected = new DateTime(2030, 1, 16, 1, 30, 0).ToString("f", culture);
        Assert.Equal(expected, viewModel.StartsAtText);
    }

    [Fact]
    public async Task Going_changes_the_visible_status()
    {
        var viewModel = Create(new StubSource(TestEvents.Dinner));
        await viewModel.LoadCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.GoingCommand.Execute(null);

        Assert.Equal(RsvpStatus.Going, viewModel.RsvpStatus);
        Assert.Equal("You're going", viewModel.RsvpStatusText);
        Assert.Contains(nameof(AgendaViewModel.RsvpStatusText), changed);
    }

    [Fact]
    public async Task Going_is_available_only_when_there_is_an_event()
    {
        var viewModel = Create(new StubSource(TestEvents.Dinner));
        Assert.False(viewModel.GoingCommand.CanExecute(null));

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.True(viewModel.GoingCommand.CanExecute(null));
    }

    [Fact]
    public async Task An_empty_agenda_is_reported_only_after_loading()
    {
        var viewModel = Create(new StubSource());
        Assert.False(viewModel.IsEmpty);

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsEmpty);
        Assert.False(viewModel.HasEvent);
        Assert.Equal(string.Empty, viewModel.StartsAtText);
    }

    [Fact]
    public async Task Reloading_the_same_event_keeps_the_reply()
    {
        var source = new StubSource(TestEvents.Dinner);
        var viewModel = Create(source);
        await viewModel.LoadCommand.ExecuteAsync(null);
        viewModel.GoingCommand.Execute(null);

        source.Events = [TestEvents.Dinner with { Title = "Taco night, renamed" }];
        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Taco night, renamed", viewModel.CurrentEvent?.Title);
        Assert.Equal(RsvpStatus.Going, viewModel.RsvpStatus);
    }

    [Fact]
    public async Task A_different_event_starts_without_a_reply()
    {
        var source = new StubSource(TestEvents.Dinner);
        var viewModel = Create(source);
        await viewModel.LoadCommand.ExecuteAsync(null);
        viewModel.GoingCommand.Execute(null);

        source.Events = [TestEvents.Dinner with { Id = Guid.NewGuid() }];
        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Equal(RsvpStatus.NoReply, viewModel.RsvpStatus);
    }

    private static AgendaViewModel Create(IAgendaSource source, TimeSpan utcOffset = default) =>
        new(source, new FixedZoneTimeProvider(utcOffset));

    private sealed class StubSource(params AgendaEvent[] events) : IAgendaSource
    {
        public IReadOnlyList<AgendaEvent> Events { get; set; } = events;

        public Task<IReadOnlyList<AgendaEvent>> GetEventsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Events);
    }

    private sealed class FixedZoneTimeProvider(TimeSpan utcOffset) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test zone", utcOffset, "Test zone", "Test zone");
    }
}
