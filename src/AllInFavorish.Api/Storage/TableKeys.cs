using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Storage;

/// <summary>The layout of the table. Every item has a partition key and a sort key.</summary>
/// <remarks>
/// <list type="table">
/// <item><term><c>GROUP#id</c> / <c>META</c></term><description>The group.</description></item>
/// <item><term><c>GROUP#id</c> / <c>MEMBER#account</c></term><description>A membership. Access is checked here.</description></item>
/// <item><term><c>GROUP#id</c> / <c>SHORTCUT#membership#id</c></term><description>A member's own shortcut. It belongs to one stay in the group.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>GROUP#id</c></term><description>Finds a person's groups. Never proves access.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>OPERATION#id</c></term><description>The result of one request, for its retries.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>FRIEND#other</c></term><description>One side of a friendship. Both sides are written together.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>BLOCK#other</c></term><description>Somebody whom this person blocked.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>SETTINGS</c></term><description>What the person changed from the defaults.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>PROFILE</c></term><description>The person's picture, for everybody who may see the person.</description></item>
/// <item><term><c>INVITATION#id</c> / <c>META</c></term><description>An invitation to the app. Every check starts here.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>SENT#id</c></term><description>Finds the invitations that a person sent.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>RECEIVED#id</c></term><description>Finds the invitations for a person. Never proves that one is.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>PARTNER</c></term><description>Whom this person chose as a partner. It counts only when both chose each other.</description></item>
/// </list>
/// </remarks>
internal static class TableKeys
{
    /// <summary>The partition key's name.</summary>
    public const string Partition = "pk";

    /// <summary>The sort key's name.</summary>
    public const string Sort = "sk";

    /// <summary>The start of every membership's sort key.</summary>
    public const string MemberPrefix = "MEMBER#";

    /// <summary>The start of every group partition, and of the sort key that points to one.</summary>
    public const string GroupPrefix = "GROUP#";

    /// <summary>The start of the sort key of every friendship.</summary>
    public const string FriendPrefix = "FRIEND#";

    /// <summary>The start of the sort key of every block.</summary>
    public const string BlockPrefix = "BLOCK#";

    /// <summary>The start of the sort key that points to an invitation which the person sent.</summary>
    public const string SentPrefix = "SENT#";

    /// <summary>The start of the sort key that points to an invitation for the person.</summary>
    public const string ReceivedPrefix = "RECEIVED#";

    /// <summary>Gets the key of a group.</summary>
    public static Dictionary<string, AttributeValue> Group(Guid groupId) => Key(GroupPartition(groupId), "META");

    /// <summary>Gets the key of a membership.</summary>
    public static Dictionary<string, AttributeValue> Member(Guid groupId, string accountId) =>
        Key(GroupPartition(groupId), MemberPrefix + accountId);

    /// <summary>Gets the key of the item that lists a group under a person.</summary>
    public static Dictionary<string, AttributeValue> AccountGroup(string accountId, Guid groupId) =>
        Key(AccountPartition(accountId), GroupPartition(groupId));

    /// <summary>Gets the key of an operation's receipt. Each account has its own, so nobody can read another's result.</summary>
    public static Dictionary<string, AttributeValue> Receipt(string accountId, Guid operationId) =>
        Key(AccountPartition(accountId), $"OPERATION#{operationId:N}");

    /// <summary>Gets the key of a person's own side of a friendship.</summary>
    public static Dictionary<string, AttributeValue> Friend(string accountId, string otherId) =>
        Key(AccountPartition(accountId), FriendPrefix + otherId);

    /// <summary>Gets the key of a block that a person made.</summary>
    public static Dictionary<string, AttributeValue> Block(string accountId, string blockedId) =>
        Key(AccountPartition(accountId), BlockPrefix + blockedId);

    /// <summary>Gets the key of a person's settings.</summary>
    public static Dictionary<string, AttributeValue> Settings(string accountId) => Key(AccountPartition(accountId), "SETTINGS");

    /// <summary>Gets the key of what others see of a person.</summary>
    public static Dictionary<string, AttributeValue> Profile(string accountId) => Key(AccountPartition(accountId), "PROFILE");

    /// <summary>Gets the key of a person's choice of a partner.</summary>
    public static Dictionary<string, AttributeValue> Partner(string accountId) => Key(AccountPartition(accountId), "PARTNER");

    /// <summary>Gets the key of a shortcut.</summary>
    public static Dictionary<string, AttributeValue> Shortcut(Guid groupId, Guid membershipId, Guid shortcutId) =>
        Key(GroupPartition(groupId), $"{ShortcutPrefix(membershipId)}{shortcutId:N}");

    /// <summary>Gets the start of the sort key of every shortcut that a member saved.</summary>
    public static string ShortcutPrefix(Guid membershipId) => $"SHORTCUT#{membershipId:N}#";

    /// <summary>Gets the key of an invitation.</summary>
    public static Dictionary<string, AttributeValue> Invitation(Guid invitationId) => Key($"INVITATION#{invitationId:N}", "META");

    /// <summary>Gets the key of the item that lists an invitation under its sender.</summary>
    public static Dictionary<string, AttributeValue> Sent(string accountId, Guid invitationId) =>
        Key(AccountPartition(accountId), $"{SentPrefix}{invitationId:N}");

    /// <summary>Gets the key of the item that lists an invitation under its recipient.</summary>
    public static Dictionary<string, AttributeValue> Received(string accountId, Guid invitationId) =>
        Key(AccountPartition(accountId), $"{ReceivedPrefix}{invitationId:N}");

    /// <summary>Gets the partition of a group.</summary>
    public static string GroupPartition(Guid groupId) => $"{GroupPrefix}{groupId:N}";

    /// <summary>Gets the partition of an account.</summary>
    public static string AccountPartition(string accountId) => $"ACCOUNT#{accountId}";

    private static Dictionary<string, AttributeValue> Key(string partition, string sort) =>
        new() { [Partition] = new AttributeValue(partition), [Sort] = new AttributeValue(sort) };
}
