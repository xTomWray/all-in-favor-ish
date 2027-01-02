using System.Buffers.Text;
using System.Security.Cryptography;

namespace AllInFavorish.Api.Invitations;

/// <summary>The secret in an invitation's link: the invitation's identifier and 128 random bits, as 43 characters.</summary>
internal static class InvitationCode
{
    private const int IdLength = 16;
    private const int SecretLength = 16;

    /// <summary>Makes a code that nobody can guess.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <returns>The code. It contains only letters, digits, - and _.</returns>
    public static string Create(Guid invitationId) =>
        Base64Url.EncodeToString([.. invitationId.ToByteArray(), .. RandomNumberGenerator.GetBytes(SecretLength)]);

    /// <summary>Reads which invitation a code is for. This doesn't prove that the code is right.</summary>
    /// <param name="code">What somebody sent.</param>
    /// <returns>The invitation, or null when this can't be a code.</returns>
    public static Guid? ReadId(string? code)
    {
        Span<byte> bytes = stackalloc byte[IdLength + SecretLength];
        return code is { Length: 43 } && Base64Url.TryDecodeFromChars(code, bytes, out var written) && written == bytes.Length
            ? new Guid(bytes[..IdLength])
            : null;
    }

    /// <summary>Compares two codes in a time that doesn't tell how much of them is equal.</summary>
    /// <param name="expected">The invitation's code.</param>
    /// <param name="actual">What somebody sent, or null.</param>
    /// <returns>Whether they are the same.</returns>
    public static bool Matches(string expected, string? actual) =>
        actual is not null && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected), System.Text.Encoding.UTF8.GetBytes(actual));
}
