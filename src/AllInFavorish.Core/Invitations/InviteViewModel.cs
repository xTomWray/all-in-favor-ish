using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Invitations;
using AllInFavorish.Core.Friends;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Invitations;

/// <summary>Drives the form that invites one person, with one permitted group or none.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's invitations.</param>
/// <param name="friendSession">Opens the account's friends, who can be invited into a group.</param>
public sealed partial class InviteViewModel(IInvitationSession session, IFriendSession friendSession) : ObservableObject
{
    private IInvitationService? _service;
    private GroupDetails? _wantedGroup;
    private InvitedPerson? _wantedPerson;
    private Guid _invitationId;
    private CreateInvitationRequest? _attempted;

    /// <summary>Gets whom the person can invite: somebody new or a friend.</summary>
    public ObservableCollection<InvitedPerson> People { get; } = [];

    /// <summary>Gets no group, and the groups that the person may offer now.</summary>
    public ObservableCollection<GroupChoice> Groups { get; } = [];

    /// <summary>Gets or sets whom to invite.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsName))]
    public partial InvitedPerson? Person { get; set; }

    /// <summary>Gets or sets the group to offer. Null means that the person has to choose again.</summary>
    [ObservableProperty]
    public partial GroupChoice? Group { get; set; }

    /// <summary>Gets or sets what the person calls somebody new.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    /// <summary>Gets a value indicating whether <see cref="NewName"/> is needed.</summary>
    public bool NeedsName => Person is { FriendshipId: null };

    /// <summary>Gets why the group that the person came from can't be offered, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGroupNote))]
    public partial string? GroupNote { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="GroupNote"/> has a message.</summary>
    public bool HasGroupNote => GroupNote is not null;

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial InvitationsState State { get; private set; }

    /// <summary>Gets a value indicating whether the service hasn't answered yet.</summary>
    public bool IsLoading => State == InvitationsState.Loading;

    /// <summary>Gets a value indicating whether the form can be used.</summary>
    public bool IsReady => State == InvitationsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the form.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == InvitationsState.Unavailable;

    /// <summary>Gets why there is no form, or an empty string when there is.</summary>
    public string StateText => State switch
    {
        InvitationsState.Loading => "Looking up your groups…",
        InvitationsState.Ready => string.Empty,
        InvitationsState.SignedOut => "Sign in to invite somebody",
        _ => "You can't invite anybody right now. Check your connection.",
    };

    /// <summary>Gets why no invitation was made, or null when nothing is wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Gets the new invitation once there is one, so the next screen can share it.</summary>
    [ObservableProperty]
    public partial SentInvitation? Created { get; private set; }

    /// <summary>Fills in the form. Call it once for each screen.</summary>
    /// <param name="group">The group to preselect, or null.</param>
    /// <param name="person">The friend or the person in a friend's list, or null to choose here.</param>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public Task OpenAsync(GroupDetails? group, InvitedPerson? person)
    {
        _wantedGroup = group;
        _wantedPerson = person;
        return LoadAsync();
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        State = InvitationsState.Loading;
        try
        {
            _service = await session.OpenInvitationsAsync(CancellationToken.None);
            var friends = await friendSession.OpenFriendsAsync(CancellationToken.None);
            if (_service is null || friends is null)
            {
                State = InvitationsState.SignedOut;
                return;
            }

            IReadOnlyList<InvitedPerson> people = _wantedPerson is { } wanted
                ? [wanted]
                :
                [
                    InvitedPerson.SomebodyNew,
                    .. (await friends.ListAsync(CancellationToken.None))
                        .Select(friend => new InvitedPerson(friend.DisplayName, friend.FriendshipId, null)),
                ];
            var groups = await _service.ListGroupsAsync(CancellationToken.None);
            Show(people, groups);
            State = InvitationsState.Ready;
        }
#pragma warning disable CA1031 // Whatever failed, the person can only try again.
        catch (Exception)
#pragma warning restore CA1031
        {
            State = InvitationsState.Unavailable;
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        ErrorText = FindProblem();
        if (HasError || _service is not { } service || Person is not { } person || Group is not { } group)
        {
            return;
        }

        var request = new CreateInvitationRequest(
            group.GroupId, NeedsName ? NewName.Trim() : null, person.FriendshipId, person.PersonId);
        if (request != _attempted)
        {
            // The same request keeps its identifier, so that a save without an answer can be repeated without making two.
            _invitationId = Guid.NewGuid();
            _attempted = request;
        }

        try
        {
            Created = await service.CreateAsync(_invitationId, request, CancellationToken.None);
        }
        catch (InvitationRefusedException refused) when (refused.Reason == InvitationRefusal.GroupUnavailable)
        {
            await LoadAsync();
            Group = null;
            ErrorText = $"You can't offer “{group.Name}” any more. Choose again what to offer.";
        }
        catch (InvitationRefusedException refused)
        {
            ErrorText = refused.Reason == InvitationRefusal.AlreadyInvited
                ? $"{person.Name} already has this invitation from you. You'll find it under Invitations."
                : "This person can't be invited any more.";
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = "The invitation couldn't be made. Try again when you're online.";
        }
    }

    private string? FindProblem()
    {
        if (Person is null)
        {
            return "Choose whom to invite.";
        }

        if (NeedsName && string.IsNullOrWhiteSpace(NewName))
        {
            return "Write a name, so that you recognize the invitation later.";
        }

        if (Group is null)
        {
            return "Choose a group, or No group.";
        }

        return Person.IsFriend && Group.GroupId is null ? $"You and {Person.Name} are friends already, so choose a group." : null;
    }

    private void Show(IReadOnlyList<InvitedPerson> people, IReadOnlyList<GroupSummary> groups)
    {
        // A choice that the person made before a reload stays, as long as it is still possible.
        var person = Person;
        var groupId = Group is { } chosen ? chosen.GroupId : _wantedGroup?.GroupId;
        Replace(People, people);
        Replace(Groups, [GroupChoice.NoGroup, .. groups.Select(group => new GroupChoice(group.Name, group.GroupId))]);
        Person = People.FirstOrDefault(item => item == person) ?? People[0];
        Group = Groups.FirstOrDefault(item => item.GroupId == groupId) ?? GroupChoice.NoGroup;
        GroupNote = _wantedGroup is { } wanted && groups.All(group => group.GroupId != wanted.GroupId)
            ? $"Only the owner can offer “{wanted.Name}”. You can still invite somebody without it."
            : null;
    }

    private static void Replace<T>(ObservableCollection<T> shown, IReadOnlyList<T> current)
    {
        shown.Clear();
        foreach (var item in current)
        {
            shown.Add(item);
        }
    }
}
