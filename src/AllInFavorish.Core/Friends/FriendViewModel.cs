using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Friends;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Friends;

/// <summary>Drives the screen of one friend: whom they know, a search, and ending the friendship.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's friends.</param>
/// <param name="timeProvider">Waits for a pause in typing.</param>
public sealed partial class FriendViewModel(IFriendSession session, TimeProvider timeProvider) : ObservableObject, IDisposable
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(250);

    private CancellationTokenSource? _active;
    private IFriendService? _service;
    private Guid _friendshipId;

    /// <summary>Gets the people whom this person may see, by name.</summary>
    public ObservableCollection<ListedPerson> People { get; } = [];

    /// <summary>Gets the friend's name.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets or sets a part of a name to look for.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    [NotifyPropertyChangedFor(nameof(IsFriend))]
    public partial FriendsState State { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the people.</summary>
    public bool IsNotReady => State != FriendsState.Ready;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == FriendsState.Unavailable;

    /// <summary>Gets a value indicating whether the friendship still exists, as far as the phone knows.</summary>
    public bool IsFriend => State is not (FriendsState.Ended or FriendsState.SignedOut);

    /// <summary>Gets why nobody is shown, or an empty string when somebody is.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>Gets what went wrong with the last change, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Gets a value indicating whether this person ended the friendship here, so the screen can close.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; private set; }

    /// <summary>Chooses the friend. Call it before <see cref="ActivateAsync"/>.</summary>
    /// <param name="friend">The friend.</param>
    public void Open(FriendSummary friend)
    {
        ArgumentNullException.ThrowIfNull(friend);
        _friendshipId = friend.FriendshipId;
        Name = friend.DisplayName;
    }

    /// <summary>Asks the service whom this person may see now.</summary>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public Task ActivateAsync() => LoadAsync(TimeSpan.Zero);

    /// <summary>Stops waiting for answers. A change that was sent still counts.</summary>
    public void Deactivate()
    {
        _active?.Cancel();
        _active?.Dispose();
        _active = null;
    }

    /// <summary>Stops waiting for answers.</summary>
    public void Dispose() => Deactivate();

    partial void OnSearchChanged(string value)
    {
        // Before the screen appears there is nothing to search.
        if (_active is not null)
        {
            _ = LoadAsync(TypingPause);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryAsync() => ActivateAsync();

    [RelayCommand]
    private Task RemoveAsync() => ChangeAsync(
        async service =>
        {
            await service.RemoveAsync(_friendshipId, CancellationToken.None);
            IsDone = true;
        },
        $"{Name} couldn't be removed. Try again when you're online.");

    [RelayCommand]
    private Task BlockAsync() => ChangeAsync(
        async service =>
        {
            // When the friendship has just ended, there is nobody left to block here.
            if (await service.BlockAsync(_friendshipId, throughFriendshipId: null, CancellationToken.None))
            {
                IsDone = true;
            }
            else
            {
                await ActivateAsync();
            }
        },
        $"{Name} couldn't be blocked. Try again when you're online.");

    [RelayCommand]
    private Task BlockPersonAsync(ListedPerson person) => ChangeAsync(
        async service =>
        {
            await service.BlockAsync(person.PersonId, _friendshipId, CancellationToken.None);
            await ActivateAsync();
        },
        $"{person.DisplayName} couldn't be blocked. Try again when you're online.");

    private async Task ChangeAsync(Func<IFriendService, Task> change, string failure)
    {
        if (_service is not { } service)
        {
            return;
        }

        ErrorText = null;
        try
        {
            await change(service);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = failure;
        }
    }

    // A newer search replaces an older one, whose answer could otherwise arrive last.
    private async Task LoadAsync(TimeSpan pause)
    {
        Deactivate();
        _active = new CancellationTokenSource();
        var token = _active.Token;
        try
        {
            if (pause > TimeSpan.Zero)
            {
                await Task.Delay(pause, timeProvider, token);
            }

            _service = await session.OpenFriendsAsync(token);
            token.ThrowIfCancellationRequested();
            if (_service is null)
            {
                Show(FriendsState.SignedOut, "Sign in to see your friends");
                return;
            }

            if (People.Count == 0)
            {
                Show(FriendsState.Loading, "Looking…");
            }

            var search = Search.Trim();
            var people = await _service.BrowseAsync(_friendshipId, search, token);
            token.ThrowIfCancellationRequested();
            if (people is null)
            {
                Show(FriendsState.Ended, $"You and {Name} aren't friends here any more");
            }
            else if (people.Count == 0)
            {
                Show(FriendsState.Empty, search.Length == 0 ? "Nobody to show" : $"Nobody called “{search}”");
            }
            else
            {
                Show(FriendsState.Ready, string.Empty, people);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The screen closed or a newer search took over.
        }
#pragma warning disable CA1031 // Whatever failed, there is nobody who can be shown safely.
        catch (Exception)
#pragma warning restore CA1031
        {
            if (!token.IsCancellationRequested)
            {
                Show(FriendsState.Unavailable, "This list can't be shown right now. Check your connection.");
            }
        }
    }

    private void Show(FriendsState state, string text, IReadOnlyList<ListedPerson>? people = null)
    {
        people ??= [];
        if (!People.SequenceEqual(people))
        {
            People.Clear();
            foreach (var person in people)
            {
                People.Add(person);
            }
        }

        StateText = text;
        State = state;
    }
}
