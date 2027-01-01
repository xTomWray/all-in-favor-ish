using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Shortcuts;
using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Tests.Shortcuts;

/// <summary>A service in memory with one group of four, in which Taylor is signed in.</summary>
internal sealed class StubShortcutService : IShortcutService, IShortcutSession
{
    public static readonly Guid GroupId = Guid.NewGuid();
    public static readonly GroupMember Dee = new(Guid.NewGuid(), "Dee", GroupRole.Member, IsYou: false);
    public static readonly GroupMember Rae = new(Guid.NewGuid(), "Rae", GroupRole.Member, IsYou: false);
    public static readonly GroupMember Sam = new(Guid.NewGuid(), "Sam", GroupRole.Owner, IsYou: false);
    public static readonly GroupMember Taylor = new(Guid.NewGuid(), "Taylor", GroupRole.Member, IsYou: true);

    public bool IsSignedIn { get; set; } = true;

    public bool IsMember { get; set; } = true;

    public Exception? Failure { get; set; }

    public List<GroupMember> Members { get; } = [Dee, Rae, Sam, Taylor];

    public Dictionary<Guid, ShortcutChoice> Choices { get; } = new() { [Sam.MembershipId] = ShortcutChoice.Guys, [Rae.MembershipId] = ShortcutChoice.Girls };

    public Dictionary<Guid, SaveShortcutRequest> Saved { get; } = [];

    public List<Guid> SaveAttempts { get; } = [];

    public Task<IShortcutService?> OpenShortcutsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IShortcutService?>(IsSignedIn ? this : null);

    public Task<GroupShortcuts?> FindAsync(Guid groupId, CancellationToken cancellationToken) => AnswerAsync(IsMember
        ? new GroupShortcuts(
            [.. Members],
            Chose(ShortcutChoice.Guys),
            Chose(ShortcutChoice.Girls),
            [.. Saved.Select(item => new Shortcut(
                item.Key, item.Value.Name, [.. item.Value.MembershipIds.Where(id => Members.Exists(member => member.MembershipId == id))]))])
        : null);

    public async Task<bool> SaveAsync(Guid groupId, Guid shortcutId, SaveShortcutRequest request, CancellationToken cancellationToken)
    {
        SaveAttempts.Add(shortcutId);
        await AnswerAsync(true);
        if (!IsMember || request.MembershipIds.Any(id => !Members.Exists(member => member.MembershipId == id)))
        {
            return false;
        }

        Saved[shortcutId] = request;
        return true;
    }

    public async Task DeleteAsync(Guid groupId, Guid shortcutId, CancellationToken cancellationToken)
    {
        await AnswerAsync(true);
        Saved.Remove(shortcutId);
    }

    public Task<ShortcutChoice> ReadChoiceAsync(CancellationToken cancellationToken) =>
        AnswerAsync(Choices.GetValueOrDefault(Taylor.MembershipId));

    public async Task SaveChoiceAsync(ShortcutChoice choice, CancellationToken cancellationToken)
    {
        await AnswerAsync(true);
        Choices[Taylor.MembershipId] = choice;
    }

    private Guid[] Chose(ShortcutChoice choice) =>
        [.. Members.Select(member => member.MembershipId).Where(id => Choices.GetValueOrDefault(id) == choice)];

    private Task<T> AnswerAsync<T>(T answer) => Failure is null ? Task.FromResult(answer) : Task.FromException<T>(Failure);
}
