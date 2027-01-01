using System.Collections.ObjectModel;
using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Rsvps;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Groups;

/// <summary>Drives the screen on which a person sees their groups, switches between them and creates one.</summary>
/// <remarks>
/// Call <see cref="ActivateAsync"/> when the screen appears and <see cref="Deactivate"/> when it goes away, both on the
/// screen's thread.
/// </remarks>
/// <param name="session">Opens the account's groups.</param>
/// <param name="dispatcher">Runs updates on the screen's thread.</param>
public sealed partial class GroupsViewModel(IGroupSession session, IUiDispatcher dispatcher) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private GroupRepository? _repository;
    private GroupRepository? _shown;
    private long _latestRead;
    private long _latestShown;
    private string? _unconfirmed;

    /// <summary>Gets the groups by name. A group keeps its item for as long as it is shown.</summary>
    public ObservableCollection<GroupItemViewModel> Items { get; } = [];

    /// <summary>Gets what the screen can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(CanAdd))]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial GroupsState State { get; private set; }

    /// <summary>Gets a value indicating whether the first read is still running.</summary>
    public bool IsLoading => State == GroupsState.Loading;

    /// <summary>Gets a value indicating whether <see cref="StateText"/> replaces the groups.</summary>
    public bool IsNotReady => State != GroupsState.Ready;

    /// <summary>Gets a value indicating whether the person can create a group.</summary>
    public bool CanAdd => State is GroupsState.Ready or GroupsState.Empty;

    /// <summary>Gets why there are no groups to show, or an empty string when there are.</summary>
    public string StateText => State switch
    {
        GroupsState.Loading => "Opening your groups…",
        GroupsState.Empty => "You're not in a group yet",
        GroupsState.SignedOut => "Sign in to see your groups",
        GroupsState.Locked => "Your saved groups couldn't be opened. Nothing was deleted.",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether the service couldn't be asked, so the groups may have changed since.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial bool IsOutdated { get; private set; }

    /// <summary>Gets a value indicating whether trying again could help.</summary>
    public bool CanRetry => IsOutdated || State == GroupsState.Locked;

    /// <summary>Gets or sets the name for a new group.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    /// <summary>Gets why the group wasn't created, or null when nothing is wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has a message.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Shows the saved groups, then asks the service for the current ones.</summary>
    /// <returns>A task that completes after the attempt to refresh. It doesn't throw when something fails.</returns>
    public async Task ActivateAsync()
    {
        Deactivate();
        _active = new CancellationTokenSource();
        var token = _active.Token;
        if (Items.Count == 0)
        {
            State = GroupsState.Loading;
        }

        try
        {
            var repository = await session.OpenGroupsAsync(token);
            token.ThrowIfCancellationRequested();
            _repository = repository;
            if (repository is null)
            {
                Post(() => Show(null), token);
                return;
            }

            repository.Changed += OnChanged;
            await ReadAsync(repository, token);
            await RefreshAsync(repository, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The screen closed or a newer attempt took over.
        }
#pragma warning disable CA1031 // Any failure to open or read has the same meaning here: the groups can't be shown.
        catch (Exception)
#pragma warning restore CA1031
        {
            Post(() => State = GroupsState.Locked, token);
        }
    }

    /// <summary>Stops following the account. The groups stay in memory.</summary>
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

    /// <summary>Stops following the account.</summary>
    public void Dispose() => Deactivate();

    // Retry must work while an earlier attempt hangs, so it may overlap and replaces that attempt.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryAsync() => ActivateAsync();

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SwitchAsync(GroupItemViewModel item)
    {
        if (_repository is { } repository && !item.IsCurrent)
        {
            await TryAsync(() => repository.SwitchAsync(item.Group.GroupId));
            await ReloadAsync();
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var name = NewName.Trim();
        ErrorText = name.Length switch
        {
            0 => "Give your group a name.",
            > CreateGroupRequest.MaxNameLength => $"Use at most {CreateGroupRequest.MaxNameLength} characters.",
            _ => null,
        };
        _unconfirmed = null;
        if (HasError || _repository is not { } repository)
        {
            return;
        }

        try
        {
            await repository.CreateAsync(name);
            NewName = string.Empty;
        }
        catch (GroupRefusedException)
        {
            ErrorText = "This group couldn't be created. Try another name.";
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            ShowUnconfirmed(name);
        }
#pragma warning disable CA1031 // The phone's own storage failed. The service may have the group, so this promises nothing.
        catch (Exception)
#pragma warning restore CA1031
        {
            ErrorText = "Something went wrong on this phone. Try again.";
        }

        await ReloadAsync();
    }

    private async Task RefreshAsync(GroupRepository repository, CancellationToken token)
    {
        try
        {
            await repository.RefreshAsync(token);
            await ReadAsync(repository, token);
            Post(() => IsOutdated = false, token);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
        {
            Post(() => IsOutdated = true, token);
        }
    }

    private async Task ReadAsync(GroupRepository repository, CancellationToken token)
    {
        var read = Interlocked.Increment(ref _latestRead);
        var snapshot = await repository.ReadAsync(token);
        Post(
            () =>
            {
                // A later read has already shown newer state.
                if (read > _latestShown)
                {
                    _latestShown = read;
                    Show(snapshot);
                }
            },
            token);
    }

    private async Task TryAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
#pragma warning disable CA1031 // Any failure to read or save has the same meaning here: the groups can't be used.
        catch (Exception)
#pragma warning restore CA1031
        {
            dispatcher.Post(() => State = GroupsState.Locked);
        }
    }

    // Another screen or an earlier visit to this one can finish a change, too.
    private void OnChanged(object? sender, EventArgs e) => dispatcher.Post(() => _ = ReloadAsync());

    private Task ReloadAsync()
    {
        if (_active is not { } active || _repository is not { } repository)
        {
            return Task.CompletedTask;
        }

        var token = active.Token;
        return TryAsync(async () =>
        {
            try
            {
                await ReadAsync(repository, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The screen closed.
            }
        });
    }

    private void Post(Action action, CancellationToken token) => dispatcher.Post(() =>
    {
        if (!token.IsCancellationRequested)
        {
            action();
        }
    });

    // Changes the list in place, because replacing a card would make it flicker.
    private void Show(GroupsSnapshot? snapshot)
    {
        // What belongs to another account must go, including a name that was typed for it.
        var isAnotherAccount = !ReferenceEquals(_shown, _repository);
        if (isAnotherAccount)
        {
            _shown = _repository;
            Items.Clear();
            NewName = string.Empty;
            ErrorText = null;
            _unconfirmed = null;
            IsOutdated = false;
        }

        var groups = snapshot?.Groups ?? [];
        for (var index = 0; index < groups.Count; index++)
        {
            var known = Items.FirstOrDefault(item => item.Group.GroupId == groups[index].Group.GroupId);
            if (known is null)
            {
                Items.Insert(index, new GroupItemViewModel(groups[index]));
                continue;
            }

            known.Local = groups[index];
            if (Items.IndexOf(known) is var position && position != index)
            {
                Items.Move(position, index);
            }
        }

        while (Items.Count > groups.Count)
        {
            Items.RemoveAt(Items.Count - 1);
        }

        if (isAnotherAccount && snapshot?.UnconfirmedName is { } name)
        {
            // After a restart, the person finds the name that was never confirmed.
            NewName = name;
            ShowUnconfirmed(name);
        }
        else if (_unconfirmed is not null && snapshot?.UnconfirmedName is null)
        {
            // The group has appeared, so it had been created after all.
            NewName = NewName.Trim() == _unconfirmed ? string.Empty : NewName;
            ErrorText = null;
            _unconfirmed = null;
        }

        State = snapshot is null ? GroupsState.SignedOut : groups.Count == 0 ? GroupsState.Empty : GroupsState.Ready;
    }

    private void ShowUnconfirmed(string name)
    {
        _unconfirmed = name;
        ErrorText = $"We couldn't confirm that “{name}” was created. Create it again when you're online. You won't get two.";
    }
}
