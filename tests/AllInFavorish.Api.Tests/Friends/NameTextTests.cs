using AllInFavorish.Api.Friends;

namespace AllInFavorish.Api.Tests.Friends;

/// <summary>What searching and sorting ignore in a name.</summary>
public sealed class NameTextTests
{
    [Theory]
    [InlineData("Morgan (Dash)", "MORGAN DASH")]
    [InlineData("  Zoë   O'Neil ", "ZOE ONEIL")]
    [InlineData("山田 太郎", "山田 太郎")]
    [InlineData("🎲!", "")]
    public void Simplify_KeepsOnlyLettersDigitsAndSingleSpaces(string name, string expected) =>
        Assert.Equal(expected, NameText.Simplify(name));

    [Fact]
    public void Sort_IgnoresCaseAccentsAndPunctuation() =>
        Assert.Equal(
            ["(Ann)", "ben", "Émile", "Zed"],
            NameText.Sort(["Zed", "Émile", "ben", "(Ann)"], name => name, _ => Guid.Empty));
}
