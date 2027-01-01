using System.Runtime.CompilerServices;

namespace AllInFavorish.Api.Tests;

/// <summary>Keeps the reviewed description of the service equal to what the server does.</summary>
public sealed class OpenApiTests(LocalServer server)
{
    /// <summary>To accept a change, run the tests with AIF_UPDATE_OPENAPI=1 and review the file's diff.</summary>
    [Fact]
    public async Task Description_MatchesTheReviewedFile()
    {
        using var client = server.CreateClient();
        var actual = Normalize(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken));
        var path = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "docs", "openapi.v1.json");
        if (Environment.GetEnvironmentVariable("AIF_UPDATE_OPENAPI") == "1")
        {
            await File.WriteAllTextAsync(path, actual, TestContext.Current.CancellationToken);
        }

        Assert.Equal(Normalize(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)), actual);
    }

    // Git on Windows can check out the source with other line endings, which the descriptions then contain as text.
    private static string Normalize(string text) => text.Replace(@"\r\n", @"\n", StringComparison.Ordinal).ReplaceLineEndings("\n").TrimEnd() + "\n";

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
