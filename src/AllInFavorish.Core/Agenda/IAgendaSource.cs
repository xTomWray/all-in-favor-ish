namespace AllInFavorish.Core.Agenda;

/// <summary>Supplies the events shown on the agenda.</summary>
public interface IAgendaSource
{
    /// <summary>Gets the events on the agenda, earliest first.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The events, or an empty list when there are none.</returns>
    Task<IReadOnlyList<AgendaEvent>> GetEventsAsync(CancellationToken cancellationToken = default);
}
