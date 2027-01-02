namespace AllInFavorish.Core.Invitations;

/// <summary>Remembers on this phone for which invitations the person cleared Join.</summary>
/// <remarks>
/// It belongs to the phone and not to an account, because somebody can clear Join before they sign in. It survives a restart,
/// and the same invitation in another message finds the same choice.
/// </remarks>
public interface IJoinChoices
{
    /// <summary>Reads whether the person cleared Join.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <returns>True when they did. An invitation starts with Join checked.</returns>
    bool IsCleared(Guid invitationId);

    /// <summary>Saves the person's choice.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="isCleared">Whether Join is cleared.</param>
    void Save(Guid invitationId, bool isCleared);
}
