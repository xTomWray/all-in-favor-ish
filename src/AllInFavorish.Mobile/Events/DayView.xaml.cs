using AllInFavorish.Core.Events;

namespace AllInFavorish.Mobile.Events;

/// <summary>Shows one day of the month calendar.</summary>
public partial class DayView : ContentView
{
    /// <summary>Creates the view.</summary>
    public DayView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    /// <remarks>A cell shows many days in turn. Several triggers on one property left an earlier day's colors behind, so
    /// this uses visual states, which undo the last look before they apply the next.</remarks>
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (BindingContext is not CalendarDay day)
        {
            return;
        }

        var mark = day.Mark.ToString();
        VisualStateManager.GoToState(Circle, mark);
        VisualStateManager.GoToState(Circle, day.IsSelected ? "Selected" : "Unselected");
        VisualStateManager.GoToState(Number, mark);

        if (day.IsToday || day.Mark is DayMark.Going or DayMark.Maybe or DayMark.NeedsAnswer)
        {
            Number.FontFamily = "FigtreeBold";
        }
        else
        {
            Number.ClearValue(Label.FontFamilyProperty);
        }

        Number.TextDecorations = day switch
        {
            { IsToday: true } => TextDecorations.Underline,
            { Mark: DayMark.CantGo } => TextDecorations.Strikethrough,
            _ => TextDecorations.None,
        };
    }
}
