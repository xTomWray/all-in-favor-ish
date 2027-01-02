using AllInFavorish.Contracts.Invitations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Invitations;

/// <summary>Drives the screen on which the recipient decides about one invitation. Only Accept changes anything.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's invitations.</param>
/// <param name="choices">Remembers a cleared Join on this phone.</param>
public sealed partial class ReceivedInvitationViewModel(IInvitationSession session, IJoinChoices choices) : ObservableObject
{
    private IInvitationService? _service;
    private string? _code;
    private Guid _invitationId;
    private bool _isApplying;

    /// <summary>Gets the invitation as the service described it last, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyPropertyChangedFor(nameof(OffersJoin))]
    [NotifyPropertyChangedFor(nameof(JoinText))]
    [NotifyPropertyChangedFor(nameof(OfferText))]
    [NotifyPropertyChangedFor(nameof(AcceptText))]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    [NotifyPropertyChangedFor(nameof(ResultText))]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    public partial ReceivedInvitation? Invitation { get; private set; }

    /// <summary>Gets who sent it.</summary>
    public string Heading => Invitation is null ? string.Empty : $"{Invitation.SenderName} invited you";

    /// <summary>Gets a value indicating whether the person can choose to join the offered group.</summary>
    public bool OffersJoin => Invitation is { Status: InvitationStatus.Open, Group.IsAvailable: true };

    /// <summary>Gets the text beside the box.</summary>
    public string JoinText => $"Join {Invitation?.Group?.Name}";

    /// <summary>Gets or sets a value indicating whether the person wants to join the offered group. It starts as true.</summary>
    /// <remarks>A cleared choice is remembered on this phone, also when the invitation is opened again from another message.</remarks>
    [ObservableProperty]
    public partial bool JoinsGroup { get; set; }

    /// <summary>Gets what accepting does.</summary>
    public string OfferText => Invitation switch
    {
        null => string.Empty,
        { Group: { IsAvailable: false } group } =>
            $"“{group.Name}” can't be joined with this invitation any more. {Invitation.SenderName} may have left it or may not offer it now. You can still be friends without it.",
        { NeedsConfirmation: true } => $"If you accept, {Invitation.SenderName} confirms that it's you. Then you're friends here.",
        _ => $"If you accept, you and {Invitation.SenderName} are friends here.",
    };

    /// <summary>Gets the text of the button that accepts.</summary>
    public string AcceptText => Invitation is { Group.IsAvailable: false } ? "Be friends only" : "Accept";

    /// <summary>Gets a value indicating whether the person can still decide.</summary>
    public bool CanAccept => Invitation is { Status: InvitationStatus.Open };

    /// <summary>Gets what the person's decision did, or an empty string before it.</summary>
    public string ResultText => Invitation switch
    {
        { Status: InvitationStatus.Waiting, JoinsGroup: true, Group: { } group } =>
            $"You accepted. Once {Invitation.SenderName} confirms that it's you, you're friends and you're in “{group.Name}”.",
        { Status: InvitationStatus.Waiting } => $"You accepted. Once {Invitation.SenderName} confirms that it's you, you're friends.",
        { Status: InvitationStatus.Accepted, JoinsGroup: true, Group: { } group } =>
            $"You and {Invitation.SenderName} are friends, and you're in “{group.Name}”.",
        { Status: InvitationStatus.Accepted } => $"You and {Invitation.SenderName} are friends.",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether <see cref="ResultText"/> has a message.</summary>
    public bool HasResult => ResultText.Length > 0;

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

    /// <summary>Gets a value indicating whether the invitation can be shown.</summary>
    public bool IsReady => State == InvitationsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the invitation.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State is InvitationsState.Unavailable or InvitationsState.SignedOut;

    /// <summary>Gets why there is no invitation to show, or an empty string when there is.</summary>
    public string StateText => State switch
    {
        InvitationsState.Loading => "Opening the invitation…",
        InvitationsState.Ready => string.Empty,
        InvitationsState.SignedOut => "Sign in to see this invitation. It stays as it is until then.",
        InvitationsState.Unusable =>
            "You can't use this invitation. It may have expired, been used or withdrawn, or be for somebody else. Ask for a new one.",
        _ => "The invitation can't be shown right now. Check your connection.",
    };

    /// <summary>Gets what went wrong with the last attempt to accept, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Looks at the invitation behind a link.</summary>
    /// <param name="code">The code from the link.</param>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public Task OpenAsync(string code)
    {
        _code = code;
        return LoadAsync();
    }

    /// <summary>Looks at an invitation that was sent to the person's account.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public Task OpenAsync(Guid invitationId)
    {
        _code = null;
        _invitationId = invitationId;
        return LoadAsync();
    }

    partial void OnJoinsGroupChanged(bool value)
    {
        if (!_isApplying && Invitation is { } invitation)
        {
            choices.Save(invitation.InvitationId, isCleared: !value);
        }
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        State = InvitationsState.Loading;
        Invitation = null;
        try
        {
            _service = await session.OpenInvitationsAsync(CancellationToken.None);
            if (_service is null)
            {
                State = InvitationsState.SignedOut;
                return;
            }

            var found = _code is { } code
                ? await _service.OpenAsync(code, CancellationToken.None)
                : (await _service.ListAsync(CancellationToken.None)).Received.FirstOrDefault(item => item.InvitationId == _invitationId);
            if (found is null)
            {
                State = InvitationsState.Unusable;
                return;
            }

            _isApplying = true;
            JoinsGroup = found.Group is not null && !choices.IsCleared(found.InvitationId);
            _isApplying = false;
            Invitation = found;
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
    private async Task AcceptAsync()
    {
        if (_service is not { } service || Invitation is not { } invitation)
        {
            return;
        }

        ErrorText = null;
        try
        {
            Invitation = await service.AcceptAsync(invitation.InvitationId, _code, OffersJoin && JoinsGroup, CancellationToken.None);
        }
        catch (InvitationRefusedException)
        {
            // The screen shows what is left, which can be to be friends without the group. The person decides again.
            await LoadAsync();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = "Your answer didn't arrive. Try again when you're online.";
        }
    }
}
