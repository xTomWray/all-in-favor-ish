using System.Globalization;
using AllInFavorish.Core.Events;

namespace AllInFavorish.Mobile.Events;

/// <summary>Shows a month with its plans, and arrows to the months around it.</summary>
/// <remarks>The cells stay when the month changes, so a switch is quick and a screen reader keeps its place.</remarks>
public partial class MonthView : ContentView
{
    /// <summary>Identifies the <see cref="Days"/> property.</summary>
    public static readonly BindableProperty DaysProperty = BindableProperty.Create(
        nameof(Days),
        typeof(IReadOnlyList<CalendarDay>),
        typeof(MonthView),
        propertyChanged: (view, _, days) => ((MonthView)view).Show((IReadOnlyList<CalendarDay>)days));

    private const int DaysInWeek = 7;
    private readonly List<DayView> _cells = [];

    /// <summary>Creates the view.</summary>
    public MonthView()
    {
        InitializeComponent();

        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        for (var column = 0; column < DaysInWeek; column++)
        {
            var name = new Label
            {
                Style = (Style)Application.Current!.Resources["QuietText"],
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center,
                Text = format.AbbreviatedDayNames[((int)format.FirstDayOfWeek + column) % DaysInWeek],
            };

            // Each day already says its weekday.
            AutomationProperties.SetIsInAccessibleTree(name, false);
            Weeks.Add(name, column, 0);
        }

        for (var index = 0; index < AgendaViewModel.CellCount; index++)
        {
            var cell = new DayView();
            var tap = new TapGestureRecognizer();
            tap.Tapped += OnDayTapped;
            cell.GestureRecognizers.Add(tap);
            _cells.Add(cell);
            Weeks.Add(cell, index % DaysInWeek, 1 + (index / DaysInWeek));
        }
    }

    /// <summary>Occurs after a tap on a day.</summary>
    public event EventHandler? DayTapped;

    /// <summary>Gets or sets the days to show, <see cref="AgendaViewModel.CellCount"/> of them.</summary>
    public IReadOnlyList<CalendarDay>? Days
    {
        get => (IReadOnlyList<CalendarDay>?)GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    private void Show(IReadOnlyList<CalendarDay> days)
    {
        for (var index = 0; index < _cells.Count; index++)
        {
            var (cell, day) = (_cells[index], days[index]);
            if (day.Equals(cell.BindingContext))
            {
                continue;
            }

            cell.BindingContext = day;
            cell.IsVisible = day.IsInMonth;

            // See RsvpControl: a new identifier must reach Android through the semantics.
            cell.SetValue(
                AutomationIdProperty,
                day.IsInMonth ? string.Create(CultureInfo.InvariantCulture, $"day-{day.Date:yyyy-MM-dd}") : string.Empty);
            cell.Handler?.UpdateValue(nameof(IView.Semantics));
        }
    }

    private void OnDayTapped(object? sender, TappedEventArgs e)
    {
        if (BindingContext is AgendaViewModel agenda && sender is BindableObject { BindingContext: CalendarDay day })
        {
            agenda.TapDayCommand.Execute(day.Date);
            DayTapped?.Invoke(this, EventArgs.Empty);
        }
    }
}
