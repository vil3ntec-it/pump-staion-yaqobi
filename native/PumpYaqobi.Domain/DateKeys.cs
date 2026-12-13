namespace PumpYaqobi.Domain;

/// <summary>
/// ══ شورا، ج۶ — تاریخ یک شکلِ کانونی ═════════════════════════════════════════
///
/// هر ردیف سه ستونِ تاریخ دارد: <c>DateShamsi</c> (همان متنی که کاربر نوشت)،
/// <c>DateKey</c> (‎14050720‎) و گاهی <c>MonthKey</c> (‎1405/07‎). تا امروز آن دو
/// کلید در سی‌وچند جای کد، هر کدام جدا، از متن ساخته می‌شدند — و هر راهی که
/// فراموش می‌کرد، ردیفی با کلیدِ کهنه یا صفر می‌گذاشت که در ماهِ خودش دیده
/// نمی‌شد.
///
/// ⛔ <b>این‌جا تنها قاعدهٔ «متن ⇒ کلید» است.</b> <c>PumpDbContext</c> با هر
/// ذخیره کلیدها را از متنِ همان ردیف می‌سازد (<c>DateKey</c> منبعِ حقیقتِ
/// مرتب‌سازی و ماه، <c>MonthKey</c> مشتقِ آن) و <c>Shamsi.Key</c>/<c>MonthKey</c>
/// همین را صدا می‌زنند. متنِ کاربر هرگز عوض نمی‌شود.
/// </summary>
public static class DateKeys
{
    /// <summary>«1404/06/15» (یا با رقمِ فارسی/عربی، «-» یا «.») ⇒ ‎14040615‎؛ خراب ⇒ ‎0‎.</summary>
    public static int Key(string? shamsi)
    {
        if (string.IsNullOrEmpty(shamsi)) return 0;
        ReadOnlySpan<char> text = shamsi.AsSpan().Trim();
        if (text.IndexOfAnyInRange('۰', '۹') >= 0 || text.IndexOfAnyInRange('٠', '٩') >= 0)
        {
            var chars = text.ToArray();
            for (var i = 0; i < chars.Length; i++)
            {
                var ch = chars[i];
                if (ch is >= '۰' and <= '۹') chars[i] = (char)('0' + ch - '۰');
                else if (ch is >= '٠' and <= '٩') chars[i] = (char)('0' + ch - '٠');
            }
            text = chars;
        }
        Span<Range> parts = stackalloc Range[4];
        if (text.SplitAny(parts, "/-.") < 3 ||
            !int.TryParse(text[parts[0]], out var y) ||
            !int.TryParse(text[parts[1]], out var m) ||
            !int.TryParse(text[parts[2]], out var d)) return 0;
        if (y is < 1000 or > 9999 || m is < 1 or > 12 || d is < 1 or > 31) return 0;
        return y * 10000 + m * 100 + d;
    }

    /// <summary>‎14040615‎ ⇒ «1404/06»؛ صفر ⇒ «».</summary>
    public static string Month(int key) =>
        key == 0 ? "" : $"{key / 10000:0000}/{key / 100 % 100:00}";
}
