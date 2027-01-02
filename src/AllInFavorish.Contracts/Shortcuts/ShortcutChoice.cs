using System.Text.Json.Serialization;

namespace AllInFavorish.Contracts.Shortcuts;

/// <summary>Which ready-made shortcut a person wants to be in. Only that person can choose it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ShortcutChoice>))]
public enum ShortcutChoice
{
    /// <summary>Neither. This is also the answer of everybody who hasn't chosen.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The Guys shortcut.</summary>
    [JsonStringEnumMemberName("guys")]
    Guys,

    /// <summary>The Girls shortcut.</summary>
    [JsonStringEnumMemberName("girls")]
    Girls,
}
