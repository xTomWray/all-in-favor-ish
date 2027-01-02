namespace AllInFavorish.Core.Invitations;

/// <summary>Opens the phone's own apps with a prepared message. The person chooses the recipient there and sends it.</summary>
/// <remarks>The phone doesn't say whether a message was sent, so nobody may claim that it was.</remarks>
public interface IMessageComposer
{
    /// <summary>Prepares a text message.</summary>
    /// <param name="message">The text.</param>
    /// <returns>False when the phone can't do this.</returns>
    Task<bool> ComposeTextAsync(string message);

    /// <summary>Prepares an email.</summary>
    /// <param name="subject">The subject.</param>
    /// <param name="message">The text.</param>
    /// <returns>False when the phone can't do this.</returns>
    Task<bool> ComposeEmailAsync(string subject, string message);

    /// <summary>Opens the phone's own list of apps that can share a text.</summary>
    /// <param name="message">The text.</param>
    /// <returns>A task that completes once the list was shown.</returns>
    Task ShareAsync(string message);

    /// <summary>Copies a text.</summary>
    /// <param name="message">The text.</param>
    /// <returns>A task that completes once it can be pasted.</returns>
    Task CopyAsync(string message);
}
