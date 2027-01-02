using System.Globalization;
using System.Text.RegularExpressions;

namespace AllInFavorish.Core.People;

/// <summary>Decides what stands for a person: a picture that the app has, or their initials on a color.</summary>
public static partial class PersonPicture
{
    /// <summary>Checks the name of a picture, which comes from the service and becomes part of a file's name.</summary>
    /// <param name="name">The name, or null for none.</param>
    /// <returns>True for lowercase letters, digits and underscores that start with a letter.</returns>
    public static bool IsName(string? name) => name is not null && NamePattern().IsMatch(name);

    /// <summary>Gets the first letters of the first and the last word, such as MD for "Morgan (Dash)".</summary>
    /// <param name="displayName">The person's name.</param>
    /// <returns>One or two capitals, or an empty string when the name has no letter or digit.</returns>
    public static string Initials(string displayName)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        var words = WordPattern().Matches(displayName);
        return words.Count switch
        {
            0 => string.Empty,
            1 => First(words[0]),
            _ => First(words[0]) + First(words[^1]),
        };

        // An accent can be a character of its own, and some letters take two.
        static string First(Match word) => StringInfo.GetNextTextElement(word.Value).ToUpperInvariant();
    }

    /// <summary>Picks a color for a name, which is the same on every phone.</summary>
    /// <param name="displayName">The person's name.</param>
    /// <param name="colors">How many colors there are.</param>
    /// <returns>A number from 0 and below <paramref name="colors"/>.</returns>
    public static int ColorOf(string displayName, int colors)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(colors);

        // A string's own hash code differs each time the app starts.
        return (int)(displayName.Aggregate(0u, (sum, letter) => unchecked((sum * 31) + letter)) % (uint)colors);
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,39}\z")]
    private static partial Regex NamePattern();

    // An apostrophe stays inside its word, so O'Neil is one.
    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\p{M}'’]*")]
    private static partial Regex WordPattern();
}
