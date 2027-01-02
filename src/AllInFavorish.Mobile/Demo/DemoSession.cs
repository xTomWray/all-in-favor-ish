using System.Net.Http.Headers;
using System.Reflection;
using AllInFavorish.Core.Events;
using AllInFavorish.Core.Friends;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Invitations;
using AllInFavorish.Core.Partners;
using AllInFavorish.Core.Rsvps;
using AllInFavorish.Core.Shortcuts;
using AllInFavorish.Local;
using AllInFavorish.Local.Friends;
using AllInFavorish.Local.Groups;
using AllInFavorish.Local.Invitations;
using AllInFavorish.Local.Partners;
using AllInFavorish.Local.Rsvps;
using AllInFavorish.Local.Shortcuts;
using AllInFavorish.Mobile.Demo.Fixtures;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Signs in a synthetic account, with either one fictional dinner or a demo file. Debug builds only.</summary>
/// <param name="databases">Opens the encrypted stores.</param>
/// <param name="clock">Stands still while a demo file is open.</param>
internal sealed class DemoSession(AccountDatabaseFactory databases, DemoClock clock)
    : IAccountSession, IGroupSession, IFriendSession, IShortcutSession, IInvitationSession, IPartnerSession, ISharedEvents, IDisposable
{
    private const string DinnerAccount = "synthetic-demo-account";
    private const string OpenFile = "demo.open-file";
    private const string OpenPerson = "demo.open-person";

    // The local server's name for the person whose phone shows the dinner. docs/server.md lists everybody.
    private const string DinnerPerson = "dinner";

    private static readonly string ServerPort = typeof(DemoSession).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(data => data.Key == "LocalServerPort").Value!;

    // An Android virtual phone reaches the computer it runs on at this address. An iPhone simulator shares its network.
    private static readonly Uri LocalServer = new(DeviceInfo.Platform == DevicePlatform.Android ? $"http://10.0.2.2:{ServerPort}" : $"http://localhost:{ServerPort}");
    private static readonly Guid DinnerId = new("0b9a7c52-3f0e-4d53-9a51-6f1f0f5b7d10");

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly FixtureLoader _loader = new(databases);
    private RsvpStore? _store;
    private RsvpRepository? _repository;
    private HttpClient? _http;
    private GroupStore? _groupStore;
    private GroupRepository? _groups;
    private FriendClient? _friends;
    private ShortcutClient? _shortcuts;
    private InvitationClient? _invitations;
    private PartnerClient? _partners;

    /// <summary>The file with the 12 friends.</summary>
    public const string TwelveFriends = "synthetic-ci.json";

    /// <summary>The file with more people, groups and plans.</summary>
    public const string LargeGroup = "synthetic-large.json";

    /// <summary>Gets the open demo file, or null while the dinner is shown.</summary>
    public LoadedFixture? Loaded { get; private set; }

    /// <inheritdoc/>
    public Task<RsvpRepository?> OpenAsync(CancellationToken cancellationToken) => OpenedAsync(() => _repository, cancellationToken);

    /// <inheritdoc/>
    public Task<GroupRepository?> OpenGroupsAsync(CancellationToken cancellationToken) => OpenedAsync(() => _groups, cancellationToken);

    /// <inheritdoc/>
    public Task<IFriendService?> OpenFriendsAsync(CancellationToken cancellationToken) =>
        OpenedAsync<IFriendService?>(() => _friends, cancellationToken);

    /// <inheritdoc/>
    public Task<IShortcutService?> OpenShortcutsAsync(CancellationToken cancellationToken) =>
        OpenedAsync<IShortcutService?>(() => _shortcuts, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<EventSnapshot>?> ListSharedAsync(Guid friendshipId, CancellationToken cancellationToken) =>
        OpenedAsync<IReadOnlyList<EventSnapshot>?>(
            () => Loaded is { } loaded && FixtureLoader.SharedEventIds(loaded.Fixture, friendshipId) is { } shared
                ? [.. loaded.Store.List().Select(saved => saved.Event).Where(item => shared.Contains(item.EventId))]
                : null,
            cancellationToken);

    /// <inheritdoc/>
    public Task<IInvitationService?> OpenInvitationsAsync(CancellationToken cancellationToken) =>
        OpenedAsync<IInvitationService?>(() => _invitations, cancellationToken);

    /// <inheritdoc/>
    public Task<IPartnerService?> OpenPartnersAsync(CancellationToken cancellationToken) =>
        OpenedAsync<IPartnerService?>(() => _partners, cancellationToken);

    /// <summary>Shows a demo file. Answers that were given in it earlier are kept.</summary>
    /// <param name="file">One of this class's two files.</param>
    /// <returns>A task that completes once it is open.</returns>
    public Task LoadFixtureAsync(string file) => ChangeAsync(file, startOver: false);

    /// <summary>Makes this the phone of somebody else in the open demo file, to try both sides of an invitation.</summary>
    /// <remarks>Their plans start over each time. Friends, groups and invitations are on the local server and stay.</remarks>
    /// <param name="personId">The person's identifier in the file.</param>
    /// <returns>A task that completes once it is open. Nothing happens while the dinner is shown.</returns>
    public Task UseAsAsync(string personId) => Loaded is { } loaded
        ? ChangeAsync(loaded.Fixture.Profile + ".json", startOver: personId != loaded.Fixture.ActorId, personId)
        : Task.CompletedTask;

    /// <summary>Shows a demo file as it was at first, also on the local server. The other file and the dinner are not touched.</summary>
    /// <param name="file">One of this class's two files.</param>
    /// <returns>True when friends and groups started over too, or false when the server didn't do it.</returns>
    public async Task<bool> ResetFixtureAsync(string file)
    {
        await ChangeAsync(file, startOver: true).ConfigureAwait(false);
        return await ExclusivelyAsync(ResetServerAsync, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Shows the one dinner again.</summary>
    /// <returns>A task that completes once it is open.</returns>
    public Task ShowDinnerAsync() => ChangeAsync(file: null, startOver: false);

    /// <summary>Closes the store.</summary>
    public void Dispose()
    {
        Close();
        _gate.Dispose();
    }

    private static async Task<byte[]> ReadFixtureAsync(string file)
    {
        var stream = typeof(DemoSession).Assembly.GetManifestResourceStream(file)
            ?? throw new InvalidOperationException("The demo file is missing from this build.");
        await using (stream.ConfigureAwait(false))
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy).ConfigureAwait(false);
            return copy.ToArray();
        }
    }

    private async Task<bool> ResetServerAsync()
    {
        try
        {
            using var answer = await _http!.PostAsync(new Uri("development/demo/reset", UriKind.Relative), content: null).ConfigureAwait(false);
            return answer.IsSuccessStatusCode;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private Task<bool> ChangeAsync(string? file, bool startOver, string? personId = null) => ExclusivelyAsync(
        async () =>
        {
            await SwitchAsync(file, personId, startOver).ConfigureAwait(false);
            Preferences.Set(OpenFile, file);
            Preferences.Set(OpenPerson, personId);
            return true;
        },
        CancellationToken.None);

    // Opening unlocks a key and reads the disk, so it stays off the main thread.
    private async Task<T> ExclusivelyAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(work, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private Task<T> OpenedAsync<T>(Func<T> result, CancellationToken cancellationToken) => ExclusivelyAsync(
        async () =>
        {
            // The last choice also holds after a restart.
            if (_repository is null || _groups is null)
            {
                await SwitchAsync(Preferences.Get(OpenFile, null), Preferences.Get(OpenPerson, null), startOver: false).ConfigureAwait(false);
            }

            return result();
        },
        cancellationToken);

    private void Close()
    {
        _groups = null;
        _friends = null;
        _shortcuts = null;
        _invitations = null;
        _partners = null;
        _http?.Dispose();
        _groupStore?.Dispose();
        _repository = null;
        _store?.Dispose();
        _http = null;
        _groupStore = null;
        _store = null;
    }

    private async Task SwitchAsync(string? file, string? personId, bool startOver)
    {
        Close();
        Loaded = null;
        clock.Run();

        if (file is not null)
        {
            var json = await ReadFixtureAsync(file).ConfigureAwait(false);
            Loaded = await _loader.OpenAsync(json, startOver, personId).ConfigureAwait(false);
            _store = Loaded.Store;
            clock.Stop(Loaded.Fixture.Clock);
        }
        else
        {
            _store = await OpenDinnerAsync().ConfigureAwait(false);
        }

        _repository = new RsvpRepository(_store, new RsvpSynchronizer(_store, new OfflineRsvpService()));

        // Groups have a connection of their own, because each store runs its transactions independently.
        _groupStore = await OpenGroupStoreAsync(Loaded?.Account ?? DinnerAccount).ConfigureAwait(false);
        _http = new HttpClient(new FailureLog(new HttpClientHandler())) { BaseAddress = LocalServer, Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", $"test-{Loaded?.Fixture.ViewerId ?? DinnerPerson}");
        _friends = new FriendClient(_http);
        _shortcuts = new ShortcutClient(_http);
        _invitations = new InvitationClient(_http);
        _partners = new PartnerClient(_http);
        _groups = new GroupRepository(_groupStore, new GroupClient(_http));
    }

    private async Task<GroupStore> OpenGroupStoreAsync(string account)
    {
        var connection = await databases.OpenAsync(account).ConfigureAwait(false);
        try
        {
            return new GroupStore(connection);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<RsvpStore> OpenDinnerAsync()
    {
        var connection = await databases.OpenAsync(DinnerAccount).ConfigureAwait(false);
        try
        {
            var store = new RsvpStore(connection);
            if (store.Find(DinnerId) is null)
            {
                store.Refresh(CreateDinner());
            }

            return store;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    // Half past six in the evening, one week after the first launch.
    private EventSnapshot CreateDinner()
    {
        var startsAt = clock.GetLocalNow().Date.AddDays(7).AddHours(18.5);
        return new EventSnapshot(
            DinnerId,
            "Fictional Friends Dinner",
            new DateTimeOffset(startsAt, clock.LocalTimeZone.GetUtcOffset(startsAt)),
            "The Imaginary Bistro",
            "Alex Example",
            EditVersion: 1,
            ScheduleRevision: 1,
            IsCancelled: false,
            GoingCount: 0,
            ConfirmedAnswer: null,
            AnswerVersion: 0,
            Address: "12 Imaginary Lane, Example Town");
    }
}
