using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Contracts.Partners;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Partners;

/// <summary>Drives the screen on which a person asks somebody to be shown as their partner, accepts that, or ends it.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's choices.</param>
public sealed partial class PartnerViewModel(IPartnerSession session) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private IPartnerService? _service;
    private Guid _groupId;
    private bool _isChanging;

    /// <summary>Gets the members who asked to be shown as this person's partner.</summary>
    public ObservableCollection<GroupMember> Asks { get; } = [];

    /// <summary>Gets the members whom this person can ask. Empty once they have chosen somebody.</summary>
    public ObservableCollection<GroupMember> People { get; } = [];

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial PartnerState State { get; private set; }

    /// <summary>Gets a value indicating whether the service hasn't answered yet.</summary>
    public bool IsLoading => State == PartnerState.Loading;

    /// <summary>Gets a value indicating whether the choice and the people are shown.</summary>
    public bool IsReady => State == PartnerState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces them.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == PartnerState.Unavailable;

    /// <summary>Gets why there is nothing to show, or an empty string when there is.</summary>
    public string StateText => State switch
    {
        PartnerState.Loading => "One moment…",
        PartnerState.SignedOut => "Sign in to choose your partner",
        PartnerState.Unavailable => "This can't be shown right now. Check your connection.",
        PartnerState.NotAMember => "You're not in this group any more",
        _ => string.Empty,
    };

    /// <summary>Gets the name of the chosen person, or null without a choice.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChosen))]
    [NotifyPropertyChangedFor(nameof(ChoiceText))]
    public partial string? ChosenName { get; private set; }

    /// <summary>Gets a value indicating whether the chosen person has accepted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChoiceText))]
    [NotifyPropertyChangedFor(nameof(EndText))]
    public partial bool IsConfirmed { get; private set; }

    /// <summary>Gets a value indicating whether there is a choice that can be taken back.</summary>
    public bool HasChosen => ChosenName is not null;

    /// <summary>Gets the choice as a sentence.</summary>
    public string ChoiceText => (ChosenName, IsConfirmed) switch
    {
        (null, _) => "Nobody is shown as your partner",
        ({ } name, true) => $"You and {name} are shown as partners",
        ({ } name, false) => $"You asked {name}. You're shown together once they accept.",
    };

    /// <summary>Gets what the button that takes back the choice says.</summary>
    public string EndText => IsConfirmed ? "Stop showing us together" : "Take back";

    /// <summary>Gets a value indicating whether somebody asked.</summary>
    [ObservableProperty]
    public partial bool HasAsks { get; private set; }

    /// <summary>Gets a value indicating whether there is somebody to ask.</summary>
    [ObservableProperty]
    public partial bool HasPeople { get; private set; }

    /// <summary>Gets what went wrong with the last change, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Chooses the group. Call it before <see cref="ActivateAsync"/>.</summary>
    /// <param name="groupId">The group.</param>
    public void Open(Guid groupId) => _groupId = groupId;

    /// <summary>Asks the service for the current state.</summary>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public async Task ActivateAsync()
    {
        Deactivate();
        _active = new CancellationTokenSource();
        var token = _active.Token;
        ErrorText = null;
        try
        {
            var service = await session.OpenPartnersAsync(token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(service, _service))
            {
                // What belongs to another account must go before the first answer.
                _service = service;
                Clear(PartnerState.Loading);
            }

            if (service is null)
            {
                Clear(PartnerState.SignedOut);
                return;
            }

            if (State == PartnerState.Unavailable)
            {
                State = PartnerState.Loading;
            }

            var partner = await service.FindAsync(_groupId, token);
            token.ThrowIfCancellationRequested();
            Show(partner);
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
                Clear(PartnerState.Unavailable);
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

    // Retry must work while an earlier attempt hangs, so it may overlap and replaces that attempt.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryAsync() => ActivateAsync();

    [RelayCommand]
    private Task AskAsync(GroupMember member) => ChangeAsync(
        service => service.AskAsync(_groupId, member.MembershipId, CancellationToken.None),
        $"{member.DisplayName} couldn't be asked. Check the names and try again.");

    [RelayCommand]
    private Task AcceptAsync(GroupMember member)
    {
        if (HasChosen)
        {
            ErrorText = $"You already chose {ChosenName}. End that first, then accept {member.DisplayName}.";
            return Task.CompletedTask;
        }

        return ChangeAsync(
            service => service.AskAsync(_groupId, member.MembershipId, CancellationToken.None),
            $"{member.DisplayName} couldn't be accepted. Check the names and try again.");
    }

    [RelayCommand]
    private Task DeclineAsync(GroupMember member) => ChangeAsync(
        async service =>
        {
            await service.DeclineAsync(_groupId, member.MembershipId, CancellationToken.None);
            return true;
        },
        string.Empty);

    [RelayCommand]
    private Task EndAsync() => ChangeAsync(
        async service =>
        {
            await service.EndAsync(CancellationToken.None);
            return true;
        },
        string.Empty);

    // One change at a time, also across the different buttons. The service decides, so the screen asks again after each one.
    private async Task ChangeAsync(Func<IPartnerService, Task<bool>> change, string refusedText)
    {
        if (_service is not { } service || !IsReady || _isChanging)
        {
            return;
        }

        _isChanging = true;
        try
        {
            var isSaved = await change(service);

            // A screen that has closed asks again when it opens.
            if (_active is not null)
            {
                await ActivateAsync();
                if (!isSaved && IsReady)
                {
                    ErrorText = refusedText;
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = "This couldn't be saved. Try again when you're online.";
        }
        finally
        {
            _isChanging = false;
        }
    }

    private void Show(GroupPartner? partner)
    {
        if (partner is null)
        {
            Clear(PartnerState.NotAMember);
            return;
        }

        ChosenName = partner.ChosenName;
        IsConfirmed = partner.IsConfirmed;
        Replace(Asks, partner.Members.Where(member => member.AsksYou));
        Replace(People, partner.Members.Where(member => !HasChosen && member is { IsYou: false, AsksYou: false, PartnerId: null }));
        HasAsks = Asks.Count > 0;
        HasPeople = People.Count > 0;
        State = PartnerState.Ready;
    }

    private void Clear(PartnerState state)
    {
        ChosenName = null;
        IsConfirmed = false;
        Asks.Clear();
        People.Clear();
        HasAsks = HasPeople = false;
        State = state;
    }

    // An unchanged list stays as it is, because replacing its rows would make them flicker.
    private static void Replace(ObservableCollection<GroupMember> shown, IEnumerable<GroupMember> current)
    {
        var members = current.ToList();
        if (!shown.SequenceEqual(members))
        {
            shown.Clear();
            foreach (var member in members)
            {
                shown.Add(member);
            }
        }
    }
}
