using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Storage;

/// <summary>The layout of the table. Every item has a partition key and a sort key.</summary>
/// <remarks>
/// <list type="table">
/// <item><term><c>GROUP#id</c> / <c>META</c></term><description>The group.</description></item>
/// <item><term><c>GROUP#id</c> / <c>MEMBER#account</c></term><description>A membership. Access is checked here.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>GROUP#id</c></term><description>Finds a person's groups. Never proves access.</description></item>
/// <item><term><c>ACCOUNT#account</c> / <c>OPERATION#id</c></term><description>The result of one request, for its retries.</description></item>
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

    /// <summary>Gets the partition of a group.</summary>
    public static string GroupPartition(Guid groupId) => $"{GroupPrefix}{groupId:N}";

    /// <summary>Gets the partition of an account.</summary>
    public static string AccountPartition(string accountId) => $"ACCOUNT#{accountId}";

    private static Dictionary<string, AttributeValue> Key(string partition, string sort) =>
        new() { [Partition] = new AttributeValue(partition), [Sort] = new AttributeValue(sort) };
}
