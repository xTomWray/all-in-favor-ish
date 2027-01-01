using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Core.Groups;

/// <summary>Keeps one account's groups on this phone. Every change is complete before the call returns.</summary>
public interface IGroupStore
{
    /// <summary>Reads everything.</summary>
    /// <returns>The groups by name, and a group that the service hasn't confirmed.</returns>
    GroupsSnapshot Read();

    /// <summary>Replaces all groups with the service's list, so that a group the person has left is gone.</summary>
    /// <param name="groups">Every current group.</param>
    /// <remarks>
    /// The current group stays current, or the first one by name takes its place. An unconfirmed group is settled when a
    /// group that the person owns has appeared under its name.
    /// </remarks>
    void Replace(IReadOnlyList<GroupDetails> groups);

    /// <summary>Makes a group the current one. Nothing changes when this phone doesn't hold it.</summary>
    /// <param name="groupId">The group.</param>
    void Switch(Guid groupId);

    /// <summary>Saves the intention to create a group, before it is sent.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The request to send. It is the earlier one when that had the same name and no answer.</returns>
    CreateGroupRequest BeginCreation(string name);

    /// <summary>Saves the created group as the current one and forgets the intention.</summary>
    /// <param name="group">The service's answer.</param>
    void CompleteCreation(GroupDetails group);

    /// <summary>Forgets the intention, because the service refused it.</summary>
    void AbandonCreation();
}
