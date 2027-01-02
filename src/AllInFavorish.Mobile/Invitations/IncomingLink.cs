using AllInFavorish.Core.Invitations;

namespace AllInFavorish.Mobile.Invitations;

/// <summary>Takes an invitation link that another app opened, and shows it once the app has a window. Call it on the main thread.</summary>
internal static class IncomingLink
{
    private static string? _waiting;
    private static bool _isReady;

    /// <summary>Opens the invitation behind a link. Any other address is ignored.</summary>
    /// <param name="link">What the other app opened.</param>
    public static void Receive(string? link)
    {
        if (link?.StartsWith(InvitationLink.Start, StringComparison.OrdinalIgnoreCase) == true
            && InvitationLink.FindCode(link) is { } code)
        {
            _waiting = code;
            _ = ShowAsync();
        }
    }

    /// <summary>Says that pages can be opened from now on.</summary>
    public static void BecomeReady()
    {
        _isReady = true;
        _ = ShowAsync();
    }

    private static async Task ShowAsync()
    {
        if (_isReady && _waiting is { } code)
        {
            _waiting = null;
            await ReceivedInvitationPage.OpenAsync(code);
        }
    }
}
