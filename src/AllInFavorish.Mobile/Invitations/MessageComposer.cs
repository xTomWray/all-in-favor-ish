using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Opens the phone's own message and email apps. The app never sees a contact.</summary>
internal sealed class MessageComposer : IMessageComposer
{
    /// <inheritdoc/>
    public Task<bool> ComposeTextAsync(string message) =>
        TryAsync(Sms.Default.IsComposeSupported, () => Sms.Default.ComposeAsync(new SmsMessage { Body = message }));

    /// <inheritdoc/>
    public Task<bool> ComposeEmailAsync(string subject, string message) => TryAsync(
        Email.Default.IsComposeSupported, () => Email.Default.ComposeAsync(new EmailMessage { Subject = subject, Body = message }));

    /// <inheritdoc/>
    public Task ShareAsync(string message) => Share.Default.RequestAsync(new ShareTextRequest(message, "Share invitation"));

    /// <inheritdoc/>
    public Task CopyAsync(string message) => Clipboard.Default.SetTextAsync(message);

    private static async Task<bool> TryAsync(bool isSupported, Func<Task> compose)
    {
        if (!isSupported)
        {
            return false;
        }

        try
        {
            await compose();
            return true;
        }
#pragma warning disable CA1031 // Each platform fails in its own way when the app is missing. The caller copies the message instead.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }
}
