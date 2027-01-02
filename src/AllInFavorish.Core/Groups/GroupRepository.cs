using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Core.Groups;

/// <summary>The one source of an account's groups. Screens read the phone's copy, which the service keeps up to date.</summary>
/// <param name="store">The account's local store.</param>
/// <param name="service">The shared service.</param>
public sealed class GroupRepository(IGroupStore store, IGroupService service)
{
    private readonly Lock _gate = new();
    private long _lastStarted;
    private long _lastSaved;

    /// <summary>Occurs after saved groups may have changed. It can be raised on any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads the phone's copy.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The groups, and a group that the service hasn't confirmed.</returns>
    public Task<GroupsSnapshot> ReadAsync(CancellationToken cancellationToken = default) => Task.Run(store.Read, cancellationToken);

    /// <summary>Makes a group the current one. This works offline.</summary>
    /// <param name="groupId">The group.</param>
    /// <returns>A task that completes once the choice survives a restart.</returns>
    public async Task SwitchAsync(Guid groupId)
    {
        await Task.Run(() => store.Switch(groupId)).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Replaces the phone's copy with the service's groups. A failure leaves the copy as it was.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes once the copy is saved.</returns>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var started = Interlocked.Increment(ref _lastStarted);
        var groups = new List<GroupDetails>();
        foreach (var summary in await service.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            // Null when the person was removed just now.
            if (await service.FindAsync(summary.GroupId, cancellationToken).ConfigureAwait(false) is { } group)
            {
                groups.Add(group);
            }
        }

        await Task.Run(() => Save(started, () => store.Replace(groups)), cancellationToken).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Creates a group and makes it the current one.</summary>
    /// <remarks>
    /// It takes no cancellation, so leaving a screen can't hide a group that was created. After a failure without an
    /// answer, calling this again with the same name can't create a second group, even after a restart.
    /// </remarks>
    /// <param name="name">A name without spaces around it.</param>
    /// <returns>A task that completes once the group is saved on this phone.</returns>
    /// <exception cref="GroupRefusedException">The service will never accept this group.</exception>
    public async Task CreateAsync(string name)
    {
        var request = await Task.Run(() => store.BeginCreation(name)).ConfigureAwait(false);
        try
        {
            var group = await service.CreateAsync(request, CancellationToken.None).ConfigureAwait(false);
            await Task.Run(() => Save(Interlocked.Increment(ref _lastStarted), () => store.CompleteCreation(group))).ConfigureAwait(false);
        }
        catch (GroupRefusedException)
        {
            await Task.Run(store.AbandonCreation).ConfigureAwait(false);
            throw;
        }
        finally
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Leaves a group. Its people are gone from this phone before anything else is asked.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The person's own stay in it.</param>
    /// <returns>A task that completes once the phone has forgotten the group.</returns>
    /// <exception cref="GroupRefusedException">The person owns the group and has to hand it over first.</exception>
    public async Task LeaveAsync(Guid groupId, Guid membershipId)
    {
        await service.EndMembershipAsync(groupId, membershipId, CancellationToken.None).ConfigureAwait(false);
        await Task.Run(() => Save(
            Interlocked.Increment(ref _lastStarted),
            () => store.Replace([.. store.Read().Groups.Select(item => item.Group).Where(group => group.GroupId != groupId)]))).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes somebody from a group that the person owns, and reads the groups again.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The stay in the group that ends.</param>
    /// <returns>A task that completes once the phone shows the remaining members.</returns>
    /// <exception cref="GroupRefusedException">The person doesn't own the group any more.</exception>
    public async Task RemoveAsync(Guid groupId, Guid membershipId)
    {
        await service.EndMembershipAsync(groupId, membershipId, CancellationToken.None).ConfigureAwait(false);
        await RefreshAsync().ConfigureAwait(false);
    }

    /// <summary>Makes another member the owner, and reads the groups again.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="membershipId">The next owner's stay in the group.</param>
    /// <returns>A task that completes once the phone shows the new owner.</returns>
    /// <exception cref="GroupRefusedException">The person doesn't own the group, or the other one has left.</exception>
    public async Task TransferAsync(Guid groupId, Guid membershipId)
    {
        await service.TransferAsync(groupId, membershipId, CancellationToken.None).ConfigureAwait(false);
        await RefreshAsync().ConfigureAwait(false);
    }

    // A list that was requested before a newer change doesn't know about it, and would undo it.
    private void Save(long started, Action save)
    {
        lock (_gate)
        {
            if (started > _lastSaved)
            {
                save();
                _lastSaved = started;
            }
        }
    }
}
