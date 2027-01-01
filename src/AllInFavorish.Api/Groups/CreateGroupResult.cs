using AllInFavorish.Contracts.Groups;

namespace AllInFavorish.Api.Groups;

/// <summary>What became of a request to create a group.</summary>
internal abstract record CreateGroupResult
{
    private CreateGroupResult()
    {
    }

    /// <summary>The group exists and the caller belongs to it, from this attempt or an earlier one.</summary>
    /// <param name="Group">The group as it is now.</param>
    public sealed record Created(GroupDetails Group) : CreateGroupResult;

    /// <summary>The same operation identifier was used for another name. Nothing was changed.</summary>
    public sealed record OperationReused : CreateGroupResult;

    /// <summary>An earlier attempt made the group, and the caller has left it since.</summary>
    public sealed record NoLongerMember : CreateGroupResult;
}
