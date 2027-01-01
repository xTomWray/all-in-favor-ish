using System.Collections.ObjectModel;
using AllInFavorish.Core.Rsvps;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Events;

/// <summary>Drives both the agenda, which shows every event, and the event screen, which shows one.</summary>
/// <remarks>
/// Call <see cref="ActivateAsync"/> when the screen appears and <see cref="Deactivate"/> when it goes away, both on the
/// screen's thread. The events stay in memory in between, so coming back keeps the scroll position.
/// </remarks>
/// <param name="session">Opens the account's saved state.</param>
/// <param name="dispatcher">Runs updates on the screen's thread.</param>
/// <param name="timeProvider">Supplies the time zone in which times are shown.</param>
public sealed partial class EventsViewModel(IAccountSession session, IUiDispatcher dispatcher, TimeProvider timeProvider)
    : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private RsvpRepository? _repository;
    private RsvpRepository? _shown;
    private Guid? _eventId;
    private long _latestRead;
    private long _latestShown;

    /// <summary>Occurs on the screen's thread after <see cref="Items"/> shows a newer read.</summary>
    public event EventHandler? Updated;

    /// <summary>Gets the events, earliest first. An event keeps its item for as long as it is shown.</summary>
    public ObservableCollection<EventItemViewModel> Items { get; } = [];

    /// <summary>Gets the first event, which is the only one on the event screen, or null when there is none.</summary>
    [ObservableProperty]
    public partial EventItemViewModel? First { get; private set; }

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial EventsState State { get; private set; }

    /// <summary>Gets a value indicating whether there are events to show.</summary>
    public bool IsReady => State == EventsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the events.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether the first read is still running.</summary>
    public bool IsLoading => State == EventsState.Loading;

    /// <summary>Gets why there are no events to show, or an empty string when there are.</summary>
    public string StateText => State switch
    {
        EventsState.Loading => "Opening your events…",
        EventsState.Empty when _eventId is null => "Nothing on your agenda yet",
        EventsState.Empty => "This event is no longer on this phone",
        EventsState.Locked => "Your saved events couldn't be opened. Nothing was deleted.",
        _ => string.Empty,
    };

    /// <summary>Shows the saved events, then sends any waiting choices.</summary>
    /// <param name="eventId">The only event to show, or null to show them all.</param>
    /// <returns>A task that completes after the attempt to send. It doesn't throw when opening or reading fails.</returns>
    public Task ActivateAsync(Guid? eventId = null)
    {
        Deactivate();
        _eventId = eventId;
        _active = new CancellationTokenSource();
        if (Items.Count == 0)
        {
            State = EventsState.Loading;
        }

        return GuardAsync(OpenAsync, _active.Token);
    }

    /// <summary>Stops following the account. The events stay in memory.</summary>
    public void Deactivate()
    {
        if (_repository is not null)
        {
            _repository.Changed -= OnChanged;
            _repository = null;
        }

        _active?.Cancel();
        _active?.Dispose();
        _active = null;
    }

    /// <summary>Stops following the account and releases every event.</summary>
    public void Dispose()
    {
        Deactivate();
        Show([]);
    }

    // Retry must work while an earlier attempt hangs, so it may overlap and replaces that attempt.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryAsync() => ActivateAsync(_eventId);

    private async Task OpenAsync(CancellationToken token)
    {
        var repository = await session.OpenAsync(token);
        token.ThrowIfCancellationRequested();
        _repository = repository;
        if (repository is null)
        {
            dispatcher.Post(() => ShowUnlessClosed([], token));
            return;
        }

        repository.Changed += OnChanged;
        await ReadAsync(token);
        await repository.SyncAsync(token);
    }

    private async Task ReadAsync(CancellationToken token)
    {
        if (_repository is not { } repository)
        {
            return;
        }

        var read = Interlocked.Increment(ref _latestRead);
        IReadOnlyList<LocalRsvp> found;
        if (_eventId is { } eventId)
        {
            found = await repository.FindAsync(eventId, token) is { } only ? [only] : [];
        }
        else
        {
            found = await repository.ListAsync(token);
        }

        dispatcher.Post(() =>
        {
            // A later read has already shown newer state.
            if (read > _latestShown)
            {
                _latestShown = read;
                ShowUnlessClosed(found, token);
            }
        });
    }

    private async Task GuardAsync(Func<CancellationToken, Task> work, CancellationToken token)
    {
        try
        {
            await work(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The screen closed or a newer attempt took over.
        }
#pragma warning disable CA1031 // Any failure to open or read has the same meaning here: the events can't be shown.
        catch (Exception)
#pragma warning restore CA1031
        {
            dispatcher.Post(() =>
            {
                if (!token.IsCancellationRequested)
                {
                    State = EventsState.Locked;
                }
            });
        }
    }

    private void OnChanged(object? sender, EventArgs e) => dispatcher.Post(() =>
    {
        if (_active is { } active)
        {
            _ = GuardAsync(ReadAsync, active.Token);
        }
    });

    private void ShowUnlessClosed(IReadOnlyList<LocalRsvp> found, CancellationToken token)
    {
        if (!token.IsCancellationRequested)
        {
            Show(found);
        }
    }

    // Changes the list in place. Replacing an item would restart its RSVP control and make the card flicker.
    private void Show(IReadOnlyList<LocalRsvp> found)
    {
        // Another account's items must go, even for an event that both accounts can see.
        if (!ReferenceEquals(_shown, _repository))
        {
            TrimTo(0);
            _shown = _repository;
        }

        for (var index = 0; index < found.Count; index++)
        {
            var snapshot = found[index].Event;
            var known = Items.FirstOrDefault(item => item.Event.EventId == snapshot.EventId);
            if (known is null)
            {
                var rsvp = new RsvpViewModel(_repository!, dispatcher, timeProvider);
                Items.Insert(index, new EventItemViewModel(found[index], rsvp, timeProvider));
                continue;
            }

            known.Saved = found[index];
            if (Items.IndexOf(known) is var position && position != index)
            {
                Items.Move(position, index);
            }
        }

        TrimTo(found.Count);
        First = Items.FirstOrDefault();
        State = Items.Count == 0 ? EventsState.Empty : EventsState.Ready;
        Updated?.Invoke(this, EventArgs.Empty);
    }

    private void TrimTo(int count)
    {
        while (Items.Count > count)
        {
            var removed = Items[^1];
            Items.RemoveAt(Items.Count - 1);
            removed.Dispose();
        }
    }
}
