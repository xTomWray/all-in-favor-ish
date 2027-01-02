using System.Text.Json.Serialization;

namespace AllInFavorish.Contracts.Invitations;

/// <summary>How far an invitation has come.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InvitationStatus>))]
public enum InvitationStatus
{
    /// <summary>Nobody has accepted it.</summary>
    [JsonStringEnumMemberName("open")]
    Open,

    /// <summary>Somebody accepted it, and the sender hasn't confirmed yet that this is the right person. Nothing else has changed.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>The two are friends, and the recipient joined the group if they wanted to.</summary>
    [JsonStringEnumMemberName("accepted")]
    Accepted,
}
