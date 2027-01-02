using AllInFavorish.Core.People;

namespace AllInFavorish.Tests.People;

public sealed class PersonPictureTests
{
    [Theory]
    [InlineData("Taylor North", "TN")]
    [InlineData("Morgan (Dash)", "MD")]
    [InlineData("ana maria de souza", "AS")]
    [InlineData("Shaun O'Neil", "SO")]
    [InlineData("Kim", "K")]
    [InlineData("李 小龙", "李小")]
    [InlineData("🎉", "")]
    [InlineData("", "")]
    public void Initials_AreTheFirstLettersOfTheFirstAndLastWord(string name, string expected) =>
        Assert.Equal(expected, PersonPicture.Initials(name));

    [Fact]
    public void Initials_KeepAnAccentThatIsACharacterOfItsOwn() => Assert.Equal("E\u0301N", PersonPicture.Initials("e\u0301mile Noir"));

    [Theory]
    [InlineData("face_07", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("../face", false)]
    [InlineData("Face", false)]
    [InlineData("face.png", false)]
    [InlineData("face_07\n", false)]
    public void Name_CannotBeAPath(string? name, bool expected) => Assert.Equal(expected, PersonPicture.IsName(name));

    [Fact]
    public void Color_StaysTheSameAndIsInRange()
    {
        Assert.Equal(PersonPicture.ColorOf("Taylor North", 6), PersonPicture.ColorOf("Taylor North", 6));
        Assert.All(["", "Kim", "A much longer name than most people have"], name => Assert.InRange(PersonPicture.ColorOf(name, 6), 0, 5));
    }
}
