using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Friends;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Friends;

/// <summary>Drives the screen with the person's friends, whom they blocked, and what others can see.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's friends.</param>
public sealed partial class FriendsViewModel(IFriendSession session) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private IFriendService? _service;
    private FriendSettings _saved = new(ShowInFriendsLists: true, ShareFriendsList: true);
    private bool _isApplying;
    private bool _isSaving;

    /// <summary>Gets the friends by name.</summary>
    public ObservableCollection<FriendSummary> Friends { get; } = [];

    /// <summary>Gets the blocked people by name.</summary>
    public ObservableCollection<BlockedPerson> Blocked { get; } = [];

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    [NotifyPropertyChangedFor(nameof(CanChoose))]
    public partial FriendsState State { get; private set; }

    /// <summary>Gets a value indicating whether the service hasn't answered yet.</summary>
    public bool IsLoading => State == FriendsState.Loading;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the friends.</summary>
    public bool IsNotReady => State != FriendsState.Ready;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == FriendsState.Unavailable;

    /// <summary>Gets a value indicating whether <see cref="IsListed"/> and <see cref="SharesList"/> are the real choices and can be changed.</summary>
    public bool CanChoose => State is FriendsState.Ready or FriendsState.Empty;

    /// <summary>Gets why there are no friends to show, or an empty string when there are.</summary>
    public string StateText => State switch
    {
        FriendsState.Loading => "Opening your friends…",
        FriendsState.Empty => "You don't have friends here yet",
        FriendsState.SignedOut => "Sign in to see your friends",
        FriendsState.Unavailable => "Your friends can't be shown right now. Check your connection.",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether anybody is blocked.</summary>
    [ObservableProperty]
    public partial bool HasBlocked { get; private set; }

    /// <summary>Gets or sets a value indicating whether friends of friends can see this person. A change is saved at once.</summary>
    [ObservableProperty]
    public partial bool IsListed { get; set; }

    /// <summary>Gets or sets a value indicating whether friends can see whom this person knows. A change is saved at once.</summary>
    [ObservableProperty]
    public partial bool SharesList { get; set; }

    /// <summary>Gets what went wrong with the last change, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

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
            var service = await session.OpenFriendsAsync(token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(service, _service))
            {
                // What belongs to another account must go before the first answer.
                _service = service;
                Clear(FriendsState.Loading);
            }

            if (service is null)
            {
                Clear(FriendsState.SignedOut);
                return;
            }

            if (State == FriendsState.Unavailable)
            {
                State = FriendsState.Loading;
            }

            var friends = service.ListAsync(token);
            var blocked = service.ListBlocksAsync(token);
            var settings = service.ReadSettingsAsync(token);
            await Task.WhenAll(friends, blocked, settings);
            token.ThrowIfCancellationRequested();
            Show(await friends, await blocked, await settings);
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
                Clear(FriendsState.Unavailable);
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

    partial void OnIsListedChanged(bool value) => SaveChoices();

    partial void OnSharesListChanged(bool value) => SaveChoices();

    // Retry must work while an earlier attempt hangs, so it may overlap and replaces that attempt.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryAsync() => ActivateAsync();

    [RelayCommand]
    private async Task UnblockAsync(BlockedPerson person)
    {
        if (_service is not { } service)
        {
            return;
        }

        try
        {
            await service.UnblockAsync(person.PersonId, CancellationToken.None);
            await ActivateAsync();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = $"{person.DisplayName} couldn't be unblocked. Try again when you're online.";
        }
    }

    private void SaveChoices()
    {
        if (!_isApplying && !_isSaving && _service is { } service)
        {
            _ = SaveChoicesAsync(service);
        }
    }

    // One save at a time. A tap during a save is sent after it, so the last choice always wins.
    private async Task SaveChoicesAsync(IFriendService service)
    {
        _isSaving = true;
        ErrorText = null;
        try
        {
            while (ReferenceEquals(service, _service) && new FriendSettings(IsListed, SharesList) is var wanted && wanted != _saved)
            {
                await service.SaveSettingsAsync(wanted, CancellationToken.None);
                _saved = wanted;
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            if (ReferenceEquals(service, _service))
            {
                Apply(_saved);
                ErrorText = "Your choice couldn't be saved. Try again when you're online.";
            }
        }
        finally
        {
            _isSaving = false;
        }
    }

    private void Show(IReadOnlyList<FriendSummary> friends, IReadOnlyList<BlockedPerson> blocked, FriendSettings settings)
    {
        Replace(Friends, friends);
        Replace(Blocked, blocked);
        HasBlocked = blocked.Count > 0;
        if (!_isSaving)
        {
            _saved = settings;
            Apply(settings);
        }

        State = friends.Count == 0 ? FriendsState.Empty : FriendsState.Ready;
    }

    private void Clear(FriendsState state)
    {
        Friends.Clear();
        Blocked.Clear();
        HasBlocked = false;
        State = state;
    }

    // Shows the choices without saving them.
    private void Apply(FriendSettings settings)
    {
        _isApplying = true;
        IsListed = settings.ShowInFriendsLists;
        SharesList = settings.ShareFriendsList;
        _isApplying = false;
    }

    // An unchanged list stays as it is, because replacing its rows would make them flicker.
    private static void Replace<T>(ObservableCollection<T> shown, IReadOnlyList<T> current)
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
