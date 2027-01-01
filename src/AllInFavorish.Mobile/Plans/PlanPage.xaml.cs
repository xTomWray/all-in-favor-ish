using System.ComponentModel;
using System.Globalization;
using AllInFavorish.Core.Plans;

namespace AllInFavorish.Mobile.Plans;

/// <summary>Makes, changes or deletes one of this person's own plans.</summary>
public partial class PlanPage : ContentPage, IQueryAttributable
{
    /// <summary>The route that opens this page. Without a parameter it makes a new plan.</summary>
    public const string Route = "plan";

    /// <summary>The route parameter that names the plan to change.</summary>
    public const string IdParameter = "id";

    private readonly PlanViewModel _viewModel;
    private Guid? _planId;
    private bool _opened;

    /// <summary>Creates the page.</summary>
    /// <param name="viewModel">Holds what the person fills in.</param>
    public PlanPage(PlanViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        viewModel.PropertyChanged += OnChanged;
    }

    /// <summary>Adds the way to a new plan to another page's title bar.</summary>
    /// <param name="page">The page that gets the button.</param>
    public static void AddTo(Page page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var add = new ToolbarItem { Text = "New plan" };
        add.Clicked += async (_, _) => await Shell.Current.GoToAsync(Route);
        page.ToolbarItems.Add(add);
    }

    /// <summary>Receives the plan to change, before the page appears.</summary>
    /// <param name="query">The route's parameters.</param>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TryGetValue(IdParameter, out var id))
        {
            _planId = Guid.Parse((string)id, CultureInfo.InvariantCulture);
        }
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_opened)
        {
            // The page can appear again, for example after a dialog. What the person typed has to stay.
            _opened = true;
            _ = _viewModel.OpenAsync(_planId);
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync("Delete this plan?", "You can't undo this.", "Delete", "Keep"))
        {
            await _viewModel.DeleteCommand.ExecuteAsync(null);
        }
    }

    // The result changes once, so a second tap can't go back twice.
    private async void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlanViewModel.Result))
        {
            // A deleted plan has no event screen to return to.
            await Shell.Current.GoToAsync(_viewModel.Result == PlanResult.Deleted ? "../.." : "..");
        }
    }
}
