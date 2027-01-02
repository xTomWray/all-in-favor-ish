using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Invitations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Groups;

/// <summary>Drives the screen with what a group's owner decides. Everybody else can only read it.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's invitations, which the settings are about.</param>
public sealed partial class GroupSettingsViewModel(IInvitationSession session) : ObservableObject
{
    private IInvitationService? _service;
    private bool _isApplying;
    private bool _isSaving;
    private bool _saved;

    /// <summary>Gets the group.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOwner))]
    [NotifyPropertyChangedFor(nameof(Heading))]
    public partial GroupDetails? Group { get; private set; }

    /// <summary>Gets the group's name.</summary>
    public string Heading => Group?.Name ?? string.Empty;

    /// <summary>Gets a value indicating whether the person owns the group.</summary>
    public bool IsOwner => Group?.Role == GroupRole.Owner;

    /// <summary>Gets or sets a value indicating whether every member may offer the group. An owner's change is saved at once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PolicyText))]
    public partial bool MembersMayInvite { get; set; }

    /// <summary>Gets the rule as a sentence.</summary>
    public string PolicyText => MembersMayInvite
        ? "Every member can offer this group when they invite somebody."
        : "Only the owner can offer this group when they invite somebody.";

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

    /// <summary>Gets a value indicating whether the settings can be shown.</summary>
    public bool IsReady => State == InvitationsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the settings.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == InvitationsState.Unavailable;

    /// <summary>Gets why there are no settings to show, or an empty string when there are.</summary>
    public string StateText => State switch
    {
        InvitationsState.Loading => "Opening the group…",
        InvitationsState.Ready => string.Empty,
        InvitationsState.SignedOut => "Sign in to see this group",
        InvitationsState.Unusable => "You're not in this group any more",
        _ => "The group can't be shown right now. Check your connection.",
    };

    /// <summary>Gets why the last change wasn't saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Reads a group's settings.</summary>
    /// <param name="group">The group.</param>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public Task OpenAsync(GroupDetails group)
    {
        Group = group;
        return LoadAsync();
    }

    partial void OnMembersMayInviteChanged(bool value)
    {
        if (!_isApplying && !_isSaving && _service is { } service && Group is { } group)
        {
            _ = SaveAsync(service, group.GroupId);
        }
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        if (Group is not { } group)
        {
            return;
        }

        State = InvitationsState.Loading;
        try
        {
            _service = await session.OpenInvitationsAsync(CancellationToken.None);
            if (_service is null)
            {
                State = InvitationsState.SignedOut;
                return;
            }

            if (await _service.ReadSettingsAsync(group.GroupId, CancellationToken.None) is not { } settings)
            {
                State = InvitationsState.Unusable;
                return;
            }

            _saved = settings.AppInvites == AppInvitePolicy.AllMembers;
            Apply(_saved);
            State = InvitationsState.Ready;
        }
#pragma warning disable CA1031 // Whatever failed, the person can only try again.
        catch (Exception)
#pragma warning restore CA1031
        {
            State = InvitationsState.Unavailable;
        }
    }

    // One save at a time. A tap during a save is sent after it, so the last choice always wins.
    private async Task SaveAsync(IInvitationService service, Guid groupId)
    {
        _isSaving = true;
        ErrorText = null;
        try
        {
            while (MembersMayInvite != _saved)
            {
                var wanted = MembersMayInvite;
                if (!await service.SaveSettingsAsync(
                    groupId, new GroupSettings(wanted ? AppInvitePolicy.AllMembers : AppInvitePolicy.OwnerOnly), CancellationToken.None))
                {
                    Apply(_saved);
                    ErrorText = "Only the group's owner can change this.";
                    return;
                }

                _saved = wanted;
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            Apply(_saved);
            ErrorText = "Your choice couldn't be saved. Try again when you're online.";
        }
        finally
        {
            _isSaving = false;
        }
    }

    // Shows a choice without saving it.
    private void Apply(bool membersMayInvite)
    {
        _isApplying = true;
        MembersMayInvite = membersMayInvite;
        _isApplying = false;
    }
}
