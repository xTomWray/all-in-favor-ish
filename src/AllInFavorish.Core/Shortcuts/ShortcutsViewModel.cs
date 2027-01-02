using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Shortcuts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Shortcuts;

/// <summary>Drives the screen with one group's shortcuts, and the person's own choice between Guys and Girls.</summary>
/// <remarks>Call every member on the screen's thread. The work continues there after each answer.</remarks>
/// <param name="session">Opens the account's shortcuts.</param>
public sealed partial class ShortcutsViewModel(IShortcutSession session) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private IShortcutService? _service;

    /// <summary>Gets the group that is shown.</summary>
    public Guid GroupId { get; private set; }

    /// <summary>Gets the group's name.</summary>
    [ObservableProperty]
    public partial string GroupName { get; private set; } = string.Empty;

    /// <summary>Gets Guys and Girls.</summary>
    public ObservableCollection<ShortcutItem> ReadyMade { get; } = [];

    /// <summary>Gets the person's own shortcuts by name.</summary>
    public ObservableCollection<ShortcutItem> Own { get; } = [];

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial ShortcutsState State { get; private set; }

    /// <summary>Gets a value indicating whether the service hasn't answered yet.</summary>
    public bool IsLoading => State == ShortcutsState.Loading;

    /// <summary>Gets a value indicating whether the shortcuts and the choice are shown.</summary>
    public bool IsReady => State == ShortcutsState.Ready;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the shortcuts.</summary>
    public bool IsNotReady => !IsReady;

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => State == ShortcutsState.Unavailable;

    /// <summary>Gets why there is nothing to show, or an empty string when there is.</summary>
    public string StateText => State switch
    {
        ShortcutsState.Loading => "Opening your shortcuts…",
        ShortcutsState.SignedOut => "Sign in to see your shortcuts",
        ShortcutsState.Unavailable => "Your shortcuts can't be shown right now. Check your connection.",
        ShortcutsState.NotAMember => "You're not in this group any more",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether the person has saved no shortcut in this group.</summary>
    [ObservableProperty]
    public partial bool HasNoOwn { get; private set; }

    /// <summary>Gets which ready-made shortcut includes this person.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGuys))]
    [NotifyPropertyChangedFor(nameof(IsGirls))]
    [NotifyPropertyChangedFor(nameof(IsNeither))]
    [NotifyPropertyChangedFor(nameof(ChoiceText))]
    public partial ShortcutChoice Choice { get; private set; }

    /// <summary>Gets a value indicating whether the person chose Guys.</summary>
    public bool IsGuys => Choice == ShortcutChoice.Guys;

    /// <summary>Gets a value indicating whether the person chose Girls.</summary>
    public bool IsGirls => Choice == ShortcutChoice.Girls;

    /// <summary>Gets a value indicating whether the person is in neither, by choice or because they never answered.</summary>
    public bool IsNeither => Choice == ShortcutChoice.None;

    /// <summary>Gets the choice as a sentence, so that it isn't told by color alone.</summary>
    public string ChoiceText => Choice switch
    {
        ShortcutChoice.Guys => "You're in Guys",
        ShortcutChoice.Girls => "You're in Girls",
        _ => "You're in neither",
    };

    /// <summary>Gets what went wrong with the last change, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Chooses the group. Call it before <see cref="ActivateAsync"/>.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="name">Its name.</param>
    public void Open(Guid groupId, string name)
    {
        GroupId = groupId;
        GroupName = name;
    }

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
            var service = await session.OpenShortcutsAsync(token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(service, _service))
            {
                // What belongs to another account must go before the first answer.
                _service = service;
                Clear(ShortcutsState.Loading);
            }

            if (service is null)
            {
                Clear(ShortcutsState.SignedOut);
                return;
            }

            if (State == ShortcutsState.Unavailable)
            {
                State = ShortcutsState.Loading;
            }

            var shortcuts = service.FindAsync(GroupId, token);
            var choice = service.ReadChoiceAsync(token);
            await Task.WhenAll(shortcuts, choice);
            token.ThrowIfCancellationRequested();
            Show(await shortcuts, await choice);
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
                Clear(ShortcutsState.Unavailable);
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

    // The command runs one save at a time, so an earlier choice can't overtake a later one.
    [RelayCommand]
    private async Task ChooseAsync(ShortcutChoice choice)
    {
        if (_service is not { } service || !IsReady || choice == Choice)
        {
            return;
        }

        try
        {
            await service.SaveChoiceAsync(choice, CancellationToken.None);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            ErrorText = "Your choice couldn't be saved. Try again when you're online.";
            return;
        }

        // A screen that has closed asks again when it opens.
        if (_active is not null)
        {
            await ActivateAsync();
        }
    }

    private void Show(GroupShortcuts? shortcuts, ShortcutChoice choice)
    {
        if (shortcuts is null)
        {
            Clear(ShortcutsState.NotAMember);
            return;
        }

        Replace(
            ReadyMade,
            [
                ShortcutItem.ReadyMade("Guys", shortcuts.Guys, shortcuts),
                ShortcutItem.ReadyMade("Girls", shortcuts.Girls, shortcuts),
            ]);
        Replace(Own, [.. shortcuts.Custom.Select(shortcut => ShortcutItem.Own(shortcut, shortcuts))]);
        HasNoOwn = Own.Count == 0;
        Choice = choice;
        State = ShortcutsState.Ready;
    }

    private void Clear(ShortcutsState state)
    {
        ReadyMade.Clear();
        Own.Clear();
        HasNoOwn = false;
        Choice = ShortcutChoice.None;
        State = state;
    }

    // An unchanged list stays as it is, because replacing its cards would make them flicker.
    private static void Replace(ObservableCollection<ShortcutItem> shown, IReadOnlyList<ShortcutItem> current)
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
