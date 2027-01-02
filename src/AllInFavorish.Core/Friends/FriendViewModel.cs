using System.Collections.ObjectModel;
using System.Globalization;
using AllInFavorish.Contracts.Friends;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Friends;

/// <summary>Drives a friend's profile: what you share, how many friends they have, and ending the friendship.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's friends.</param>
/// <param name="events">Knows the events that both people are invited to.</param>
/// <param name="timeProvider">Supplies the current day and the time zone.</param>
public sealed partial class FriendViewModel(IFriendSession session, ISharedEvents events, TimeProvider timeProvider)
    : ObservableObject, IDisposable
{
    // A long list would push the groups and the friends off the screen.
    private const int FirstEvents = 3;

    private CancellationTokenSource? _active;
    private IFriendService? _service;
    private IReadOnlyList<SharedEventItem> _allEvents = [];

    /// <summary>Gets the groups that both people belong to, by name.</summary>
    public ObservableCollection<SharedGroup> Groups { get; } = [];

    /// <summary>
    /// Gets the upcoming events that both people are invited to, earliest first. Only the next three, until
    /// <see cref="ShowAllEventsCommand"/> adds the others.
    /// </summary>
    public ObservableCollection<SharedEventItem> Events { get; } = [];

    /// <summary>Gets the friend.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    [NotifyPropertyChangedFor(nameof(Picture))]
    public partial FriendSummary? Friend { get; private set; }

    /// <summary>Gets the friend's name.</summary>
    public string Name => Friend?.DisplayName ?? string.Empty;

    /// <summary>Gets the name of the friend's picture, or null when they have none.</summary>
    public string? Picture => Friend?.Picture;

    /// <summary>Gets what the screen can show. It is never <see cref="FriendsState.Empty"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(IsFriend))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial FriendsState State { get; private set; }

    /// <summary>Gets a value indicating whether the details are shown.</summary>
    public bool IsReady => State == FriendsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the details.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether the friendship still exists, as far as the phone knows.</summary>
    public bool IsFriend => State is not (FriendsState.Ended or FriendsState.SignedOut);

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == FriendsState.Unavailable;

    /// <summary>Gets why there are no details, or an empty string when there are.</summary>
    public string StateText => State switch
    {
        FriendsState.Loading => "Looking…",
        FriendsState.SignedOut => "Sign in to see your friends",
        FriendsState.Unavailable => "This profile can't be shown right now. Check your connection.",
        FriendsState.Ended => $"You and {Name} aren't friends here any more",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether this phone knows who else is invited, so that <see cref="Events"/> can be trusted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoEvents))]
    public partial bool KnowsEvents { get; private set; }

    /// <summary>Gets a value indicating whether nothing is coming up together.</summary>
    public bool HasNoEvents => KnowsEvents && Events.Count == 0;

    /// <summary>Gets a value indicating whether <see cref="Events"/> leaves out later ones.</summary>
    [ObservableProperty]
    public partial bool HasMoreEvents { get; private set; }

    /// <summary>Gets what the button for the later events says.</summary>
    [ObservableProperty]
    public partial string AllEventsText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the two people share no group.</summary>
    [ObservableProperty]
    public partial bool HasNoGroups { get; private set; }

    /// <summary>Gets how many friends this person can find in the friend's list, or that the list is private.</summary>
    [ObservableProperty]
    public partial string FriendCountText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether there is somebody in the friend's list.</summary>
    [ObservableProperty]
    public partial bool CanBrowse { get; private set; }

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
        Friend = friend;
    }

    /// <summary>Asks for the details as they are now.</summary>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public async Task ActivateAsync()
    {
        Deactivate();
        if (Friend is not { FriendshipId: var friendshipId })
        {
            return;
        }

        _active = new CancellationTokenSource();
        var token = _active.Token;
        ErrorText = null;
        try
        {
            if (State == FriendsState.Unavailable)
            {
                State = FriendsState.Loading;
            }

            _service = await session.OpenFriendsAsync(token);
            token.ThrowIfCancellationRequested();
            if (_service is null)
            {
                State = FriendsState.SignedOut;
                return;
            }

            var finding = _service.FindAsync(friendshipId, token);
            var shared = events.ListSharedAsync(friendshipId, token);
            await Task.WhenAll(finding, shared);
            token.ThrowIfCancellationRequested();
            if (await finding is { } profile)
            {
                Show(profile, await shared);
            }
            else
            {
                State = FriendsState.Ended;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The screen closed or a newer attempt took over.
        }
#pragma warning disable CA1031 // Whatever failed, there are no details that can be shown safely.
        catch (Exception)
#pragma warning restore CA1031
        {
            if (!token.IsCancellationRequested)
            {
                State = FriendsState.Unavailable;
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
    private void ShowAllEvents()
    {
        Replace(Events, _allEvents);
        HasMoreEvents = false;
    }

    [RelayCommand]
    private Task RemoveAsync() => ChangeAsync(
        async (service, friendshipId) =>
        {
            await service.RemoveAsync(friendshipId, CancellationToken.None);
            IsDone = true;
        },
        $"{Name} couldn't be removed. Try again when you're online.");

    [RelayCommand]
    private Task BlockAsync() => ChangeAsync(
        async (service, friendshipId) =>
        {
            // When the friendship has just ended, there is nobody left to block here.
            if (await service.BlockAsync(friendshipId, throughFriendshipId: null, CancellationToken.None))
            {
                IsDone = true;
            }
            else
            {
                await ActivateAsync();
            }
        },
        $"{Name} couldn't be blocked. Try again when you're online.");

    private async Task ChangeAsync(Func<IFriendService, Guid, Task> change, string failure)
    {
        if (_service is not { } service || Friend is not { } friend)
        {
            return;
        }

        ErrorText = null;
        try
        {
            await change(service, friend.FriendshipId);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = failure;
        }
    }

    private void Show(FriendProfile profile, IReadOnlyList<Rsvps.EventSnapshot>? shared)
    {
        Friend = profile.Friend;
        Replace(Groups, profile.SharedGroups);
        HasNoGroups = profile.SharedGroups.Count == 0;

        var today = timeProvider.GetLocalNow().Date;
        _allEvents = [.. (shared ?? [])
            .Where(item => !item.IsCancelled && Local(item.StartsAt).Date >= today)
            .Select(item => new SharedEventItem(
                item.EventId, item.Title, WhenText(Local(item.StartsAt))))];
        // Somebody who asked for all of them still sees all after coming back from an event.
        var showsAll = Events.Count > FirstEvents;
        Replace(Events, showsAll ? _allEvents : [.. _allEvents.Take(FirstEvents)]);
        HasMoreEvents = Events.Count < _allEvents.Count;
        AllEventsText = $"Show all {_allEvents.Count}";
        KnowsEvents = shared is not null;
        OnPropertyChanged(nameof(HasNoEvents));

        // The count leaves out this person, who is a friend too.
        FriendCountText = profile.FriendCount switch
        {
            null => $"{Name} keeps this list private",
            0 => "Nobody else to show",
            1 => "1 friend besides you",
            { } count => $"{count} friends besides you",
        };
        CanBrowse = profile.FriendCount > 0;
        State = FriendsState.Ready;
    }

    // The time follows the phone's own 12-hour or 24-hour clock.
    private static string WhenText(DateTimeOffset start) =>
        $"{start.ToString("ddd, MMM d", CultureInfo.CurrentCulture)}, {start.ToString("t", CultureInfo.CurrentCulture)}";

    private DateTimeOffset Local(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, timeProvider.LocalTimeZone);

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
