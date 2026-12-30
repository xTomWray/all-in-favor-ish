namespace AllInFavorish.Core.Events;

/// <summary>What a screen of events can show right now.</summary>
public enum EventsState
{
    /// <summary>The first read has not finished.</summary>
    Loading,

    /// <summary>There is at least one event.</summary>
    Ready,

    /// <summary>Reading worked and found nothing.</summary>
    Empty,

    /// <summary>The saved events could not be opened or read. They are still on the phone.</summary>
    Locked,
}
