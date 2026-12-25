using YomiGassen.Core.Answers;

namespace YomiGassen.Core.Tests;

public class RomajiConverterTests
{
    [Theory]
    [InlineData("shirouto", "しろうと")]
    [InlineData("sirouto", "しろうと")]
    [InlineData("chotto", "ちょっと")]
    [InlineData("tyotto", "ちょっと")]
    [InlineData("matcha", "まっちゃ")]
    [InlineData("tsuduku", "つづく")]
    [InlineData("jisho", "じしょ")]
    [InlineData("zisyo", "じしょ")]
    [InlineData("fujisan", "ふじさん")]
    [InlineData("huzisan", "ふじさん")]
    [InlineData("bi-dama", "びーだま")]
    [InlineData("SHINBUN", "しんぶん")]
    public void Converts_hepburn_and_kunrei(string romaji, string expected) =>
        Assert.Equal(expected, RomajiConverter.ToHiragana(romaji));

    [Theory]
    [InlineData("hon", "ほん")]
    [InlineData("honn", "ほん")]
    [InlineData("konna", "こんな")]
    [InlineData("konnna", "こんな")]
    [InlineData("kana", "かな")]
    [InlineData("kin'en", "きんえん")]
    [InlineData("kinen", "きねん")]
    [InlineData("hon'ya", "ほんや")]
    [InlineData("konnyaku", "こんにゃく")]
    [InlineData("hannda", "はんだ")]
    public void Resolves_syllabic_n(string romaji, string expected) =>
        Assert.Equal(expected, RomajiConverter.ToHiragana(romaji));

    [Theory]
    [InlineData("hon", "ほn")]
    [InlineData("honn", "ほん")]
    [InlineData("kak", "かk")]
    [InlineData("kakk", "かっk")]
    public void Keeps_pending_letters_while_typing(string romaji, string expected) =>
        Assert.Equal(expected, RomajiConverter.ToHiragana(romaji, isFinal: false));

    [Fact]
    public void Leaves_kana_and_unknown_text_untouched() =>
        Assert.Equal("しろうと?漢q", RomajiConverter.ToHiragana("しろうと?漢q"));
}
