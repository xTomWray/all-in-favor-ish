namespace AllInFavorish.Api.Friends;

/// <summary>What came of connecting two people.</summary>
internal abstract record ConnectResult
{
    /// <summary>They are friends now, or they already were.</summary>
    /// <param name="FriendshipId">Their one friendship.</param>
    public sealed record Friends(Guid FriendshipId) : ConnectResult;

    /// <summary>One of them blocked the other. Don't tell either person which.</summary>
    public sealed record Blocked : ConnectResult;
}
