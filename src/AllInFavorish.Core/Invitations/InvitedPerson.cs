namespace AllInFavorish.Core.Invitations;

/// <summary>Somebody whom the person can invite.</summary>
/// <param name="Name">The name to show.</param>
/// <param name="FriendshipId">The friend, or the friend in whose list the person is. Null for somebody new.</param>
/// <param name="PersonId">The person in that friend's list, or null for the friend.</param>
public sealed record InvitedPerson(string Name, Guid? FriendshipId, Guid? PersonId)
{
    /// <summary>Gets the choice for somebody whom the app doesn't know.</summary>
    public static InvitedPerson SomebodyNew { get; } = new("Somebody new", null, null);

    /// <summary>Gets a value indicating whether this is a friend already, who can only be invited into a group.</summary>
    public bool IsFriend => FriendshipId is not null && PersonId is null;

    /// <summary>Returns the name, which a list of choices shows.</summary>
    /// <returns>The name.</returns>
    public override string ToString() => Name;
}
