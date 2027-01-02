using System.Text.RegularExpressions;

namespace AllInFavorish.Core.Invitations;

/// <summary>The link that carries an invitation's code from one phone to another.</summary>
public static partial class InvitationLink
{
    /// <summary>What the phones are registered for. The iOS copy is in Info.plist.</summary>
    public const string Scheme = "allinfavorish";

    /// <summary>The part of a link that says it's an invitation.</summary>
    public const string Host = "invite";

    /// <summary>The start of every link.</summary>
    /// <remarks>
    /// Another app can register for it too and read a code. For somebody new, the sender therefore confirms who accepted. A
    /// link with a web address of our own can replace it once there is one.
    /// </remarks>
    public const string Start = $"{Scheme}://{Host}/";

    /// <summary>Gets the link for a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The link.</returns>
    public static string For(string code) => Start + code;

    /// <summary>Finds the code in a link, in a whole message, or on its own.</summary>
    /// <param name="text">What the person opened or pasted.</param>
    /// <returns>The code, or null when there is none.</returns>
    public static string? FindCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var start = text.IndexOf(Start, StringComparison.OrdinalIgnoreCase);
        var match = Code().Match(start < 0 ? text : text[(start + Start.Length)..]);
        return match.Success && (start < 0 || match.Index == 0) ? match.Value : null;
    }

    [GeneratedRegex("(?<![A-Za-z0-9_-])[A-Za-z0-9_-]{43}(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant)]
    private static partial Regex Code();
}
