using AllInFavorish.Core.Agenda;

namespace AllInFavorish.Mobile.Agenda;

/// <summary>Shows the next event and lets the user reply to it.</summary>
public partial class AgendaPage : ContentPage
{
    private readonly AgendaViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Supplies the event and handles the reply.</param>
    public AgendaPage(AgendaViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
    }
}
