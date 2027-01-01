using AllInFavorish.Core.Events;

namespace AllInFavorish.Mobile.Events;

/// <summary>Shows one plan as a compact row, with a button that opens its answers.</summary>
public partial class PlanRow : ContentView
{
    /// <summary>Creates the row.</summary>
    public PlanRow()
    {
        InitializeComponent();
    }

    /// <summary>Occurs when the person wants to open the plan. The sender's binding context is the plan.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>Occurs when the person wants to change the answer. The sender's binding context is the plan.</summary>
    public event EventHandler? AnswerRequested;

    private void OnOpenTapped(object? sender, TappedEventArgs e) => OpenRequested?.Invoke(this, EventArgs.Empty);

    private void OnAnswerClicked(object? sender, EventArgs e) => AnswerRequested?.Invoke(this, EventArgs.Empty);
}
