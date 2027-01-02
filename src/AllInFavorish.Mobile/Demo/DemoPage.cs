using System.Globalization;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Chooses which fictional data the app shows. Debug builds only.</summary>
internal sealed class DemoPage : ContentPage
{
    private readonly DemoSession _session;
    private readonly Label _status = new() { AutomationId = "demo-status" };
    private readonly Label _counts = new() { AutomationId = "demo-counts" };
    private readonly Label _problem = new() { AutomationId = "demo-problem", IsVisible = false };
    private readonly VerticalStackLayout _choices = new() { Spacing = 12, HorizontalOptions = LayoutOptions.Center };

    private readonly Button _person;

    private DemoPage(DemoSession session)
    {
        _session = session;
        Title = "Demo data";
        AddChoice("demo-load", "Load the 12 friends", () => session.LoadFixtureAsync(DemoSession.TwelveFriends));
        AddChoice("demo-reset", "Reset the 12 friends", () => ResetAsync(DemoSession.TwelveFriends));
        AddChoice("demo-load-large", "Load the large group", () => session.LoadFixtureAsync(DemoSession.LargeGroup));
        AddChoice("demo-reset-large", "Reset the large group", () => ResetAsync(DemoSession.LargeGroup));
        _person = AddChoice("demo-person", "Use the app as somebody else", ChoosePersonAsync);
        AddChoice("demo-dinner", "Show the one dinner", session.ShowDinnerAsync);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = 20, Spacing = 16, Children = { _status, _counts, _problem, _choices } },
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

    private Button AddChoice(string id, string text, Func<Task> action)
    {
        var button = new Button { AutomationId = id, Text = text };
        button.Clicked += async (_, _) => await RunAsync(action);
        _choices.Add(button);
        return button;
    }

    private async Task ChoosePersonAsync()
    {
        var people = _session.Loaded!.Fixture.Users;
        var name = await DisplayActionSheetAsync("Use the app as", "Cancel", null, [.. people.Select(user => user.DisplayName)]);
        if (people.FirstOrDefault(user => user.DisplayName == name) is { } person)
        {
            await _session.UseAsAsync(person.Id);
        }
    }

    private async Task ResetAsync(string file)
    {
        if (!await _session.ResetFixtureAsync(file))
        {
            _problem.Text = "The plans started over. Friends and groups didn't, because the local server couldn't be reached.";
            _problem.IsVisible = true;
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        _choices.IsEnabled = false;
        _status.Text = "Working…";
        _problem.IsVisible = false;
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
        _person.IsVisible = _session.Loaded is not null;
        if (_session.Loaded is not { } loaded)
        {
            _status.Text = "Showing the one dinner";
            _counts.Text = "The clock follows this phone.";
            return;
        }

        var viewer = loaded.Fixture.Users.Single(user => user.Id == loaded.Fixture.ViewerId);
        var clock = loaded.Fixture.Clock;
        var set = loaded.Fixture.Profile == "synthetic-ci" ? "12 friends" : "large group";
        _status.Text = $"Showing the {set} as {viewer.DisplayName}";
        _counts.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"{loaded.Counts.People} people, {loaded.Counts.Areas} areas, {loaded.Counts.Memberships} group members, {loaded.Counts.Plans} plans. The clock stands at {clock.ReferenceLocal:f}, {clock.TimeZone}.");
    }
}
