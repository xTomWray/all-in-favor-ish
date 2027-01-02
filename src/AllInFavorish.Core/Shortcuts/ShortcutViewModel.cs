using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Shortcuts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Shortcuts;

/// <summary>Drives the form that makes, renames, changes or deletes one of the person's own shortcuts.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's shortcuts.</param>
public sealed partial class ShortcutViewModel(IShortcutSession session) : ObservableObject
{
    private static readonly string[] ReadyMadeNames = ["Everyone", "Guys", "Girls"];

    private IShortcutService? _service;
    private GroupShortcuts? _group;
    private Guid _groupId;
    private Guid _shortcutId;

    /// <summary>Gets the group's members by name, each with whether the shortcut includes them.</summary>
    public ObservableCollection<PersonChoice> People { get; } = [];

    /// <summary>Gets a value indicating whether the shortcut exists already, so that it can be deleted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    public partial bool IsExisting { get; private set; }

    /// <summary>Gets the screen's title.</summary>
    public string Heading => IsExisting ? "Edit shortcut" : "New shortcut";

    /// <summary>Gets or sets the shortcut's name.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    public partial ShortcutsState State { get; private set; }

    /// <summary>Gets a value indicating whether the service hasn't answered yet.</summary>
    public bool IsLoading => State == ShortcutsState.Loading;

    /// <summary>Gets a value indicating whether the form can be used.</summary>
    public bool IsReady => State == ShortcutsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the form.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == ShortcutsState.Unavailable;

    /// <summary>Gets a value indicating whether there is something to delete.</summary>
    public bool CanDelete => IsExisting && IsReady;

    /// <summary>Gets why there is no form, or an empty string when there is.</summary>
    public string StateText => State switch
    {
        ShortcutsState.Loading => "Opening the group…",
        ShortcutsState.SignedOut => "Sign in to save a shortcut",
        ShortcutsState.Unavailable => "The group can't be shown right now. Check your connection.",
        ShortcutsState.NotAMember => "You're not in this group any more",
        _ => string.Empty,
    };

    /// <summary>Gets why nothing was saved or deleted, or null when nothing is wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Gets a value indicating whether the shortcut was saved or deleted, so the screen can close.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; private set; }

    /// <summary>Reads the group and fills in the form. Call it once for each screen.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="shortcutId">The shortcut to change, or null for a new one.</param>
    /// <returns>A task that completes after the attempt. It doesn't throw when something fails.</returns>
    public Task OpenAsync(Guid groupId, Guid? shortcutId)
    {
        _groupId = groupId;

        // Chosen here and not when saving, so that a save without an answer can be repeated without making two.
        _shortcutId = shortcutId ?? Guid.NewGuid();
        IsExisting = shortcutId is not null;
        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        State = ShortcutsState.Loading;
        try
        {
            _service = await session.OpenShortcutsAsync(CancellationToken.None);
            if (_service is null)
            {
                State = ShortcutsState.SignedOut;
                return;
            }

            if (await _service.FindAsync(_groupId, CancellationToken.None) is not { } group)
            {
                State = ShortcutsState.NotAMember;
                return;
            }

            Show(group);
            State = ShortcutsState.Ready;
        }
#pragma warning disable CA1031 // Whatever failed, the person can only try again.
        catch (Exception)
#pragma warning restore CA1031
        {
            State = ShortcutsState.Unavailable;
        }
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    [RelayCommand]
    private void AddEveryone() => Choose(People.Select(person => person.MembershipId));

    [RelayCommand]
    private void AddGuys() => Choose(_group?.Guys ?? []);

    [RelayCommand]
    private void AddGirls() => Choose(_group?.Girls ?? []);

    [RelayCommand]
    private async Task SaveAsync()
    {
        var name = Name.Trim();
        var people = People.Where(person => person.IsChosen).Select(person => person.MembershipId).ToList();
        ErrorText = FindProblem(name, people.Count);
        if (HasError || _service is not { } service)
        {
            return;
        }

        try
        {
            if (await service.SaveAsync(_groupId, _shortcutId, new SaveShortcutRequest(name, people), CancellationToken.None))
            {
                IsDone = true;
                return;
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = "The shortcut couldn't be saved. Try again when you're online.";
            return;
        }

        await LoadAsync();
        ErrorText = "Somebody has left the group. Check who is chosen, and save again.";
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_service is not { } service)
        {
            return;
        }

        try
        {
            await service.DeleteAsync(_groupId, _shortcutId, CancellationToken.None);
            IsDone = true;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = "The shortcut couldn't be deleted. Try again when you're online.";
        }
    }

    private string? FindProblem(string name, int people)
    {
        if (name.Length == 0)
        {
            return "Give your shortcut a name.";
        }

        if (name.Length > SaveShortcutRequest.MaxNameLength)
        {
            return $"Use at most {SaveShortcutRequest.MaxNameLength} characters.";
        }

        // Two with the same name would look alike when somebody picks one in a hurry.
        var taken = ReadyMadeNames.Concat((_group?.Custom ?? []).Where(other => other.ShortcutId != _shortcutId).Select(other => other.Name));
        if (taken.Contains(name, StringComparer.CurrentCultureIgnoreCase))
        {
            return $"You already have a shortcut named “{name}”.";
        }

        return people == 0 ? "Choose at least one person." : null;
    }

    private void Choose(IEnumerable<Guid> people)
    {
        var added = people.ToHashSet();
        foreach (var person in People.Where(person => added.Contains(person.MembershipId)))
        {
            person.IsChosen = true;
        }
    }

    // The first time, the form shows what was saved. Later it keeps what the person has changed.
    private void Show(GroupShortcuts group)
    {
        var chosen = People.Where(person => person.IsChosen).Select(person => person.MembershipId).ToHashSet();
        if (_group is null && group.Custom.FirstOrDefault(item => item.ShortcutId == _shortcutId) is { } saved)
        {
            Name = saved.Name;
            chosen = [.. saved.MembershipIds];
        }

        _group = group;
        People.Clear();
        foreach (var member in group.Members)
        {
            People.Add(new PersonChoice(member) { IsChosen = chosen.Contains(member.MembershipId) });
        }
    }
}
