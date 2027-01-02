using AllInFavorish.Contracts.Invitations;

namespace AllInFavorish.Api.Invitations;

/// <summary>What became of a request to invite somebody.</summary>
internal abstract record CreateInvitationResult
{
    private CreateInvitationResult()
    {
    }

    /// <summary>The invitation exists, from this attempt or an earlier one.</summary>
    /// <param name="Invitation">The invitation as it is now.</param>
    public sealed record Created(SentInvitation Invitation) : CreateInvitationResult;

    /// <summary>The caller can't see this person now. The reason stays secret.</summary>
    public sealed record PersonNotFound : CreateInvitationResult;

    /// <summary>The caller isn't in the group, or its owner doesn't let members offer it.</summary>
    public sealed record GroupNotAllowed : CreateInvitationResult;

    /// <summary>The caller has an unfinished invitation for the same person and group.</summary>
    public sealed record AlreadyInvited : CreateInvitationResult;

    /// <summary>The same identifier belongs to another invitation.</summary>
    public sealed record IdentifierReused : CreateInvitationResult;
}
