using System.Text.Json.Serialization;

namespace AllInFavorish.Contracts.Groups;

/// <summary>What a person may do in a group.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GroupRole>))]
public enum GroupRole
{
    /// <summary>Sees the group and its members.</summary>
    [JsonStringEnumMemberName("member")]
    Member,

    /// <summary>Also looks after the group. Every group has exactly one owner.</summary>
    [JsonStringEnumMemberName("owner")]
    Owner,
}
