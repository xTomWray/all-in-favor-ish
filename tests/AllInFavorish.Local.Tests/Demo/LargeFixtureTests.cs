using System.Text;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Mobile.Demo.Fixtures;

namespace AllInFavorish.Local.Tests.Demo;

/// <summary>The larger demo file, loaded from real encrypted files like the one with the 12 friends.</summary>
public sealed class LargeFixtureTests : IDisposable
{
    private const string Profile = "synthetic-large";
    private static readonly byte[] Large = Read("synthetic-large.json");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
    private readonly FixtureLoader _loader;

    public LargeFixtureTests() => _loader = new FixtureLoader(new AccountDatabaseFactory(_directory, new FakeKeyStore()));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Agenda_FillsSeveralMonthsWithEveryKindOfAnswer()
    {
        var loaded = await _loader.LoadAsync(Large, Token);
        using var store = loaded.Store;
        var shown = store.List().Select(item => item.Event).ToList();

        Assert.Equal(new FixtureCounts(36, 8, 92, 37), loaded.Counts);
        Assert.Equal(33, shown.Count);
        Assert.Equal([12, 1, 2, 3], shown.OrderBy(item => item.StartsAt).Select(item => item.StartsAt.Month).Distinct());
        Assert.Equal(
            [RsvpAnswer.Going, RsvpAnswer.Maybe, RsvpAnswer.CantGo, null],
            shown.Select(item => item.ConfirmedAnswer).Distinct().OrderBy(answer => answer ?? (RsvpAnswer)9));
        Assert.Single(shown, item => item.IsCancelled);
        Assert.All(shown, item => Assert.False(string.IsNullOrEmpty(item.Venue) || string.IsNullOrEmpty(item.Address)));
    }

    [Fact]
    public async Task Agenda_HidesPlansThatTheViewerWasNotSelectedFor()
    {
        using var store = (await _loader.LoadAsync(Large, Token)).Store;
        var shown = store.List().Select(item => item.Event.EventId).ToHashSet();
        var fixture = FixtureReader.Read(Large);

        foreach (var title in new[] { "Birthday gift for Alex", "Five-a-side friendly" })
        {
            var plan = Assert.Single(fixture.SimulatedState.Events, item => item.Title == title);
            Assert.DoesNotContain(FixtureLoader.EventId(Profile, plan.Id), shown);
        }
    }

    [Fact]
    public void SharedEvents_NeedBothPeopleInTheAudience()
    {
        var fixture = FixtureReader.Read(Large);
        var people = fixture.SimulatedState.UndirectedFriendships
            .Where(pair => pair.Contains(fixture.ViewerId))
            .Select(pair => (Id: FixtureLoader.EventId(Profile, $"{pair[0]}/{pair[1]}"), Friend: pair.Single(id => id != fixture.ViewerId)));

        foreach (var (id, friend) in people)
        {
            var expected = fixture.SimulatedState.Events
                .Where(plan => (plan.MemberAudience.MemberIds
                    ?? fixture.SimulatedState.Groups.Single(group => group.Id == plan.GroupId).MemberIds) is var invited
                    && invited.Contains(friend) && invited.Contains(fixture.ViewerId))
                .Select(plan => FixtureLoader.EventId(Profile, plan.Id));
            Assert.Equal(expected.Order(), FixtureLoader.SharedEventIds(fixture, id)!.Order());
        }

        // Nobody can tell for a friendship that was made later.
        Assert.Null(FixtureLoader.SharedEventIds(fixture, Guid.NewGuid()));
    }

    [Fact]
    public async Task SomebodyElse_HasTheirOwnPlansAndStore()
    {
        using var alex = (await _loader.LoadAsync(Large, Token)).Store;
        var fixture = FixtureReader.Read(Large);
        var other = fixture.Users.First(user => user.Id != fixture.ActorId).Id;

        var loaded = await _loader.OpenAsync(Large, startOver: true, other, Token);
        using var store = loaded.Store;

        Assert.Equal(other, loaded.Fixture.ViewerId);
        Assert.Equal($"synthetic-fixture-{Profile}-{other}", loaded.Account);
        Assert.NotEqual(
            alex.List().Select(item => item.Event.EventId).Order(), store.List().Select(item => item.Event.EventId).Order());
    }

    [Fact]
    public async Task Reset_RestoresThisFileAndKeepsTheOther()
    {
        var concert = FixtureLoader.EventId("synthetic-ci", "e03");
        using (var twelve = (await _loader.LoadAsync(Read("synthetic-ci.json"), Token)).Store)
        {
            twelve.Choose(concert, RsvpAnswer.Maybe);
        }

        List<LocalRsvp> before;
        using (var store = (await _loader.LoadAsync(Large, Token)).Store)
        {
            before = [.. store.List()];
            store.Choose(before.First(item => item.Event is { IsCancelled: false, ConfirmedAnswer: null }).Event.EventId, RsvpAnswer.Going);
        }

        using (var store = (await _loader.ResetAsync(Large, Token)).Store)
        {
            Assert.Equal(before, store.List());
        }

        using (var store = (await _loader.LoadAsync(Large, Token)).Store)
        {
            Assert.Equal(before, store.List());
        }

        using var untouched = (await _loader.LoadAsync(Read("synthetic-ci.json"), Token)).Store;
        Assert.Equal(RsvpAnswer.Maybe, Assert.Single(untouched.List()).LocalAnswer);
    }

    [Theory]
    [InlineData("lists someone twice", "\"couples\": [\n      [\"f01\", \"f06\"]", "\"couples\": [\n      [\"f01\", \"f09\"]")]
    [InlineData("A couple needs two people", "\"couples\": [\n      [\"f01\", \"f06\"]", "\"couples\": [\n      [\"f01\"]")]
    [InlineData("shortcut choices lists someone twice", "\"girls\": [\"f08\"", "\"girls\": [\"f04\"")]
    [InlineData("private friends lists refers to f99", "\"privateFriendsLists\": [\"f10\"", "\"privateFriendsLists\": [\"f99\"")]
    [InlineData("answer from someone who can't see it", "\"going\": [\"f01\", \"f05\", \"f15\"", "\"going\": [\"f01\", \"f02\", \"f15\"")]
    [InlineData("must be final or cancelled", "\"state\": \"cancelled\"", "\"state\": \"called off\"")]
    public void BrokenFile_IsRejected(string problem, string from, string to)
    {
        var text = Encoding.UTF8.GetString(Large);
        Assert.Contains(from, text, StringComparison.Ordinal);

        var error = Assert.Throws<FixtureRejectedException>(
            () => FixtureReader.Read(Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal))));
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    private static byte[] Read(string file)
    {
        using var stream = typeof(LargeFixtureTests).Assembly.GetManifestResourceStream(file)!;
        using var reader = new StreamReader(stream);
        return Encoding.UTF8.GetBytes(reader.ReadToEnd().ReplaceLineEndings("\n"));
    }
}
