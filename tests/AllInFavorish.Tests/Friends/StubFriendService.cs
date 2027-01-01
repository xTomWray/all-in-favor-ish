using AllInFavorish.Contracts.Friends;
using AllInFavorish.Core.Friends;

namespace AllInFavorish.Tests.Friends;

/// <summary>A service in memory, in which Taylor is friends with Jules.</summary>
internal sealed class StubFriendService : IFriendService, IFriendSession
{
    public static readonly FriendSummary Jules = new(Guid.NewGuid(), "Jules Park");

    public bool IsSignedIn { get; set; } = true;

    public Exception? Failure { get; set; }

    public List<FriendSummary> Friends { get; } = [Jules];

    public List<ListedPerson> People { get; } = [new(Guid.NewGuid(), "Ari Finch"), new(Guid.NewGuid(), "Morgan Reed")];

    public List<BlockedPerson> Blocked { get; } = [];

    public FriendSettings Settings { get; private set; } = new(ShowInFriendsLists: true);

    public List<bool> Saves { get; } = [];

    public List<string> Searches { get; } = [];

    /// <summary>Gets answers that a test holds back, by search.</summary>
    public Dictionary<string, Task> Gates { get; } = [];

    public Task SaveGate { get; set; } = Task.CompletedTask;

    public Task<IFriendService?> OpenFriendsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IFriendService?>(IsSignedIn ? this : null);

    public Task<IReadOnlyList<FriendSummary>> ListAsync(CancellationToken cancellationToken) => AnswerAsync<IReadOnlyList<FriendSummary>>([.. Friends]);

    public async Task<IReadOnlyList<ListedPerson>?> BrowseAsync(Guid friendshipId, string search, CancellationToken cancellationToken)
    {
        Searches.Add(search);
        await Gates.GetValueOrDefault(search, Task.CompletedTask);
        return await AnswerAsync<IReadOnlyList<ListedPerson>?>(Friends.Exists(friend => friend.FriendshipId == friendshipId)
            ? [.. People.Where(person => person.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))]
            : null);
    }

    public async Task RemoveAsync(Guid friendshipId, CancellationToken cancellationToken)
    {
        await AnswerAsync(true);
        Friends.RemoveAll(friend => friend.FriendshipId == friendshipId);
    }

    public Task<IReadOnlyList<BlockedPerson>> ListBlocksAsync(CancellationToken cancellationToken) => AnswerAsync<IReadOnlyList<BlockedPerson>>([.. Blocked]);

    public async Task<bool> BlockAsync(Guid personId, Guid? throughFriendshipId, CancellationToken cancellationToken)
    {
        await AnswerAsync(true);
        return (throughFriendshipId is null
            ? Friends.RemoveAll(friend => friend.FriendshipId == personId)
            : People.RemoveAll(person => person.PersonId == personId)) > 0;
    }

    public async Task UnblockAsync(Guid personId, CancellationToken cancellationToken)
    {
        await AnswerAsync(true);
        Blocked.RemoveAll(person => person.PersonId == personId);
    }

    public Task<FriendSettings> ReadSettingsAsync(CancellationToken cancellationToken) => AnswerAsync(Settings);

    public async Task SaveSettingsAsync(FriendSettings settings, CancellationToken cancellationToken)
    {
        Saves.Add(settings.ShowInFriendsLists);
        await SaveGate;
        await AnswerAsync(true);
        Settings = settings;
    }

    private Task<T> AnswerAsync<T>(T answer) => Failure is null ? Task.FromResult(answer) : Task.FromException<T>(Failure);
}
