namespace AllInFavorish.Contracts.Groups;

/// <summary>Asks for a new private group that the signed-in person owns.</summary>
/// <param name="OperationId">
/// Chosen by the phone once per intended group, and sent again with every retry. A retry returns the group that the first
/// attempt made.
/// </param>
/// <param name="Name">The name, up to 50 characters. Spaces around it are removed.</param>
public sealed record CreateGroupRequest(Guid OperationId, string Name)
{
    /// <summary>The longest name that the service accepts, in characters.</summary>
    public const int MaxNameLength = 50;
}
