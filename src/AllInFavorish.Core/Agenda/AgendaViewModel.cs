using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Agenda;

/// <summary>Presents the first event on the agenda and the user's reply to it.</summary>
/// <param name="source">Supplies the agenda.</param>
/// <param name="timeProvider">Supplies the time zone in which start times are shown.</param>
public sealed partial class AgendaViewModel(IAgendaSource source, TimeProvider timeProvider) : ObservableObject
{
    /// <summary>Gets the event on show, or <see langword="null"/> when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEvent))]
    [NotifyPropertyChangedFor(nameof(StartsAtText))]
    [NotifyCanExecuteChangedFor(nameof(GoingCommand))]
    public partial AgendaEvent? CurrentEvent { get; private set; }

    /// <summary>Gets a value indicating whether loading finished without finding an event.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>Gets the user's reply to <see cref="CurrentEvent"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RsvpStatusText))]
    public partial RsvpStatus RsvpStatus { get; private set; }

    /// <summary>Gets a value indicating whether there is an event to show.</summary>
    public bool HasEvent => CurrentEvent is not null;

    /// <summary>Gets the start date and time in the user's time zone and culture.</summary>
    public string StartsAtText => CurrentEvent is null
        ? string.Empty
        : TimeZoneInfo.ConvertTime(CurrentEvent.StartsAt, timeProvider.LocalTimeZone)
            .ToString("f", CultureInfo.CurrentCulture);

    /// <summary>Gets the user's reply as a sentence.</summary>
    public string RsvpStatusText => RsvpStatus switch
    {
        RsvpStatus.Going => "You're going",
        _ => "You haven't replied yet",
    };

    /// <summary>Loads the agenda. Reloading the same event keeps the user's reply.</summary>
    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var events = await source.GetEventsAsync(cancellationToken);
        var next = events.Count > 0 ? events[0] : null;

        if (next?.Id != CurrentEvent?.Id)
        {
            RsvpStatus = RsvpStatus.NoReply;
        }

        CurrentEvent = next;
        IsEmpty = next is null;
    }

    /// <summary>Replies that the user is going.</summary>
    [RelayCommand(CanExecute = nameof(HasEvent))]
    private void Going() => RsvpStatus = RsvpStatus.Going;
}
