using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using YomiGassen.Client.Components;
using YomiGassen.Contracts;

namespace YomiGassen.Client.Tests;

public class RankingViewsTests : BunitContext
{
    public RankingViewsTests()
    {
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData(12, "+12")]
    [InlineData(-7, "−7")]
    [InlineData(0, "±0")]
    public void Changes_always_show_their_sign(int change, string expected) => Assert.Equal(expected, Signed.Format(change));

    [Fact]
    public void The_chart_stays_inside_its_axis_and_shows_the_match_under_the_pointer()
    {
        // Una cultura con coma decimal no debe estropear las coordenadas.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-ES");
        RatingPoint[] points = [new(0, 803, 3), new(1000, 1261, 458), new(2000, 1172, -89), new(3000, 1201, 29)];
        var chart = Render<RatingChart>(p => p.Add(c => c.Points, points));

        var line = chart.Find("polyline").GetAttribute("points")!.Split(' ')
            .Select(p => p.Split(',').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray()).ToList();
        Assert.Equal([0, 33.33, 66.67, 100], line.Select(p => p[0]));
        Assert.All(line, p => Assert.InRange(p[1], 0, 100));
        Assert.Equal(["800", "1000", "1200", "1400"], chart.FindAll(".tick").Select(t => t.TextContent));

        Assert.Empty(chart.FindAll(".tip"));
        chart.FindAll("rect")[2].PointerEnter();
        Assert.Contains("1172", chart.Find(".tip").TextContent);
        Assert.Contains("−89", chart.Find(".tip").TextContent);
    }

    [Fact]
    public void A_flat_history_still_has_an_axis()
    {
        var chart = Render<RatingChart>(p => p.Add(c => c.Points, [new(0, 900, 0), new(1, 900, 0)]));
        Assert.Equal(["900", "910"], chart.FindAll(".tick").Select(t => t.TextContent));
    }
}
