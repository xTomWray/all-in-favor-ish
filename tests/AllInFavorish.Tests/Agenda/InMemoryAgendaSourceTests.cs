using AllInFavorish.Core.Agenda;

namespace AllInFavorish.Tests.Agenda;

public class InMemoryAgendaSourceTests
{
    [Fact]
    public async Task Events_are_returned_earliest_first()
    {
        var later = TestEvents.Dinner with { Id = Guid.NewGuid(), StartsAt = TestEvents.Dinner.StartsAt.AddDays(1) };
        var source = new InMemoryAgendaSource([later, TestEvents.Dinner]);

        var events = await source.GetEventsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([TestEvents.Dinner, later], events);
    }

    [Fact]
    public async Task A_cancelled_request_throws()
    {
        var source = new InMemoryAgendaSource([]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => source.GetEventsAsync(new CancellationToken(canceled: true)));
    }
}
