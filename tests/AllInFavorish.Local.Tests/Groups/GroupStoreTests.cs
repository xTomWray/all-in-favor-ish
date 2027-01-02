using System.Data;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Local.Groups;
using AllInFavorish.Local.Rsvps;

namespace AllInFavorish.Local.Tests.Groups;

/// <summary>A person's groups on a real encrypted file.</summary>
public sealed class GroupStoreTests : IAsyncLifetime
{
    private static readonly GroupDetails Crew = new(
        Guid.Parse("6dc6a54e-dd5e-4d26-dbc2-59a924d85308"),
        "Weekend Crew",
        GroupRole.Member,
        [new(Guid.NewGuid(), "Sam Pike", GroupRole.Owner, false), new(Guid.NewGuid(), "Taylor North", GroupRole.Member, true)]);

    private static readonly GroupDetails Chess = new(
        Guid.Parse("5b0c2a1e-6d0f-4a53-9a55-0c7f3a7f0d02"),
        "Chess",
        GroupRole.Owner,
        [new(Guid.NewGuid(), "Taylor North", GroupRole.Owner, true)]);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aif-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeKeyStore _keys = new();
    private GroupStore _store = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _store = await OpenAsync();

    public ValueTask DisposeAsync()
    {
        _store.Dispose();
        Directory.Delete(_directory, recursive: true);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Groups_AreKeptAfterARestartWithRolesMembersAndTheChoice()
    {
        _store.Replace([Crew, Chess]);
        _store.Switch(Crew.GroupId);
        await RestartAsync();

        var groups = _store.Read().Groups;

        Assert.Equal(["Chess", "Weekend Crew"], groups.Select(item => item.Group.Name));
        Assert.Equal([false, true], groups.Select(item => item.IsCurrent));
        Assert.Equivalent(Crew, groups[1].Group, strict: true);
    }

    [Fact]
    public async Task Partners_AreKeptAfterARestartInTheirOrder()
    {
        var (tom, kaleigh) = (Guid.NewGuid(), Guid.NewGuid());
        var couple = Crew with
        {
            Members =
            [
                new(tom, "Tom", GroupRole.Member, true, PartnerId: kaleigh),
                new(kaleigh, "Kaleigh", GroupRole.Owner, false, PartnerId: tom),
                new(Guid.NewGuid(), "Alex", GroupRole.Member, false, AsksYou: true),
            ],
        };
        _store.Replace([couple]);
        await RestartAsync();

        Assert.Equal(couple.Members, Assert.Single(_store.Read().Groups).Group.Members);
    }

    [Fact]
    public async Task FormerGroupAndMember_AreGoneFromTheFile()
    {
        _store.Replace([Crew, Chess]);
        _store.Switch(Crew.GroupId);
        _store.Replace([Chess]);
        await RestartAsync();

        var left = Assert.Single(_store.Read().Groups);
        Assert.Equal("Chess", left.Group.Name);
        Assert.True(left.IsCurrent);
        Assert.Equal(1, await CountAsync("friend_group_member"));
    }

    [Fact]
    public void Switch_ToAnUnknownGroup_ChangesNothing()
    {
        _store.Replace([Crew, Chess]);
        _store.Switch(Guid.NewGuid());

        Assert.Equal("Chess", Assert.Single(_store.Read().Groups, item => item.IsCurrent).Group.Name);
    }

    [Fact]
    public async Task UnansweredCreation_KeepsItsIdentityAfterARestart()
    {
        var first = _store.BeginCreation("Hikers");
        await RestartAsync();

        Assert.Equal("Hikers", _store.Read().UnconfirmedName);
        Assert.Equal(first, _store.BeginCreation("Hikers"));
        Assert.NotEqual(first.OperationId, _store.BeginCreation("Runners").OperationId);
    }

    [Fact]
    public void CompletedCreation_BecomesCurrentAndTheNextOneIsNew()
    {
        _store.Replace([Crew]);
        var first = _store.BeginCreation("Chess");
        _store.CompleteCreation(Chess);

        var snapshot = _store.Read();
        Assert.Null(snapshot.UnconfirmedName);
        Assert.Equal("Chess", Assert.Single(snapshot.Groups, item => item.IsCurrent).Group.Name);
        Assert.NotEqual(first.OperationId, _store.BeginCreation("Chess").OperationId);
    }

    [Fact]
    public void UnansweredCreation_IsSettledWhenTheGroupAppears()
    {
        _store.BeginCreation("Chess");
        _store.Replace([Crew]);
        Assert.Equal("Chess", _store.Read().UnconfirmedName);

        _store.Replace([Crew, Chess]);

        Assert.Null(_store.Read().UnconfirmedName);
    }

    [Fact]
    public void SecondGroupWithAKnownName_IsNotSettledByTheFirst()
    {
        _store.Replace([Chess]);
        _store.BeginCreation("Chess");

        _store.Replace([Chess]);

        Assert.Equal("Chess", _store.Read().UnconfirmedName);
    }

    [Fact]
    public async Task OtherAccount_SeesNothing()
    {
        _store.Replace([Crew]);

        using var other = new GroupStore(await Factory().OpenAsync("other", Token));

        Assert.Empty(other.Read().Groups);
    }

    [Fact]
    public async Task EventsAndGroups_ShareTheAccountsDatabase()
    {
        using var events = new RsvpStore(await Factory().OpenAsync("account", Token));

        await Task.WhenAll(
            Task.Run(() => Repeat(() => _store.Replace([Crew, Chess])), Token),
            Task.Run(() => Repeat(() => events.DeletePlan(Guid.NewGuid())), Token));

        Assert.Equal(2, _store.Read().Groups.Count);
    }

    [Fact]
    public async Task DatabaseFromANewerApp_IsClosedWhenAStoreRefusesIt()
    {
        var forGroups = await Factory().OpenAsync("newer", Token);
        var forEvents = await Factory().OpenAsync("newer", Token);
        await using (var command = forGroups.CreateCommand())
        {
            command.CommandText = "PRAGMA user_version = 99;";
            await command.ExecuteNonQueryAsync(Token);
        }

        Assert.Throws<InvalidOperationException>(() => new GroupStore(forGroups));
        Assert.Throws<InvalidOperationException>(() => new RsvpStore(forEvents));

        Assert.Equal(ConnectionState.Closed, forGroups.State);
        Assert.Equal(ConnectionState.Closed, forEvents.State);
    }

    private static void Repeat(Action action)
    {
        for (var count = 0; count < 20; count++)
        {
            action();
        }
    }

    private async Task<long> CountAsync(string table)
    {
        await using var connection = await Factory().OpenAsync("account", Token);
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every caller passes a constant.
        command.CommandText = $"SELECT count(*) FROM {table};";
#pragma warning restore CA2100
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private AccountDatabaseFactory Factory() => new(_directory, _keys);

    private async Task<GroupStore> OpenAsync() => new(await Factory().OpenAsync("account", Token));

    private async Task RestartAsync()
    {
        _store.Dispose();
        _store = await OpenAsync();
    }
}
