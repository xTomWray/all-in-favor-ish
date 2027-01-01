using System.Globalization;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Chooses which fictional data the app shows. Debug builds only.</summary>
internal sealed class DemoPage : ContentPage
{
    private readonly DemoSession _session;
    private readonly Label _status = new() { AutomationId = "demo-status" };
    private readonly Label _counts = new() { AutomationId = "demo-counts" };
    private readonly VerticalStackLayout _choices = new() { Spacing = 12, HorizontalOptions = LayoutOptions.Center };

    private DemoPage(DemoSession session)
    {
        _session = session;
        Title = "Demo data";
        AddChoice("demo-load", "Load the 12 friends", session.LoadFixtureAsync);
        AddChoice("demo-reset", "Reset the 12 friends", session.ResetFixtureAsync);
        AddChoice("demo-dinner", "Show the one dinner", session.ShowDinnerAsync);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = 20, Spacing = 16, Children = { _status, _counts, _choices } },
        };
        Describe();
    }

    /// <summary>Adds the way to this page to another page's title bar.</summary>
    /// <param name="page">The page that gets the button.</param>
    /// <param name="services">The application's services.</param>
    public static void AddTo(Page page, IServiceProvider services)
    {
        var open = new ToolbarItem { Text = "Demo" };
        open.Clicked += async (_, _) => await page.Navigation.PushAsync(new DemoPage(services.GetRequiredService<DemoSession>()));
        page.ToolbarItems.Add(open);
    }

    private void AddChoice(string id, string text, Func<Task> action)
    {
        var button = new Button { AutomationId = id, Text = text };
        button.Clicked += async (_, _) => await RunAsync(action);
        _choices.Add(button);
    }

    private async Task RunAsync(Func<Task> action)
    {
        _choices.IsEnabled = false;
        _status.Text = "Working…";
        try
        {
            await action();
            Describe();
        }
        catch (Exception error)
        {
            _status.Text = $"That didn't work. {error.Message}";
        }
        finally
        {
            _choices.IsEnabled = true;
        }
    }

    private void Describe()
    {
        if (_session.Loaded is not { } loaded)
        {
            _status.Text = "Showing the one dinner";
            _counts.Text = "The clock follows this phone.";
            return;
        }

        var viewer = loaded.Fixture.Users.Single(user => user.Id == loaded.Fixture.ViewerId);
        var clock = loaded.Fixture.Clock;
        _status.Text = $"Showing the 12 friends as {viewer.DisplayName}";
        _counts.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"{loaded.Counts.People} people, {loaded.Counts.Areas} areas, {loaded.Counts.Memberships} group members, {loaded.Counts.Plans} plans. The clock stands at {clock.ReferenceLocal:f}, {clock.TimeZone}.");
    }
}
