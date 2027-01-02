using AllInFavorish.Contracts.Invitations;

namespace AllInFavorish.Api.Invitations;

/// <summary>What became of accepting or confirming an invitation.</summary>
internal abstract record AcceptInvitationResult
{
    private AcceptInvitationResult()
    {
    }

    /// <summary>It was accepted, now or earlier. The first choice counts.</summary>
    /// <param name="Invitation">The invitation with the recorded choice.</param>
    public sealed record Done(ReceivedInvitation Invitation) : AcceptInvitationResult;

    /// <summary>The group can't be joined with this invitation now. Neither a friendship nor a membership was made.</summary>
    public sealed record GroupUnavailable : AcceptInvitationResult;

    /// <summary>The invitation is unknown, expired, used, withdrawn or for somebody else. Which one stays secret.</summary>
    public sealed record Unusable : AcceptInvitationResult;
}
