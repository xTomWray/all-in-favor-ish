using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Rsvps;

/// <summary>Drives the RSVP control in both the agenda and the event screen.</summary>
/// <remarks>
/// Call <see cref="ActivateAsync"/> when the control appears and <see cref="Deactivate"/> when it goes away. An inactive
/// view model holds no subscription, and a result that arrives late can't change it.
/// </remarks>
/// <param name="repository">The account's RSVP state.</param>
/// <param name="dispatcher">Runs updates on the screen's thread.</param>
/// <param name="timeProvider">Supplies the time zone in which times are shown.</param>
public sealed partial class RsvpViewModel(RsvpRepository repository, IUiDispatcher dispatcher, TimeProvider timeProvider)
    : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private Guid _eventId;
    private long _latestRead;
    private long _latestShown;
    private long _latestSave;

    /// <summary>Gets the event as this phone knows it, or null before loading and after access ends.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(GoingCountText))]
    [NotifyPropertyChangedFor(nameof(NeedsReview))]
    [NotifyPropertyChangedFor(nameof(CanAnswer))]
    [NotifyPropertyChangedFor(nameof(IsGoing))]
    [NotifyPropertyChangedFor(nameof(IsMaybe))]
    [NotifyPropertyChangedFor(nameof(IsCantGo))]
    [NotifyCanExecuteChangedFor(nameof(ChooseCommand))]
    [NotifyCanExecuteChangedFor(nameof(KeepConfirmedCommand))]
    public partial LocalRsvp? Current { get; private set; }

    /// <summary>Gets a message the person can act on, or null when nothing went wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Gets a value indicating whether the person has to decide between two answers or times.</summary>
    public bool NeedsReview => Current?.State == RsvpSyncState.NeedsReview;

    /// <summary>Gets a value indicating whether the event accepts answers.</summary>
    public bool CanAnswer => Current is { Event.IsCancelled: false };

    /// <summary>Gets a value indicating whether this person's latest answer is Going, confirmed or not.</summary>
    public bool IsGoing => LatestAnswer == RsvpAnswer.Going;

    /// <summary>Gets a value indicating whether this person's latest answer is Maybe, confirmed or not.</summary>
    public bool IsMaybe => LatestAnswer == RsvpAnswer.Maybe;

    /// <summary>Gets a value indicating whether this person's latest answer is Can't go, confirmed or not.</summary>
    public bool IsCantGo => LatestAnswer == RsvpAnswer.CantGo;

    /// <summary>Gets the confirmed number of people going. An unconfirmed choice is never included.</summary>
    public string GoingCountText => Current is null
        ? string.Empty
        : string.Create(CultureInfo.CurrentCulture, $"{Current.Event.GoingCount} going");

    /// <summary>Gets this person's answer and whether it is confirmed, as a sentence.</summary>
    public string StatusText => Current switch
    {
        null => string.Empty,
        { Event.IsCancelled: true } => "This event is cancelled",
        { State: RsvpSyncState.Pending } => $"{Describe(Current.LocalAnswer)} · Sends when you're online",
        { State: RsvpSyncState.NeedsReview } => ReviewText(Current),
        _ => Describe(Current.Event.ConfirmedAnswer),
    };

    /// <summary>Starts following one event and shows its saved state.</summary>
    /// <param name="eventId">Identifies the event.</param>
    /// <returns>A task that completes after the first read.</returns>
    public Task ActivateAsync(Guid eventId)
    {
        Deactivate();
        _eventId = eventId;
        _active = new CancellationTokenSource();
        repository.Changed += OnChanged;
        return ReadAsync(_active.Token);
    }

    /// <summary>Stops following the event and clears what was shown. A choice that was already saved is kept.</summary>
    public void Deactivate()
    {
        repository.Changed -= OnChanged;
        _active?.Cancel();
        _active?.Dispose();
        _active = null;
        Current = null;
        ErrorText = null;
    }

    /// <summary>Stops following the event.</summary>
    public void Dispose() => Deactivate();

    /// <summary>Creates an inactive view model for the same account, so that two controls can show one event.</summary>
    /// <returns>The new view model. The caller disposes it.</returns>
    internal RsvpViewModel CreateSibling() => new(repository, dispatcher, timeProvider);

    // While two answers wait for a decision, neither is highlighted.
    private RsvpAnswer? LatestAnswer => NeedsReview ? null : Current?.LocalAnswer ?? Current?.Event.ConfirmedAnswer;

    private static string Describe(RsvpAnswer? answer) => answer switch
    {
        RsvpAnswer.Going => "You're going",
        RsvpAnswer.Maybe => "You might go",
        RsvpAnswer.CantGo => "You can't go",
        _ => "You haven't replied yet",
    };

    private string ReviewText(LocalRsvp item)
    {
        if (item.ChosenForStartsAt is { } before && before != item.Event.StartsAt)
        {
            return $"{item.Event.Title} moved from {Show(before)} to {Show(item.Event.StartsAt)}. You chose: "
                + $"{Describe(item.LocalAnswer)}. Does the new time still work?";
        }

        return $"Your answer changed on another phone. There: {Describe(item.Event.ConfirmedAnswer)}. "
            + $"Here: {Describe(item.LocalAnswer)}. Which is right?";
    }

    private string Show(DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, timeProvider.LocalTimeZone).ToString("ddd t", CultureInfo.CurrentCulture);

    // The buttons stay enabled during a save. Otherwise a second tap that follows quickly would be lost.
    [RelayCommand(CanExecute = nameof(CanAnswer), AllowConcurrentExecutions = true)]
    private Task ChooseAsync(RsvpAnswer answer) => SaveAsync(() => repository.ChooseAsync(_eventId, answer));

    [RelayCommand(CanExecute = nameof(NeedsReview))]
    private Task KeepConfirmedAsync() => SaveAsync(() => repository.KeepConfirmedAsync(_eventId));

    private async Task SaveAsync(Func<Task> save)
    {
        if (_active is null)
        {
            return;
        }

        var token = _active.Token;
        var number = ++_latestSave;
        ErrorText = null;
        try
        {
            await save();
        }
#pragma warning disable CA1031 // Any failed save has the same meaning for the person: the choice was not kept.
        catch (Exception)
#pragma warning restore CA1031
        {
            dispatcher.Post(() =>
            {
                // A newer tap replaces this choice, so its failure no longer matters.
                if (!token.IsCancellationRequested && number == _latestSave)
                {
                    ErrorText = "Your answer wasn't saved. Try again.";
                }
            });
        }
    }

    private void OnChanged(object? sender, EventArgs e) => dispatcher.Post(() =>
    {
        if (_active is { } active)
        {
            _ = ReadAsync(active.Token);
        }
    });

    private async Task ReadAsync(CancellationToken token)
    {
        var read = Interlocked.Increment(ref _latestRead);
        LocalRsvp? item;
        try
        {
            item = await repository.FindAsync(_eventId, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        dispatcher.Post(() =>
        {
            // Skip a result for a closed screen, and one that a later read has already overtaken.
            if (!token.IsCancellationRequested && read > _latestShown)
            {
                _latestShown = read;
                Current = item; // An equal value raises no change.
            }
        });
    }
}
