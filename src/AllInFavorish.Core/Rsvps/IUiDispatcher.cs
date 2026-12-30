namespace AllInFavorish.Core.Rsvps;

/// <summary>Runs work on the thread that owns the screen.</summary>
public interface IUiDispatcher
{
    /// <summary>Queues work, or runs it at once when already on that thread.</summary>
    /// <param name="action">The work.</param>
    void Post(Action action);
}
