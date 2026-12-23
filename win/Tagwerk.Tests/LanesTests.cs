using Tagwerk.Core;

namespace Tagwerk.Tests;

public class LanesTests
{
    record E(string N, DateTime S, DateTime E2, bool All = false, bool Ghost = false);
    static readonly DateTime[] Week = Enumerable.Range(0, 7).Select(i => new DateTime(2026, 12, 21).AddDays(i)).ToArray();
    static List<Bar<E>> L(params E[] items) => Lanes.Layout(items, Week, e => e.S, e => e.E2, e => e.All, e => e.Ghost);

    [Fact]
    public void MehrtaegigerStreifenUndKeineUeberlappung()
    {
        var bars = L(
            new E("kurz", new(2026, 12, 22, 9, 0, 0), new(2026, 12, 22, 10, 0, 0)),
            new E("lang", new(2026, 12, 22), new(2026, 12, 25), All: true));
        var lang = bars.Single(b => b.Item.N == "lang");
        Assert.Equal((1, 3, 0), (lang.Col, lang.Span, lang.Lane));
        Assert.Equal(1, bars.Single(b => b.Item.N == "kurz").Lane);
    }

    [Fact]
    public void UeberZeilenrandHinaus()
    {
        var b = Assert.Single(L(new E("x", new(2026, 12, 19), new(2027, 1, 2), All: true)));
        Assert.True(b.ContL && b.ContR);
        Assert.Equal((0, 7), (b.Col, b.Span));
    }

    [Fact]
    public void EndeExklusiv()
    {
        var b = Assert.Single(L(new E("x", new(2026, 12, 21, 23, 0, 0), new(2026, 12, 22))));
        Assert.Equal(1, b.Span);
    }

    [Fact]
    public void GhostBekommtErsteSpur()
    {
        var bars = L(new E("a", new(2026, 12, 23), new(2026, 12, 24), All: true), new E("g", new(2026, 12, 23, 8, 0, 0), new(2026, 12, 23, 9, 0, 0), Ghost: true));
        Assert.Equal(0, bars.Single(b => b.Item.Ghost).Lane);
    }

    [Fact]
    public void MonatsrasterBeginntMontags()
    {
        var g = Dates.MonthGrid(new DateTime(2026, 12, 15));
        Assert.Equal(42, g.Length);
        Assert.Equal(new DateTime(2026, 11, 30), g[0]);
        Assert.Equal(DayOfWeek.Monday, g[0].DayOfWeek);
        Assert.Equal(53, Dates.IsoWeek(new DateTime(2026, 12, 31)));
    }
}
