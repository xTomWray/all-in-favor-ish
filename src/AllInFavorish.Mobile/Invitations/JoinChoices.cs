using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Keeps cleared Join choices in the app's settings on this phone. An invitation's identifier gives no access.</summary>
internal sealed class JoinChoices : IJoinChoices
{
    /// <inheritdoc/>
    public bool IsCleared(Guid invitationId) => Preferences.Default.Get(Key(invitationId), false);

    /// <inheritdoc/>
    public void Save(Guid invitationId, bool isCleared)
    {
        if (isCleared)
        {
            Preferences.Default.Set(Key(invitationId), true);
        }
        else
        {
            Preferences.Default.Remove(Key(invitationId));
        }
    }

    private static string Key(Guid invitationId) => $"invitation.{invitationId:N}.join-cleared";
}
