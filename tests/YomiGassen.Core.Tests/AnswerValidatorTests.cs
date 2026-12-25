using FsCheck.Xunit;
using YomiGassen.Core.Answers;
using YomiGassen.Core.Words;

namespace YomiGassen.Core.Tests;

public class AnswerValidatorTests
{
    [Theory]
    [InlineData("しろうと")]
    [InlineData("シロウト")]
    [InlineData("ｼﾛｳﾄ")]
    [InlineData(" shirouto ")]
    [InlineData("ｓｈｉｒｏｕｔｏ")]
    [InlineData("しろ　うと")]
    public void Accepts_every_way_of_writing_the_reading(string answer) =>
        Assert.True(AnswerValidator.IsCorrect(TestData.Amateur, answer));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("しろう")]
    [InlineData("素人")]
    [InlineData("くろうと")]
    public void Rejects_anything_else(string? answer) =>
        Assert.False(AnswerValidator.IsCorrect(TestData.Amateur, answer));

    [Fact]
    public void Accepts_any_registered_reading()
    {
        var market = new Word(1, "市場", ["しじょう", "いちば"], null, 1);
        Assert.True(AnswerValidator.IsCorrect(market, "ichiba"));
        Assert.True(AnswerValidator.IsCorrect(market, "shijou"));
    }

    [Fact]
    public void Tells_du_from_zu_unless_both_are_registered()
    {
        Assert.False(AnswerValidator.IsCorrect(new(1, "続く", ["つづく"], null, 1), "つずく"));
        Assert.True(AnswerValidator.IsCorrect(new(1, "続く", ["つづく", "つずく"], null, 1), "つずく"));
    }

    [Fact]
    public void Handles_katakana_readings() =>
        Assert.True(AnswerValidator.IsCorrect(new(1, "ビー玉", ["ビーだま"], null, 1), "bi-dama"));

    [Fact]
    public void Rejects_oversized_answers() =>
        Assert.False(AnswerValidator.IsCorrect(TestData.Amateur, "しろうと" + new string(' ', 100)));

    [Property(MaxTest = 2000)]
    public void Never_throws(string? answer) => AnswerValidator.IsCorrect(TestData.Amateur, answer);

    [Fact]
    public void Survives_broken_unicode() =>
        Assert.False(AnswerValidator.IsCorrect(TestData.Amateur, "\uD800しろうと\uDC00"));
}
