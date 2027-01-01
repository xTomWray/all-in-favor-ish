using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Local.Rsvps;

namespace AllInFavorish.Local.Tests.Plans;

/// <summary>Plans that exist only on this phone, on a real encrypted file.</summary>
public sealed class OwnPlanTests : IAsyncLifetime
{
    private static readonly PlanDraft Picnic = new(
        Guid.Parse("5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d02"),
        "Picnic",
        new DateTimeOffset(2027, 6, 5, 12, 0, 0, TimeSpan.FromHours(-4)),
        "The Imaginary Park",
        "Bring a blanket",
        "1 Example Street");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeKeyStore _keys = new();
    private RsvpStore _store = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _store = await OpenAsync();

    public ValueTask DisposeAsync()
    {
        _store.Dispose();
        Directory.Delete(_directory, recursive: true);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task NewPlan_AfterRestart_IsKeptWithItsMakerGoing()
    {
        _store.SavePlan(Picnic);
        await RestartAsync();

        var saved = Assert.Single(_store.List());
        Assert.Equal(RsvpSyncState.Confirmed, saved.State);
        Assert.True(saved.Event.IsOnlyHere);
        Assert.Equal(Picnic, new PlanDraft(saved.Event.EventId, saved.Event.Title, saved.Event.StartsAt, saved.Event.Venue, saved.Event.Notes, saved.Event.Address));
        Assert.Equal(RsvpAnswer.Going, saved.Event.ConfirmedAnswer);
        Assert.Equal(1, saved.Event.GoingCount);
    }

    [Fact]
    public async Task ChangedPlan_KeepsTheAnswer()
    {
        _store.SavePlan(Picnic);
        _store.Choose(Picnic.PlanId, RsvpAnswer.Maybe);
        _store.SavePlan(Picnic with { Title = "Lunch", StartsAt = Picnic.StartsAt.AddDays(1), Notes = string.Empty });
        await RestartAsync();

        var saved = Assert.Single(_store.List()).Event;
        Assert.Equal("Lunch", saved.Title);
        Assert.Equal(Picnic.StartsAt.AddDays(1), saved.StartsAt);
        Assert.Empty(saved.Notes);
        Assert.Equal(RsvpAnswer.Maybe, saved.ConfirmedAnswer);
        Assert.Equal(0, saved.GoingCount);
    }

    [Fact]
    public void AnswerToOwnPlan_IsConfirmedAtOnceAndNeverSent()
    {
        _store.SavePlan(Picnic);

        var answered = _store.Choose(Picnic.PlanId, RsvpAnswer.CantGo);

        Assert.Equal(RsvpSyncState.Confirmed, answered.State);
        Assert.Equal(RsvpAnswer.CantGo, answered.Event.ConfirmedAnswer);
        Assert.Equal(0, answered.Event.GoingCount);
        Assert.Null(_store.TakeNext(new HashSet<Guid>()));
    }

    [Fact]
    public async Task DeletedPlan_StaysGone()
    {
        _store.SavePlan(Picnic);
        _store.DeletePlan(Picnic.PlanId);
        await RestartAsync();

        Assert.Empty(_store.List());
    }

    [Fact]
    public void SharedEvent_CannotBeChangedOrDeletedAsAPlan()
    {
        _store.Refresh(new EventSnapshot(
            Picnic.PlanId, "Shared dinner", Picnic.StartsAt, "The Imaginary Bistro", "Alex Example", 1, 1, false, 0, null, 0));

        Assert.Throws<InvalidOperationException>(() => _store.SavePlan(Picnic));
        _store.DeletePlan(Picnic.PlanId);

        Assert.Equal("Shared dinner", Assert.Single(_store.List()).Event.Title);
    }

    [Fact]
    public void BlankTitle_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => _store.SavePlan(Picnic with { Title = " " }));
        Assert.Empty(_store.List());
    }

    [Fact]
    public async Task DatabaseFromTheFirstVersion_KeepsItsEventsAndTakesPlans()
    {
        _store.Refresh(new EventSnapshot(
            Guid.NewGuid(), "Shared dinner", Picnic.StartsAt, "The Imaginary Bistro", "Alex Example", 1, 1, false, 0, RsvpAnswer.Maybe, 1));
        _store.Dispose();
        await RunAsync(
            """
            DROP TABLE friend_group_member;
            DROP TABLE friend_group;
            DROP TABLE group_creation;
            ALTER TABLE event DROP COLUMN notes;
            ALTER TABLE event DROP COLUMN is_only_here;
            ALTER TABLE event DROP COLUMN address;
            PRAGMA user_version = 1;
            """);

        _store = await OpenAsync();
        _store.SavePlan(Picnic);

        Assert.Equal(2, _store.List().Count);
        var old = Assert.Single(_store.List(), item => !item.Event.IsOnlyHere).Event;
        Assert.Equal(RsvpAnswer.Maybe, old.ConfirmedAnswer);
        Assert.Empty(old.Notes);
    }

    [Fact]
    public async Task DatabaseFromANewerApp_IsRefusedAndKept()
    {
        _store.SavePlan(Picnic);
        _store.Dispose();
        await RunAsync("PRAGMA user_version = 99;");
        await Assert.ThrowsAsync<InvalidOperationException>(OpenAsync);

        await RunAsync("PRAGMA user_version = 3;");
        _store = await OpenAsync();

        Assert.Single(_store.List());
    }

    private async Task RunAsync(string sql)
    {
        await using var connection = await Factory().OpenAsync("account", Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }

    private AccountDatabaseFactory Factory() => new(_directory, _keys);

    private async Task<RsvpStore> OpenAsync() => new(await Factory().OpenAsync("account", Token));

    private async Task RestartAsync()
    {
        _store.Dispose();
        _store = await OpenAsync();
    }
}
