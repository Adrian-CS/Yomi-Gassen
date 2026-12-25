using System.Collections;
using System.Globalization;
using System.Resources;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;
using YomiGassen.Core.Words;

namespace YomiGassen.Client.Tests;

public class TextsTests
{
    private static readonly ResourceManager Resources = new(typeof(Texts));

    private static Dictionary<string, string> Load(string culture) =>
        Resources.GetResourceSet(CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);

    [Theory]
    [InlineData("en")]
    [InlineData("ja")]
    public void Every_language_has_the_same_texts(string culture)
    {
        var spanish = Load("");
        var other = Load(culture);
        Assert.Equal(spanish.Keys.Order(), other.Keys.Order());
        Assert.All(spanish, text => Assert.Equal(text.Value.Count(c => c == '{'), other[text.Key].Count(c => c == '{')));
    }

    [Fact]
    public void Every_error_difficulty_and_category_has_a_text()
    {
        var keys = Enum.GetValues<RoomError>().Where(e => e != RoomError.None).Select(e => $"Error_{e}")
            .Concat(Enum.GetValues<BotDifficulty>().Select(d => $"Bot_{d}"))
            .Concat(WordCategories.All.Select(c => $"Category_{c}"));
        Assert.Empty(keys.Except(Load("").Keys));
    }

    [Theory]
    [InlineData("ja", "es-ES", "ja")]
    [InlineData(null, "es-MX", "es")]
    [InlineData("xx", "ja-JP", "ja")]
    [InlineData(null, "fr-FR", "en")]
    public void Picks_the_saved_language_then_the_browser_one(string? stored, string browser, string expected) =>
        Assert.Equal(expected, Languages.Resolve(stored, CultureInfo.GetCultureInfo(browser)).Name);
}
