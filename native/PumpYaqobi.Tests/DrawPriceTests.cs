using PumpYaqobi.Application.Services;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>فیِ خرید = همان خریدی که الان از مخزن کشیده می‌شود (۱۴۰۵/۰۷/۲۲).</summary>
public class DrawPriceTests
{
    [Fact]
    public void Ordered_price_matches_original_rule_including_ties_missing_prices_and_fractions()
    {
        var rng = new Random(1823);
        for (var i = 0; i < 240; i++)
        {
            var purchases = Enumerable.Range(1, rng.Next(1, 51))
                .Select(id => new DrawIn(14050101 + rng.Next(4), id, rng.Next(-1, 21) / 8m, rng.Next(-2, 7) / 4m))
                .OrderBy(x => x.DateKey).ThenBy(x => x.PurchaseId).ToArray();
            var valid = purchases.Where(x => x.Liters > 0m).ToArray();
            var total = valid.Sum(x => x.Liters);
            foreach (var consumed in new[] { -2m, 0m, total, total + .001m, total / 2, total - .001m })
            {
                var left = Math.Max(0m, consumed);
                int at = 0;
                while (at < valid.Length && left >= valid[at].Liters) left -= valid[at++].Liters;
                decimal? expected = valid.Skip(at).Concat(valid.Take(at).Reverse())
                    .Where(p => p.PerLiter > 0m).Select(p => (decimal?)p.PerLiter).FirstOrDefault();
                Assert.Equal(expected, DrawPriceService.FromOldest(purchases, consumed));
                Assert.Equal(expected, DrawPriceService.Current(purchases.Reverse(), consumed));
            }
        }
    }

    [Fact]
    public void Stops_reading_after_the_first_usable_price()
    {
        static IEnumerable<DrawIn> Lots()
        {
            yield return new DrawIn(1, 1, 1.125m, 21.25m);
            yield return new DrawIn(1, 2, .001m, 27.125m);
            throw new InvalidOperationException("Read past the selected lot");
        }
        Assert.Equal(27.125m, DrawPriceService.FromOldest(Lots(), 1.125m));
    }

    private static readonly DrawIn[] Three =
    {
        new(14050701, 1, 1000m, 50m),
        new(14050705, 2, 1000m, 60m),
        new(14050710, 3, 1000m, 70m),
    };

    [Theory]
    [InlineData(0, 50)]        // هنوز از اولی
    [InlineData(999, 50)]
    [InlineData(1000, 60)]     // اولی تمام شد ⇒ دومی
    [InlineData(2500, 70)]
    [InlineData(5000, 70)]     // همه تمام ⇒ تازه‌ترین
    public void Az_HamanKharidiKeKashideMishavad(decimal consumed, decimal expected) =>
        Assert.Equal(expected, DrawPriceService.Current(Three, consumed));

    [Fact]
    public void TartibBaTarikhAst_NaBaJayeFehrest() =>
        Assert.Equal(50m, DrawPriceService.Current(Three.Reverse(), 10m));

    [Fact]
    public void KharideBiGheymat_FiNemishavad()
    {
        var ins = new[] { new DrawIn(1, 1, 1000m, 0m), new DrawIn(2, 2, 1000m, 65m) };
        Assert.Equal(65m, DrawPriceService.Current(ins, 0m));
        Assert.Null(DrawPriceService.Current(new[] { new DrawIn(1, 1, 100m, 0m) }, 0m));
    }
}
