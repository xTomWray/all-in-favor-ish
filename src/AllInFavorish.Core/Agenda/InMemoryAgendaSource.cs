namespace AllInFavorish.Core.Agenda;

/// <summary>An <see cref="IAgendaSource"/> that serves a fixed set of events from memory.</summary>
/// <param name="events">The events to serve, in any order.</param>
public sealed class InMemoryAgendaSource(IEnumerable<AgendaEvent> events) : IAgendaSource
{
    private readonly IReadOnlyList<AgendaEvent> _events = [.. events.OrderBy(e => e.StartsAt)];

    /// <inheritdoc />
    public Task<IReadOnlyList<AgendaEvent>> GetEventsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_events);
    }
}
