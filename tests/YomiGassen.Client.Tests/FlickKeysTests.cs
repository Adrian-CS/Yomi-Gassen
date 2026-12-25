using YomiGassen.Client.Input;

namespace YomiGassen.Client.Tests;

public class FlickKeysTests
{
    [Theory]
    [InlineData(0, 0, FlickDirection.Tap)]
    [InlineData(10, -10, FlickDirection.Tap)]
    [InlineData(-30, 5, FlickDirection.Left)]
    [InlineData(30, 30, FlickDirection.Right)]
    [InlineData(5, -30, FlickDirection.Up)]
    [InlineData(5, 30, FlickDirection.Down)]
    public void Classifies_gestures(double dx, double dy, FlickDirection expected) =>
        Assert.Equal(expected, FlickKeys.Classify(dx, dy));

    [Theory]
    [InlineData("つ", "っ")]
    [InlineData("っ", "づ")]
    [InlineData("づ", "つ")]
    [InlineData("しは", "しば")]
    [InlineData("ぱ", "は")]
    [InlineData("ん", "ん")]
    [InlineData("", "")]
    public void Modifier_cycles_the_last_kana(string text, string expected) =>
        Assert.Equal(expected, FlickKeys.ApplyModifier(text));

    [Fact]
    public void Every_hiragana_can_be_typed()
    {
        var reachable = FlickKeys.Rows.SelectMany(row => row)
            .Where(key => key != FlickKeys.Modifier)
            .SelectMany(key => Enum.GetValues<FlickDirection>().Select(d => FlickKeys.KanaFor(key, d)))
            .OfType<char>()
            .ToHashSet();
        foreach (var kana in reachable.ToList())
        {
            var next = FlickKeys.ApplyModifier(kana.ToString());
            reachable.Add(next[0]);
            reachable.Add(FlickKeys.ApplyModifier(next)[0]);
        }

        var needed = Enumerable.Range('ぁ', 'ゔ' - 'ぁ' + 1).Select(c => (char)c).Except("ゐゑ").Append('ー');
        Assert.Empty(needed.Except(reachable));
    }
}
