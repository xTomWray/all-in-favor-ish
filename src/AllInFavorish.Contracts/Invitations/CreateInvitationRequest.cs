namespace AllInFavorish.Contracts.Invitations;

/// <summary>Asks for an invitation to one person: a friend, somebody in a friend's list, or somebody new.</summary>
/// <param name="GroupId">The one group to offer, or null for no group. It can't be changed afterwards.</param>
/// <param name="NewPersonName">
/// What the sender calls somebody new, up to 50 characters. Only the sender sees it. Null when <paramref name="FriendshipId"/>
/// says who it is.
/// </param>
/// <param name="FriendshipId">The friend to invite into a group, or the friend in whose list the person is. Null for somebody new.</param>
/// <param name="PersonId">The person in that friend's list, or null for the friend.</param>
public sealed record CreateInvitationRequest(Guid? GroupId, string? NewPersonName, Guid? FriendshipId, Guid? PersonId)
{
    /// <summary>The longest name for somebody new, in characters.</summary>
    public const int MaxNameLength = 50;
}
