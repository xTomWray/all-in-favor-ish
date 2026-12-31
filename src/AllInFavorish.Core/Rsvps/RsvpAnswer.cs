namespace AllInFavorish.Core.Rsvps;

/// <summary>An explicit answer to an event. No answer at all is represented by null.</summary>
public enum RsvpAnswer
{
    /// <summary>The person is going.</summary>
    Going = 1,

    /// <summary>The person might go.</summary>
    Maybe = 2,

    /// <summary>The person can't go.</summary>
    CantGo = 3,
}
