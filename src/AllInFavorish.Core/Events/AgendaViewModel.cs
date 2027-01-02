using System.Collections.ObjectModel;
using System.Globalization;
using AllInFavorish.Core.Rsvps;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Events;

/// <summary>Arranges every event into a month calendar, the plans that need an answer, and a list.</summary>
/// <remarks>Use it on the screen's thread, and call <see cref="ActivateAsync"/> and <see cref="Deactivate"/> as the screen
/// appears and goes away.</remarks>
public sealed partial class AgendaViewModel : ObservableObject, IDisposable
{
    /// <summary>The number of cells in <see cref="Days"/>: six weeks, which is the most that a month can touch.</summary>
    public const int CellCount = 42;

    // The list of the current month reaches this far, so the end of a month doesn't hide next week's plans.
    private const int DaysAhead = 30;
    private static readonly TimeSpan DoubleTap = TimeSpan.FromMilliseconds(450);

    private readonly TimeProvider _timeProvider;
    private DateOnly _today;
    private DateOnly _month;
    private DateOnly? _selected;
    private DateOnly? _lastTapped;
    private long _lastTappedAt;

    /// <summary>Creates the agenda.</summary>
    /// <param name="events">Reads the events. The agenda takes ownership of it.</param>
    /// <param name="timeProvider">Supplies the current day and the time zone.</param>
    public AgendaViewModel(EventsViewModel events, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        Events = events;
        events.Updated += OnUpdated;
        Arrange();
    }

    /// <summary>Gets the events behind the agenda, and whether they could be read.</summary>
    public EventsViewModel Events { get; }

    /// <summary>Gets the month and year that are shown.</summary>
    [ObservableProperty]
    public partial string MonthText { get; private set; } = string.Empty;

    /// <summary>Gets the calendar's <see cref="CellCount"/> cells, week by week in the user's culture.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CalendarDay> Days { get; private set; } = [];

    /// <summary>Gets the coming plans, of any month, that wait for an answer or a decision.</summary>
    public ObservableCollection<EventItemViewModel> Unanswered { get; } = [];

    /// <summary>Gets the other coming plans of the month. For the current month it also has those of the next 30 days.</summary>
    public ObservableCollection<EventItemViewModel> ComingUp { get; } = [];

    /// <summary>Gets the month's plans from before today.</summary>
    public ObservableCollection<EventItemViewModel> Earlier { get; } = [];

    /// <summary>Gets the plans in the answer panel. Each has an RSVP of its own.</summary>
    public ObservableCollection<EventItemViewModel> Answering { get; } = [];

