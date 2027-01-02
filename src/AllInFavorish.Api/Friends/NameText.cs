using System.Text;

namespace AllInFavorish.Api.Friends;

/// <summary>Compares display names without upper and lower case, accents and punctuation.</summary>
internal static class NameText
{
    /// <summary>Gets the part of a name that searching and sorting look at.</summary>
    /// <param name="name">A name such as "Zoë O'Neil (Zo)".</param>
    /// <returns>Its words, such as "ZOE ONEIL ZO". Empty when the name has no letter or digit.</returns>
    public static string Simplify(string name)
    {
        var text = new StringBuilder(name.Length);
        foreach (var rune in name.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                text.Append(Rune.ToUpperInvariant(rune));
            }
            else if (Rune.IsWhiteSpace(rune) && text.Length > 0 && text[^1] != ' ')
            {
                text.Append(' ');
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>Orders people by name.</summary>
    /// <param name="people">The people.</param>
    /// <param name="name">Gets a display name.</param>
    /// <param name="id">Gets an identifier, which decides between equal names.</param>
    public static List<T> Sort<T>(IEnumerable<T> people, Func<T, string> name, Func<T, Guid> id) =>
        [.. people.OrderBy(person => Simplify(name(person)), StringComparer.Ordinal).ThenBy(id)];
}
