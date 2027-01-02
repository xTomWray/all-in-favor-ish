using System.Text.Json.Serialization;

namespace AllInFavorish.Contracts.Groups;

/// <summary>Who may offer a group together with an invitation to the app.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AppInvitePolicy>))]
public enum AppInvitePolicy
{
    /// <summary>Only the group's owner. Every group starts like this.</summary>
    [JsonStringEnumMemberName("ownerOnly")]
    OwnerOnly,

    /// <summary>Every current member.</summary>
    [JsonStringEnumMemberName("allMembers")]
    AllMembers,
}
