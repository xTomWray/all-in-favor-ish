using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Invitations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Invitations;

/// <summary>Drives the screen with the invitations that the person received and sent.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's invitations.</param>
public sealed partial class InvitationsViewModel(IInvitationSession session) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private IInvitationService? _service;

    /// <summary>Gets what is for this person, newest first.</summary>
    public ObservableCollection<ReceivedInvitationItem> Received { get; } = [];

    /// <summary>Gets what this person sent, newest first.</summary>
    public ObservableCollection<SentInvitationItem> Sent { get; } = [];

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(HasStateText))]
    public partial InvitationsState State { get; private set; }

    /// <summary>Gets a value indicating whether the service hasn't answered yet.</summary>
    public bool IsLoading => State == InvitationsState.Loading;

    /// <summary>Gets a value indicating whether the lists are current.</summary>
    public bool IsReady => State == InvitationsState.Ready;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == InvitationsState.Unavailable;

    /// <summary>Gets why there is nothing to show, or an empty string when there is.</summary>
    public string StateText => State switch
    {
        InvitationsState.Loading => "Opening your invitations…",
        InvitationsState.SignedOut => "Sign in to see your invitations",
        InvitationsState.Ready => Received.Count + Sent.Count == 0 ? "No open invitations" : string.Empty,
        _ => "Your invitations can't be shown right now. Check your connection.",
    };

    /// <summary>Gets a value indicating whether <see cref="StateText"/> has a message.</summary>
    public bool HasStateText => StateText.Length > 0;

    /// <summary>Gets a value indicating whether anything was sent to this person.</summary>
    public bool HasReceived => Received.Count > 0;

    /// <summary>Gets a value indicating whether this person has unfinished invitations of their own.</summary>
    public bool HasSent => Sent.Count > 0;

    /// <summary>Gets or sets the link or the whole message that the person pasted.</summary>
    [ObservableProperty]
    public partial string Pasted { get; set; } = string.Empty;

    /// <summary>Gets what went wrong with the last action, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Asks the service for the current invitations.</summary>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public async Task ActivateAsync()
    {
        Deactivate();
        _active = new CancellationTokenSource();
        var token = _active.Token;
        ErrorText = null;
        try
        {
            var service = await session.OpenInvitationsAsync(token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(service, _service))
            {
                // What belongs to another account must go before the first answer.
                _service = service;
                Show(InvitationsState.Loading, [], []);
            }

            if (service is null)
            {
                Show(InvitationsState.SignedOut, [], []);
                return;
            }

            var list = await service.ListAsync(token);
            token.ThrowIfCancellationRequested();
            Show(InvitationsState.Ready, list.Received, list.Sent);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The screen closed or a newer attempt took over.
        }
#pragma warning disable CA1031 // Whatever failed, there is nothing that can be shown safely.
        catch (Exception)
#pragma warning restore CA1031
        {
            if (!token.IsCancellationRequested)
            {
                Show(InvitationsState.Unavailable, [], []);
            }
        }
    }

    /// <summary>Stops waiting for answers. A change that was sent still counts.</summary>
    public void Deactivate()
    {
        _active?.Cancel();
        _active?.Dispose();
        _active = null;
    }

    /// <summary>Stops waiting for answers.</summary>
    public void Dispose() => Deactivate();

    /// <summary>Takes the code out of <see cref="Pasted"/>.</summary>
    /// <returns>The code, or null when there is none. <see cref="ErrorText"/> then says so.</returns>
    public string? TakePasted()
    {
        var code = InvitationLink.FindCode(Pasted);
        ErrorText = code is null ? "There is no invitation in this text. Copy the whole message and paste it here." : null;
        if (code is not null)
        {
            Pasted = string.Empty;
        }

        return code;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryAsync() => ActivateAsync();

    [RelayCommand]
    private Task ConfirmAsync(SentInvitationItem item) => ChangeAsync(
        (service, id) => service.ConfirmAsync(id, CancellationToken.None),
        item,
        $"{item.Invitation.AcceptedBy} couldn't be confirmed. Try again when you're online.");

    [RelayCommand]
    private Task WithdrawAsync(SentInvitationItem item) => ChangeAsync(
        (service, id) => service.WithdrawAsync(id, CancellationToken.None),
        item,
        "The invitation couldn't be withdrawn. Try again when you're online.");

    private async Task ChangeAsync(Func<IInvitationService, Guid, Task> change, SentInvitationItem item, string failure)
    {
        if (_service is not { } service)
        {
            return;
        }

        string? problem = null;
        try
        {
            await change(service, item.Invitation.InvitationId);
        }
        catch (InvitationRefusedException refused)
        {
            problem = refused.Reason == InvitationRefusal.GroupUnavailable
                ? $"“{item.Invitation.GroupName}” can't be joined with this invitation any more. {item.Invitation.AcceptedBy} can now choose to be friends without it."
                : "This invitation isn't waiting any more.";
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = failure;
            return;
        }

        await ActivateAsync();
        ErrorText = problem;
    }

    private void Show(InvitationsState state, IReadOnlyList<ReceivedInvitation> received, IReadOnlyList<SentInvitation> sent)
    {
        Replace(Received, [.. received.Select(invitation => new ReceivedInvitationItem(invitation))]);
        Replace(Sent, [.. sent.Select(invitation => new SentInvitationItem(invitation))]);
        State = state;
        OnPropertyChanged(nameof(HasReceived));
        OnPropertyChanged(nameof(HasSent));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(HasStateText));
    }

    // An unchanged list stays as it is, because replacing its rows would make them flicker.
    private static void Replace<T>(ObservableCollection<T> shown, List<T> current)
    {
        if (!shown.SequenceEqual(current))
        {
            shown.Clear();
            foreach (var item in current)
            {
                shown.Add(item);
            }
        }
    }
}
