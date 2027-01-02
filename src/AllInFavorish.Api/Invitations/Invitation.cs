using System.Globalization;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Invitations;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Invitations;

/// <summary>An invitation with the accounts and the secret that no other person may see.</summary>
/// <param name="InvitationId">Identifies it.</param>
/// <param name="Code">The secret in its link. It is kept as it is, because the sender can share it again.</param>
/// <param name="Sender">Who sent it, with the name they had then.</param>
/// <param name="RecipientName">Whom the sender invited.</param>
/// <param name="RecipientId">The one account that may accept it, or null for somebody new.</param>
/// <param name="GroupId">The offered group, or null.</param>
/// <param name="GroupName">The group's name when it was sent, or null.</param>
/// <param name="MembershipId">The sender's stay in that group, or null.</param>
/// <param name="Status">How far it has come.</param>
/// <param name="AcceptedBy">Who accepted it, or null.</param>
/// <param name="JoinsGroup">Whether that person wants to join the group.</param>
/// <param name="CreatedAt">When it was sent.</param>
/// <param name="ExpiresAt">When it stops working.</param>
/// <param name="Request">What the sender asked for, to recognize a retry.</param>
internal sealed record Invitation(
    Guid InvitationId,
    string Code,
    Caller Sender,
    string RecipientName,
    string? RecipientId,
    Guid? GroupId,
    string? GroupName,
    Guid? MembershipId,
    InvitationStatus Status,
    Caller? AcceptedBy,
    bool JoinsGroup,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string Request = "")
{
    /// <summary>Reads an invitation from its item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The invitation.</returns>
    public static Invitation From(Dictionary<string, AttributeValue> item) => new(
        ReadId(item, "invitationId")!.Value,
        item["code"].S,
        new Caller(item["senderId"].S, item["senderName"].S),
        item["recipientName"].S,
        Read(item, "recipientId"),
        ReadId(item, "groupId"),
        Read(item, "groupName"),
        ReadId(item, "membershipId"),
        Enum.Parse<InvitationStatus>(item["phase"].S),
        Read(item, "acceptedById") is { } accountId ? new Caller(accountId, item["acceptedByName"].S) : null,
        item["joinsGroup"].BOOL == true,
        ReadTime(item, "createdAt"),
        ReadTime(item, "expiresAt"),
        item["request"].S);

    /// <summary>Gets a time as DynamoDB can compare it.</summary>
    /// <param name="time">The time.</param>
    /// <returns>Milliseconds since 1970.</returns>
    public static AttributeValue Moment(DateTimeOffset time) =>
        new() { N = time.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) };

    /// <summary>Gets the values of a new invitation's item.</summary>
    /// <param name="request">What the sender asked for.</param>
    /// <returns>Everything but the key.</returns>
    public Dictionary<string, AttributeValue> ToItem(string request)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["invitationId"] = new(InvitationId.ToString()),
            ["code"] = new(Code),
            ["senderId"] = new(Sender.AccountId),
            ["senderName"] = new(Sender.DisplayName),
            ["recipientName"] = new(RecipientName),
            ["phase"] = new(Status.ToString()),
            ["joinsGroup"] = new() { BOOL = JoinsGroup },
            ["createdAt"] = Moment(CreatedAt),
            ["expiresAt"] = Moment(ExpiresAt),
            ["request"] = new(request),
        };

        // DynamoDB tells a missing value from an empty one, and the conditions rely on that.
        if (RecipientId is not null)
        {
            item["recipientId"] = new(RecipientId);
        }

        if (GroupId is not null)
        {
            item["groupId"] = new(GroupId.ToString());
            item["groupName"] = new(GroupName);
            item["membershipId"] = new(MembershipId.ToString());
        }

        return item;
    }

    /// <summary>Gets what the sender may see.</summary>
    /// <returns>The invitation without accounts.</returns>
    public SentInvitation AsSent() => new(
        InvitationId, RecipientName, GroupName, Status, AcceptedBy?.DisplayName, JoinsGroup, Code, ExpiresAt, RecipientId is null);

    private static string? Read(Dictionary<string, AttributeValue> item, string name) => item.GetValueOrDefault(name)?.S;

    private static Guid? ReadId(Dictionary<string, AttributeValue> item, string name) =>
        Read(item, name) is { } id ? Guid.Parse(id, CultureInfo.InvariantCulture) : null;

    private static DateTimeOffset ReadTime(Dictionary<string, AttributeValue> item, string name) =>
        DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(item[name].N, CultureInfo.InvariantCulture));
}