    /// <summary>Gets a value indicating whether <see cref="ComingUp"/> has plans.</summary>
    [ObservableProperty]
    public partial bool HasComingUp { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Earlier"/> has plans.</summary>
    [ObservableProperty]
    public partial bool HasEarlier { get; private set; }

    /// <summary>Gets a sentence for a month without plans, or an empty string.</summary>
    /// <remarks>It speaks about this phone only, because the phone may not hold every plan of a distant month.</remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMonthEmpty))]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the month has no plans on this phone.</summary>
    public bool IsMonthEmpty => EmptyText.Length > 0;

    /// <summary>Gets a value indicating whether the answer panel is open.</summary>
    [ObservableProperty]
    public partial bool IsAnswering { get; private set; }

    /// <summary>Gets the day of the plans in the answer panel.</summary>
    [ObservableProperty]
    public partial string AnsweringText { get; private set; } = string.Empty;

    /// <summary>Shows the saved events, then sends any waiting choices.</summary>
    /// <returns>A task that completes after the attempt to send. It doesn't throw when opening or reading fails.</returns>
    public Task ActivateAsync()
    {
        Arrange();
        return Events.ActivateAsync();
    }

    /// <summary>Closes the answer panel and stops following the account.</summary>
    public void Deactivate()
    {
        CloseAnswers();
        Events.Deactivate();
    }

    /// <summary>Releases every event.</summary>
    public void Dispose()
    {
        CloseAnswers();
        Events.Updated -= OnUpdated;
        Events.Dispose();
    }

    private static void Update(ObservableCollection<EventItemViewModel> shown, List<EventItemViewModel> wanted)
    {
        // Changes the list in place, so the controls of plans that stay don't restart.
        for (var index = shown.Count - 1; index >= 0; index--)
        {
            if (!wanted.Contains(shown[index]))
            {
                shown.RemoveAt(index);
            }
        }

        for (var index = 0; index < wanted.Count; index++)
        {
            var position = shown.IndexOf(wanted[index]);
            if (position < 0)
            {
                shown.Insert(index, wanted[index]);
            }
            else if (position != index)
            {
                shown.Move(position, index);
            }
        }
    }

    private static string Describe(EventItemViewModel item, bool needsAnswer) => item switch
    {
        { Event.IsCancelled: true } => $"{item.Event.Title}, cancelled",
        { Answer: RsvpAnswer.Going } => $"{item.Event.Title}, going",
        { Answer: RsvpAnswer.Maybe } => $"{item.Event.Title}, maybe",
        { Answer: RsvpAnswer.CantGo } => $"{item.Event.Title}, can't go",
        _ => needsAnswer ? $"{item.Event.Title}, needs your answer" : $"{item.Event.Title}, no answer",
    };

    private bool NeedsAnswer(EventItemViewModel item) =>
        item.Answer is null && !item.Event.IsCancelled && item.Date >= _today;

    private DayMark MarkOf(EventItemViewModel item) => item switch
    {
        { Event.IsCancelled: true } => DayMark.Plan,
        { Answer: RsvpAnswer.Going } => DayMark.Going,
        { Answer: RsvpAnswer.Maybe } => DayMark.Maybe,
        { Answer: RsvpAnswer.CantGo } => DayMark.CantGo,
        _ => NeedsAnswer(item) ? DayMark.NeedsAnswer : DayMark.Plan,
    };

    private void OnUpdated(object? sender, EventArgs e)
    {
        foreach (var copy in Answering.ToList())
        {
            var answer = copy.Answer;
            if (Events.Items.FirstOrDefault(item => item.Event.EventId == copy.Event.EventId) is not { } item)
            {
                Answering.Remove(copy);
                copy.Dispose();
                continue;
            }

            copy.Saved = item.Saved;

            // A day with more plans stays open until the person has answered them all.
            if (Answering.Count == 1 && copy.Answer is not null && copy.Answer != answer)
            {
                CloseAnswers();
            }
        }

        IsAnswering = Answering.Count > 0;
        Arrange();
    }

    private void Arrange()
    {
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        if (today != _today)
        {
            _today = today;
            _month = new DateOnly(today.Year, today.Month, 1);
            _selected = null;
        }

        bool InMonth(DateOnly date) => date.Year == _month.Year && date.Month == _month.Month;
        bool InList(DateOnly date) => InMonth(date) || (InMonth(_today) && date >= _today && date <= _today.AddDays(DaysAhead));

        foreach (var item in Events.Items)
        {
            item.IsHighlighted = item.Date == _selected;
        }

        Update(Unanswered, [.. Events.Items.Where(NeedsAnswer)]);
        Update(ComingUp, [.. Events.Items.Where(item => !NeedsAnswer(item) && item.Date >= _today && InList(item.Date))]);
        Update(Earlier, [.. Events.Items.Where(item => item.Date < _today && InMonth(item.Date))]);
        HasComingUp = ComingUp.Count > 0;
        HasEarlier = Earlier.Count > 0;
        MonthText = _month.ToString("Y", CultureInfo.CurrentCulture);
        EmptyText = HasComingUp || Events.Items.Any(item => InMonth(item.Date))
            ? string.Empty
            : $"No plans on this phone for {MonthText}.";

        var blanks = ((int)_month.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
        var plans = Events.Items.ToLookup(item => item.Date);
        Days = [.. Enumerable.Range(-blanks, CellCount).Select(offset => CreateDay(_month.AddDays(offset), plans, InMonth))];
    }

    private CalendarDay CreateDay(DateOnly date, ILookup<DateOnly, EventItemViewModel> plans, Func<DateOnly, bool> inMonth)
    {
        var here = plans[date];
        var description = string.Join(
            "; ",
            here.Select(item => Describe(item, NeedsAnswer(item)))
                .Prepend(date.ToString("D", CultureInfo.CurrentCulture) + (date == _today ? ", today" : string.Empty)));
        var isSelected = date == _selected;
        return new CalendarDay(
            date,
            inMonth(date),
            date == _today,
            isSelected,
            here.Select(MarkOf).DefaultIfEmpty(DayMark.None).Max(),
            isSelected ? $"{description}; selected" : description);
    }

    [RelayCommand]
    private void PreviousMonth() => ShowMonth(-1);

    [RelayCommand]
    private void NextMonth() => ShowMonth(1);

    private void ShowMonth(int step)
    {
        _month = _month.AddMonths(step);
        _selected = null;
        Arrange();
    }

    // The first tap acts at once. Waiting to see whether a second one follows would make every tap feel slow.
    [RelayCommand]
    private void TapDay(DateOnly date)
    {
        var isSecond = _lastTapped == date && _timeProvider.GetElapsedTime(_lastTappedAt) < DoubleTap;
        _lastTapped = isSecond ? null : date;
        _lastTappedAt = _timeProvider.GetTimestamp();
        _selected = date;
        Arrange();
        if (isSecond)
        {
            Answer([.. Events.Items.Where(item => item.Date == date && !item.Event.IsCancelled)]);
        }
    }

    [RelayCommand]
    private void OpenAnswer(EventItemViewModel item)
    {
        _selected = item.Date;
        Arrange();
        if (!item.Event.IsCancelled)
        {
            Answer([item]);
        }
    }

    private void Answer(List<EventItemViewModel> items)
    {
        CloseAnswers();
        if (items.Count == 0)
        {
            return;
        }

        AnsweringText = items[0].Date.ToString("D", CultureInfo.CurrentCulture);
        foreach (var item in items)
        {
            Answering.Add(item.Copy());
        }

        IsAnswering = true;
    }

    [RelayCommand]
    private void CloseAnswers()
    {
        IsAnswering = false;
        foreach (var copy in Answering)
        {
            copy.Dispose();
        }

        Answering.Clear();
    }
}
