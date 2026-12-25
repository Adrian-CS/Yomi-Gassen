using Microsoft.EntityFrameworkCore;
using YomiGassen.Importer;
using YomiGassen.Infrastructure;

namespace YomiGassen.Integration.Tests;

public class WordSelectorTests
{
    private static readonly Dictionary<string, WordRow> Words = Fixtures.SelectWords().ToDictionary(w => w.Surface);

    [Fact]
    public void Keeps_only_playable_words() =>
        Assert.Equal(["上手", "市場", "素人", "薔薇"], Words.Keys.Order(StringComparer.Ordinal));

    [Fact]
    public void Drops_obsolete_readings() => Assert.Equal(["しろうと"], Words["素人"].Readings);

    [Fact]
    public void Merges_readings_of_homographs() => Assert.Equal(["しじょう", "いちば"], Words["市場"].Readings);

    [Fact]
    public void Respects_readings_restricted_to_another_spelling() =>
        Assert.Equal(["じょうず"], Words["上手"].Readings);

    [Fact]
    public void Levels_combine_grade_and_frequency()
    {
        Assert.Equal<(int, int?)>((3, 9), (Words["素人"].Level, Words["素人"].Frequency));
        Assert.Equal<(int, int?)>((6, null), (Words["薔薇"].Level, Words["薔薇"].Frequency));
    }

    [Fact]
    public void Joins_the_glosses_of_the_first_sense() => Assert.Equal("amateur; layman", Words["素人"].MeaningEn);

    [Fact]
    public void Sample_round_trips()
    {
        var path = Path.GetTempFileName();
        WordSample.Save(path, Words.Values);
        var loaded = WordSample.Load(path).Select(w => (w.Id, w.Surface, string.Join(",", w.Readings), w.MeaningEn, w.Level, w.Frequency));
        File.Delete(path);
        Assert.Equal(Words.Values.Select(w => (w.Id, w.Surface, string.Join(",", w.Readings), w.MeaningEn, w.Level, w.Frequency)).Order(), loaded.Order());
    }

    [Fact]
    public void Embedded_exclusion_list_loads() => Assert.Contains("自殺", ExclusionList.Load());
}

public class NameSelectorTests
{
    private static readonly Dictionary<string, int> Grades = new() { ["山"] = 1, ["田"] = 1, ["中"] = 1, ["新"] = 2, ["宿"] = 3, ["谷"] = 2, ["渋"] = 8 };
    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();
    private int _id = 5_000_000;

    private NameEntry Name(string kanji, string type, params string[] readings) => new(
        _id++, [kanji], [.. readings.Select(r => new ReadingForm(r, Nothing, Nothing, Nothing, false))], new HashSet<string> { type }, null);

    private static IReadOnlyList<WordRow> Select(params NameEntry[] names) =>
        new NameSelector(new KanjiText(Grades), new HashSet<string> { "中田" }).Select(names);

    [Fact]
    public void Stations_lose_their_suffix_and_merge_namesakes()
    {
        var station = Assert.Single(Select(
            Name("渋谷駅", "station", "しぶやえき"), Name("渋谷駅", "station", "しぶたにえき"), Name("駅", "station", "えき")));
        Assert.Equal(("渋谷", "station", 5), (station.Surface, station.Category, station.Level));
        Assert.Equal(["しぶや", "しぶたに"], station.Readings);
    }

    [Fact]
    public void Surnames_need_known_bearers_and_put_their_reading_first()
    {
        var words = Select(
            Name("新谷", "surname", "あらたに"), Name("新谷", "surname", "しんたに"), Name("山田", "surname", "やまだ"),
            Name("山", "surname", "やま"), Name("中田", "surname", "なかた"),
            Name("新谷中", "person", "しんたにあたる"), Name("新谷山", "person", "しんたにたかし"), Name("新谷宿", "person", "あらたにやどる"),
            Name("山田宿", "person", "やまだやどる"), Name("山田中", "person", "やまだあたる"),
            Name("中田山", "person", "なかたたかし"), Name("中田中", "person", "なかたあたる"), Name("中田宿", "person", "なかたやどる"));
        var surname = Assert.Single(words);
        Assert.Equal(("新谷", "surname"), (surname.Surface, surname.Category));
        Assert.Equal(["しんたに", "あらたに"], surname.Readings);
    }

    [Fact]
    public void Places_are_left_out() => Assert.Empty(Select(Name("新宿", "place", "しんじゅく")));
}

public class WordImportTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Import_is_repeatable_and_follows_changes()
    {
        var connection = postgres.ConnectionString("importer");
        var words = Fixtures.SelectWords();

        Assert.False(await WordImportStore.HasWordsAsync(connection, "general"));
        Assert.Equal(new ImportResult(4, 0, 0, 0), await WordImportStore.SyncAsync(connection, "general", words));
        Assert.True(await WordImportStore.HasWordsAsync(connection, "general"));
        Assert.Equal(new ImportResult(0, 0, 0, 4), await WordImportStore.SyncAsync(connection, "general", words));

        await using var db = YomiDbContext.Create(connection);
        await db.Words.Where(w => w.Surface == "素人")
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.ExampleJa, "素人です。"));
        db.Words.Add(new WordRow { Id = 9_000_001, Surface = "山田", Readings = ["やまだ"], Category = "surname", Level = 1 });
        await db.SaveChangesAsync();

        var changed = words.Where(w => w.Surface != "薔薇").ToList();
        changed.Single(w => w.Surface == "素人").MeaningEn = "amateur";
        Assert.Equal(new ImportResult(0, 1, 1, 2), await WordImportStore.SyncAsync(connection, "general", changed));

        db.ChangeTracker.Clear();
        var stored = await db.Words.ToDictionaryAsync(w => w.Surface);
        Assert.Equal(["上手", "山田", "市場", "素人"], stored.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("amateur", "素人です。"), (stored["素人"].MeaningEn, stored["素人"].ExampleJa));
        Assert.Equal(["しじょう", "いちば"], stored["市場"].Readings);

        await Assert.ThrowsAsync<InvalidOperationException>(() => WordImportStore.SyncAsync(connection, "general", []));
        Assert.Equal(4, await db.Words.CountAsync());
    }
}

internal static class Fixtures
{
    public static IReadOnlyList<WordRow> SelectWords()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var selector = new WordSelector(
            new KanjiText(DictionaryReader.ReadKanjiGrades(Path.Combine(folder, "kanjidic.xml"))),
            ExclusionList.Parse("自殺 # comentario\n\n"));
        return selector.Select(DictionaryReader.ReadJmdict(Path.Combine(folder, "jmdict.xml")));
    }
}
