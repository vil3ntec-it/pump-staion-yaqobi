namespace PumpYaqobi.Application.Services;

/// <summary>یک ورودِ تیل برای قیمتِ کشیدن — کدام خرید، کِی، چند لیتر، فیِ لیترِ خرید.</summary>
public readonly record struct DrawIn(int DateKey, long PurchaseId, decimal Liters, decimal PerLiter);

/// <summary>
/// ══ فیِ خریدِ «همان خریدی که الان کشیده می‌شود» (۱۴۰۵/۰۷/۲۲) ══
/// خواستهٔ صاحب ریپو: «از همون خریدی که کشیده می‌شه، پطرول و دیزل جدا.» خریدها به ترتیبِ آمدن
/// (روز، بعد شناسه) پشتِ هم‌اند و فروش از قدیمی‌ترین کم می‌شود؛ خریدی که هنوز از آن تیل مانده
/// همان است که کشیده می‌شود و فیِ او فیِ خریدِ امروز است.
/// ⛔ خریدِ بی‌قیمت (فیِ صفر) هیچ‌وقت فی نمی‌شود — خریدِ قیمت‌دارِ بعدی، وگرنه پیشین.
/// همه تمام شده ⇒ تازه‌ترین خریدِ قیمت‌دار. هیچ خریدِ قیمت‌داری ⇒ ‎null‎ (عددِ پیشین می‌ماند).
/// </summary>
public static class DrawPriceService
{
    public static decimal? Current(IEnumerable<DrawIn> ins, decimal consumed)
    {
        return FromOldest(ins.OrderBy(i => i.DateKey).ThenBy(i => i.PurchaseId), consumed);
    }

    // Input must already be ordered by DateKey, then PurchaseId. Keep only
    // the fallback price from fully consumed purchases. A zero-priced lot
    // still consumes its liters before the next priced lot can be selected.
    public static decimal? FromOldest(IEnumerable<DrawIn> purchases, decimal consumed)
    {
        var left = Math.Max(0m, consumed);
        decimal? fallback = null;
        foreach (var p in purchases)
        {
            if (p.Liters <= 0m) continue;
            if (left >= p.Liters)
            {
                left -= p.Liters;
                if (p.PerLiter > 0m) fallback = p.PerLiter;
                continue;
            }
            if (p.PerLiter > 0m) return p.PerLiter;
            left = 0m;
        }
        return fallback;
    }
}
