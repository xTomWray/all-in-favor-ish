using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Tests.Invitations;

/// <summary>A service, a phone's memory and a phone's apps, all in memory. Taylor is signed in and may offer one group.</summary>
internal sealed class StubInvitationService : IInvitationService, IInvitationSession, IJoinChoices, IMessageComposer
{
    public const string Code = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ";

    public static readonly GroupSummary Crew = new(Guid.NewGuid(), "Weekend Crew", GroupRole.Member);

    public bool IsSignedIn { get; set; } = true;

    public Exception? Failure { get; set; }

    public InvitationRefusal? Refusal { get; set; }

    public List<GroupSummary> Groups { get; } = [Crew];

    public List<SentInvitation> Sent { get; } = [];

    public List<ReceivedInvitation> Received { get; } = [];

    public List<(Guid Id, CreateInvitationRequest Request)> Creations { get; } = [];

    public List<(string? Code, bool JoinGroup)> Acceptances { get; } = [];

    public List<Guid> Confirmed { get; } = [];

    public HashSet<Guid> Cleared { get; } = [];

    public GroupSettings? Settings { get; set; } = new(AppInvitePolicy.OwnerOnly);

    public bool CanSaveSettings { get; set; } = true;

    public bool HasApps { get; set; } = true;

    public List<string> Opened { get; } = [];

    public string? Clipboard { get; private set; }

    public static ReceivedInvitation FromTaylor(bool isAvailable = true, bool withGroup = true) => new(
        Guid.NewGuid(),
        "Taylor",
        withGroup ? new OfferedGroup("Weekend Crew", isAvailable) : null,
        InvitationStatus.Open,
        JoinsGroup: false,
        DateTimeOffset.UnixEpoch,
        NeedsConfirmation: true);

    public static SentInvitation ForMorgan(InvitationStatus status = InvitationStatus.Open, string? group = "Weekend Crew") => new(
        Guid.NewGuid(),
        "Morgan",
        group,
        status,
        status == InvitationStatus.Open ? null : "Morgan Reed",
        JoinsGroup: status != InvitationStatus.Open && group is not null,
        Code,
        DateTimeOffset.UnixEpoch,
        NeedsConfirmation: true);

    public Task<IInvitationService?> OpenInvitationsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IInvitationService?>(IsSignedIn ? this : null);

    public Task<InvitationList> ListAsync(CancellationToken cancellationToken) => AnswerAsync(() => new InvitationList([.. Sent], [.. Received]));

    public Task<IReadOnlyList<GroupSummary>> ListGroupsAsync(CancellationToken cancellationToken) =>
        AnswerAsync<IReadOnlyList<GroupSummary>>(() => [.. Groups]);

    public Task<SentInvitation> CreateAsync(Guid invitationId, CreateInvitationRequest request, CancellationToken cancellationToken)
    {
        Creations.Add((invitationId, request));
        return ChangeAsync(() => ForMorgan());
    }

    public Task WithdrawAsync(Guid invitationId, CancellationToken cancellationToken) =>
        ChangeAsync(() => Sent.RemoveAll(item => item.InvitationId == invitationId));

    public Task ConfirmAsync(Guid invitationId, CancellationToken cancellationToken) => ChangeAsync(() =>
    {
        Confirmed.Add(invitationId);
        return Sent.RemoveAll(item => item.InvitationId == invitationId);
    });

    public Task<ReceivedInvitation?> OpenAsync(string code, CancellationToken cancellationToken) =>
        AnswerAsync(() => code == Code ? Received.FirstOrDefault() : null);

    public Task<ReceivedInvitation> AcceptAsync(Guid invitationId, string? code, bool joinGroup, CancellationToken cancellationToken)
    {
        Acceptances.Add((code, joinGroup));
        return ChangeAsync(() => Received.Single(item => item.InvitationId == invitationId) with
        {
            Status = InvitationStatus.Waiting,
            JoinsGroup = joinGroup,
        });
    }

    public Task<GroupSettings?> ReadSettingsAsync(Guid groupId, CancellationToken cancellationToken) => AnswerAsync(() => Settings);

    public Task<bool> SaveSettingsAsync(Guid groupId, GroupSettings settings, CancellationToken cancellationToken) => AnswerAsync(() =>
    {
        Settings = CanSaveSettings ? settings : Settings;
        return CanSaveSettings;
    });

    public bool IsCleared(Guid invitationId) => Cleared.Contains(invitationId);

    public void Save(Guid invitationId, bool isCleared) => _ = isCleared ? Cleared.Add(invitationId) : Cleared.Remove(invitationId);

    public Task<bool> ComposeTextAsync(string message) => ComposeAsync(message);

    public Task<bool> ComposeEmailAsync(string subject, string message) => ComposeAsync(message);

    public Task ShareAsync(string message) => ComposeAsync(message);

    public Task CopyAsync(string message)
    {
        Clipboard = message;
        return Task.CompletedTask;
    }

    private Task<bool> ComposeAsync(string message)
    {
        if (HasApps)
        {
            Opened.Add(message);
        }

        return Task.FromResult(HasApps);
    }

    private Task<T> AnswerAsync<T>(Func<T> answer) => Failure is null ? Task.FromResult(answer()) : Task.FromException<T>(Failure);

    private Task<T> ChangeAsync<T>(Func<T> change) =>
        Refusal is { } reason ? Task.FromException<T>(new InvitationRefusedException(reason)) : AnswerAsync(change);
}
