using System.Globalization;

namespace AllInFavorish.Core.Events;

/// <summary>What a day in the calendar says about its plans. The highest value of a day's plans is shown.</summary>
public enum DayMark
{
    /// <summary>The day has no plans.</summary>
    None,

    /// <summary>The day only has plans that are cancelled, or that passed without an answer.</summary>
    Plan,

    /// <summary>The person can't go to any of the day's plans.</summary>
    CantGo,

    /// <summary>The person might go.</summary>
    Maybe,

    /// <summary>The person is going.</summary>
    Going,

    /// <summary>At least one plan waits for an answer.</summary>
    NeedsAnswer,
}

/// <summary>One cell of the month calendar.</summary>
/// <param name="Date">The day.</param>
/// <param name="IsInMonth">Whether the day belongs to the month that is shown. Other cells stay blank.</param>
/// <param name="IsToday">Whether this is the current day.</param>
/// <param name="IsSelected">Whether the person picked this day.</param>
/// <param name="Mark">What the day says about its plans.</param>
/// <param name="Description">The day with its plans and answers, for a screen reader.</param>
public sealed record CalendarDay(
    DateOnly Date, bool IsInMonth, bool IsToday, bool IsSelected, DayMark Mark, string Description)
{
    /// <summary>Gets the day of the month.</summary>
    public string Number => Date.Day.ToString(CultureInfo.CurrentCulture);

    /// <summary>Gets a sign that tells the marks apart without color. Can't go is struck through instead.</summary>
    public string Sign => Mark switch
    {
        DayMark.Going => "✓",
        DayMark.Maybe => "?",
        DayMark.NeedsAnswer => "!",
        DayMark.Plan => "•",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether <see cref="Sign"/> has a sign.</summary>
    public bool HasSign => Sign.Length > 0;
}
