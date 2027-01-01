namespace AllInFavorish.Api.Development;

/// <summary>Says how the local database runs.</summary>
internal sealed class LocalDatabaseOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "LocalDatabase";

    /// <summary>Gets or sets a value indicating whether everything is forgotten when the server stops.</summary>
    public bool InMemory { get; set; }

    /// <summary>Gets or sets the folder that keeps the data, or null for the usual one.</summary>
    public string? DataFolder { get; set; }
}
