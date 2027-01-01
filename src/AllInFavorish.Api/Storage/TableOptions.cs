namespace AllInFavorish.Api.Storage;

/// <summary>Names the DynamoDB table that holds all shared state.</summary>
internal sealed class TableOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Table";

    /// <summary>Gets or sets the table's name.</summary>
    public string Name { get; set; } = "all-in-favorish";
}
