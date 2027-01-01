using AllInFavorish.Core.Events;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Plans;

/// <summary>Drives the screen on which a person makes, changes or deletes their own plan.</summary>
/// <remarks>Call <see cref="OpenAsync"/> once, before the person can type.</remarks>
/// <param name="session">Opens the account's saved state.</param>
/// <param name="timeProvider">Supplies today's date and the time zone in which times are entered.</param>
public sealed partial class PlanViewModel(IAccountSession session, TimeProvider timeProvider) : ObservableObject
{
    private const string NotSaved = "Your plan wasn't saved. Try again.";

    private Guid _planId;

    /// <summary>Gets or sets the plan's name.</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the day, as a local date without a time.</summary>
    [ObservableProperty]
    public partial DateTime Date { get; set; }

    /// <summary>Gets or sets the local time of day.</summary>
    [ObservableProperty]
    public partial TimeSpan Time { get; set; }

    /// <summary>Gets or sets where the plan takes place. It may stay empty.</summary>
    [ObservableProperty]
    public partial string Venue { get; set; } = string.Empty;

    /// <summary>Gets or sets the place's street address. It may stay empty.</summary>
    [ObservableProperty]
    public partial string Address { get; set; } = string.Empty;

    /// <summary>Gets or sets free text. It may stay empty.</summary>
    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    /// <summary>Gets a value indicating whether the plan was saved before, so that it can be deleted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial bool IsExisting { get; private set; }

    /// <summary>Gets what the person has to repair, or null when nothing is wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Gets the screen's title.</summary>
    public string Heading => IsExisting ? "Edit plan" : "New plan";

    /// <summary>Gets what happened to the plan, which tells the screen where to go next.</summary>
    [ObservableProperty]
    public partial PlanResult Result { get; private set; }

    /// <summary>Prepares an empty plan for tomorrow evening, or reads the plan to change.</summary>
    /// <param name="planId">The plan to change, or null for a new one.</param>
    /// <returns>A task that completes once the fields are filled. It doesn't throw when reading fails.</returns>
    public async Task OpenAsync(Guid? planId)
    {
        // After a failed read the fields are empty. A new identity keeps them from overwriting the saved plan.
        _planId = planId ?? Guid.NewGuid();
        Date = timeProvider.GetLocalNow().Date.AddDays(1);
        Time = new TimeSpan(19, 0, 0);
        if (planId is not { } known)
        {
            return;
        }

        try
        {
            var repository = await session.OpenAsync(CancellationToken.None);
            if (repository is null || await repository.FindAsync(known) is not { Event: { IsOnlyHere: true } saved })
            {
                _planId = Guid.NewGuid();
                ErrorText = "This plan is no longer on this phone.";
                return;
            }

            var local = TimeZoneInfo.ConvertTime(saved.StartsAt, timeProvider.LocalTimeZone);
            Title = saved.Title;
            Date = local.Date;
            Time = local.TimeOfDay;
            Venue = saved.Venue;
            Address = saved.Address;
            Notes = saved.Notes;
            IsExisting = true;
        }
#pragma warning disable CA1031 // Any failure to open or read has the same meaning here: the plan can't be shown.
        catch (Exception)
#pragma warning restore CA1031
        {
            _planId = Guid.NewGuid();
            ErrorText = "Your plan couldn't be opened. Nothing was deleted.";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var startsAt = Date.Date + Time;
        ErrorText = Problem(startsAt);
        if (HasError)
        {
            return;
        }

        var offset = timeProvider.LocalTimeZone.GetUtcOffset(startsAt);
        var plan = new PlanDraft(
            _planId, Title.Trim(), new DateTimeOffset(DateTime.SpecifyKind(startsAt, DateTimeKind.Unspecified), offset), Venue.Trim(), Notes.Trim(), Address.Trim());
        await ChangeAsync(repository => repository.SavePlanAsync(plan), PlanResult.Saved, NotSaved);
    }

    [RelayCommand(CanExecute = nameof(IsExisting))]
    private Task DeleteAsync() => ChangeAsync(
        repository => repository.DeletePlanAsync(_planId), PlanResult.Deleted, "Your plan wasn't deleted. Try again.");

    private string? Problem(DateTime startsAt)
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            return "Give your plan a name.";
        }

        if (timeProvider.LocalTimeZone.IsInvalidTime(startsAt))
        {
            return "The clocks skip that time on this day. Pick another time.";
        }

        return timeProvider.LocalTimeZone.IsAmbiguousTime(startsAt)
            ? "That time happens twice on this day, because the clocks go back. Pick another time."
            : null;
    }

    private async Task ChangeAsync(Func<Rsvps.RsvpRepository, Task> change, PlanResult result, string failure)
    {
        try
        {
            if (await session.OpenAsync(CancellationToken.None) is not { } repository)
            {
                ErrorText = failure;
                return;
            }

            await change(repository);
            Result = result;
        }
#pragma warning disable CA1031 // Any failed change has the same meaning for the person: nothing was changed.
        catch (Exception)
#pragma warning restore CA1031
        {
            ErrorText = failure;
        }
    }
}
