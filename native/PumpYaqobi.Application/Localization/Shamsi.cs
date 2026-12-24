using System.Text.RegularExpressions;
using System.Globalization;
using System.Text;
using PumpYaqobi.Domain;

namespace PumpYaqobi.Application.Localization;

/// <summary>
/// ══ تاریخ و عددِ فارسی ═════════════════════════════════════════════════════
/// همان قالبی که کاربر سال‌ها با آن کار کرده: <c>1404/06/15</c>.
///
/// ⚠️ مرتب‌سازی و فیلتر روی <see cref="Key"/>ِ عددی انجام می‌شود، نه روی رشته —
/// چون مقایسهٔ رشته‌ای «1404/6/9» را بعد از «1404/06/10» می‌گذارد. این باگ در
/// نسخهٔ HTML بود و اینجا با کلیدِ عددی از ریشه بسته شده است.
/// </summary>
public static class Shamsi
{
    private static readonly PersianCalendar Cal = new();

    [ThreadStatic] private static (DateTime Day, int Key) _lastDay;
    [ThreadStatic] private static (int Key, DateTime? Date)[]? _convertedDates;

    public static string Of(DateTime d)
    {
        var key = Key(d);
        return $"{key / 10000:0000}/{key / 100 % 100:00}/{key % 100:00}";
    }

    public static string Today() => Of(AppClock.Now);

    public static string MonthOf(DateTime d) => PumpYaqobi.Domain.DateKeys.Month(Key(d));

    public static string ThisMonth() => MonthOf(AppClock.Now);

    /// <summary>
    /// تاریخِ ردیفِ تازه در ماهی که کاربر جلوی چشم دارد (۱۴۰۵/۰۷/۱۸): ماهِ جاری ⇒
    /// امروز؛ ماهِ دیگر ⇒ همان روزِ امروز در آن ماه (روزِ ۳۱ در ماهِ ۳۰روزه ⇒ ۳۰).
    /// کلیدِ خراب ⇒ امروز. گزارشِ صاحب ریپو: «توی ماه‌های قبل نمی‌شه جدول اضافه
    /// کرد… می‌ره همون ماهی که فعلاً داخلش بودم» — ردیف با تاریخِ امروز ساخته
    /// می‌شد و به ماهِ جاری می‌پرید.
    /// </summary>
    public static string DateInMonth(string? monthKey)
    {
        var today = Today();
        var m = Regex.Match(ToEnDigits(monthKey ?? ""), @"^(\d{4})/(\d{1,2})$");
        if (!m.Success) return today;
        var y = int.Parse(m.Groups[1].Value);
        var mo = int.Parse(m.Groups[2].Value);
        if (y < 1 || mo is < 1 or > 12) return today;
        if ($"{y:0000}/{mo:00}" == ThisMonth()) return today;
        int days;
        try { days = Cal.GetDaysInMonth(y, mo); } catch { return today; }
        var d = Math.Min(Cal.GetDayOfMonth(AppClock.Now), days);
        return $"{y:0000}/{mo:00}/{d:00}";
    }

    /// <summary>
    /// تاریخِ ردیفِ تازه در ماهِ **گذشته** = روزِ بعد از آخرین ردیفِ همان ماه (۱۴۰۵/۰۷/۱۸، دوم).
    /// گزارشِ صاحب ریپو: «ادامهٔ تاریخِ همون ماه باشه — ۶/۱۰ اگه بود از ۶/۱۱ شروع بشه»؛
    /// پیش از این همان روزِ امروز در آن ماه بود (۷/۸ ⇐ ۶/۰۸) و وسطِ جدول می‌نشست.
    /// ماهِ بی‌ردیف ⇒ روزِ اول؛ آخرین روزِ ماه پر است ⇒ همان روزِ آخر (از ماه بیرون نمی‌رود).
    /// ماهِ جاری و کلیدِ خراب همان رفتارِ ‎DateInMonth‎ (امروز).
    /// </summary>
    public static string NextInMonth(string? monthKey, IEnumerable<string?> dates)
    {
        var baseDate = DateInMonth(monthKey);
        var mk = MonthKey(baseDate);
        if (baseDate == Today() || mk != MonthKey(ToEnDigits(monthKey ?? "") + "/01")) return baseDate;
        var y = int.Parse(mk[..4]);
        var mo = int.Parse(mk[5..]);
        int days;
        try { days = Cal.GetDaysInMonth(y, mo); } catch { return baseDate; }
        var last = 0;
        foreach (var d in dates)
        {
            var k = Key(d);
            if (k != 0 && $"{k / 10000:0000}/{k / 100 % 100:00}" == mk) last = Math.Max(last, k % 100);
        }
        var day = last == 0 ? 1 : Math.Min(last + 1, days);
        return $"{y:0000}/{mo:00}/{day:00}";
    }

    /// <summary>ارقامِ فارسی/عربی را به لاتین برمی‌گرداند تا تجزیه شکست نخورد.</summary>
    public static string ToEnDigits(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.AsSpan().IndexOfAnyInRange('۰', '۹') < 0 &&
            s.AsSpan().IndexOfAnyInRange('٠', '٩') < 0) return s;
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (ch >= '۰' && ch <= '۹') sb.Append((char)('0' + (ch - '۰')));      // فارسی
            else if (ch >= '٠' && ch <= '٩') sb.Append((char)('0' + (ch - '٠'))); // عربی
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>
    /// «1404/06/15» → همان روز در تقویمِ میلادی. رشتهٔ خراب یا روزی که در آن
    /// ماهِ شمسی وجود ندارد (۳۱ حوت) ‎null‎ می‌دهد.
    ///
    /// ⚠️ فقط جایی به کار می‌رود که «چند روز/ماه/سال گذشته» لازم باشد؛ برای
    /// مرتب‌سازی همان <see cref="Key(string)"/> کافی است و ارزان‌تر.
    /// </summary>
    public static DateTime? ToDate(string? shamsi)
    {
        var k = Key(shamsi);
        if (k == 0) return null;
        int y = k / 10000, m = k / 100 % 100, d = k % 100;
        // Calendrical conversion is expensive in reports that repeat the same dates.
        var dates = _convertedDates ??= new (int, DateTime?)[128];
        ref var slot = ref dates[k % dates.Length];
        if (slot.Key == k) return slot.Date;
        DateTime? date;
        try { date = Cal.ToDateTime(y, m, d, 0, 0, 0, 0); }
        catch { date = null; }
        slot = (k, date);
        return date;
    }

    /// <summary>«1404/06/15» → 14040615. رشتهٔ ناقص یا خراب → صفر.</summary>
    public static int Key(string? shamsi) => PumpYaqobi.Domain.DateKeys.Key(shamsi);   //  ⛔ شورا ج۶: یک قاعده

    /// <summary>
    /// ⛔ شورا د۴ — «همان روز»، با کلیدِ کانونی، نه با متن: «۱۴۰۵/۰۷/۲۰» (رقمِ فارسی)،
    /// «1405/7/20» و «1405/07/20» یک روزند. متنِ ناخوانا هیچ روزی نیست.
    /// </summary>
    public static bool SameDay(string? a, string? b)
    {
        var k = Key(a);
        return k != 0 && k == Key(b);
    }

    public static int Key(DateTime d)
    {
        if (_lastDay.Key != 0 && _lastDay.Day == d.Date) return _lastDay.Key;
        var key = Cal.GetYear(d) * 10000 + Cal.GetMonth(d) * 100 + Cal.GetDayOfMonth(d);
        _lastDay = (d.Date, key);
        return key;
    }

    /// <summary>
    /// ‎_shDateKey(s)‎ — کلیدِ «تقریباً روز»: سال×۳۷۲ + ماه×۳۱ + روز.
    ///
    /// ⚠️ این با <see cref="Key(string)"/> یکی نیست و نباید یکی شود: آن برای
    /// مرتب‌سازی است، این برای **تفریق**. «چند روز است این قرض‌دار هیچ ردیفی
    /// نداشته» از تفاضلِ همین دو کلید درمی‌آید، پس ماه باید ۳۱ واحد باشد نه
    /// ۱۰۰ — وگرنه هر ماه هفتاد روز به سنِ قرض اضافه می‌شد.
    ///
    /// تاریخِ خالی یا خراب صفر می‌دهد، همان‌طور که در نسخهٔ وب بود.
    /// </summary>
    public static int DayKey(string? shamsi)
    {
        var m = DayKeyRx.Match(ToEnDigits(shamsi));
        return m.Success
            ? int.Parse(m.Groups[1].Value) * 372
              + int.Parse(m.Groups[2].Value) * 31
              + int.Parse(m.Groups[3].Value)
            : 0;
    }

    private static readonly Regex DayKeyRx = new(@"(\d{4})\D+(\d{1,2})\D+(\d{1,2})");

    /// <summary>«1404/06/15» → «1404/06». رشتهٔ خراب → رشتهٔ خالی.</summary>
    public static string MonthKey(string? shamsi) => PumpYaqobi.Domain.DateKeys.Month(Key(shamsi));

    private static readonly string[] DayNames =
        { "یک‌شنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنج‌شنبه", "جمعه", "شنبه" };

    public static string DayName(DateTime d) => DayNames[(int)d.DayOfWeek];

    public static readonly string[] MonthNames =
    {
        "حمل", "ثور", "جوزا", "سرطان", "اسد", "سنبله",
        "میزان", "عقرب", "قوس", "جدی", "دلو", "حوت",
    };

    public static string MonthName(int m) => m is >= 1 and <= 12 ? MonthNames[m - 1] : "";

    /// <summary>
    /// «1405/06» → «سنبله 1405» — همان ‎_monthLabel‎ / ‎_monthLabelFa‎ی نسخهٔ وب.
    ///
    /// کلیدی که ماهش خوانده نشود همان‌طور که هست برمی‌گردد، نه رشتهٔ خالی:
    /// عنوانِ سند بی‌ماه بهتر از عنوانِ بی‌چیز است.
    /// </summary>
    public static string MonthLabel(string? key)
    {
        var p = ToEnDigits(key).Split('/');
        if (p.Length != 2 || !int.TryParse(p[1], out var m)) return key ?? "";
        var name = MonthName(m);
        return (name.Length > 0 ? name : p[1]) + " " + p[0];
    }

    /// <summary>
    /// راهِ برگشتِ ‎Key‎: «۱۴۰۵۰۶۱۸» ⇒ «1405/6/18».
    ///
    /// ⚠️ بی صفرِ پیش‌رو نوشته می‌شود، چون ‎Key‎ و ‎ToDate‎ هر دو همین شکل را
    /// می‌خوانند و بقیهٔ برنامه هم تاریخ را همین‌طور می‌نویسد. ‎0‎ ⇒ رشتهٔ خالی.
    /// </summary>
    public static string FromKey(int key)
    {
        if (key <= 0) return "";
        int y = key / 10000, m = key / 100 % 100, d = key % 100;
        if (m is < 1 or > 12 || d is < 1 or > 31) return "";
        return y + "/" + m + "/" + d;
    }

    /// <summary>عددِ پول با جداکنندهٔ هزارگان، بدونِ اعشارِ بی‌مصرف.</summary>
    public static string Money(decimal v)
    {
        if (v != decimal.Truncate(v)) return v.ToString("#,##0.##", CultureInfo.InvariantCulture);
        if (v >= 0m && v <= 1000m)
            return SmallIntegers[(int)v] ??= ((int)v).ToString("#,##0", CultureInfo.InvariantCulture);
        return v.ToString("#,##0", CultureInfo.InvariantCulture);
    }

    private static readonly string?[] SmallIntegers = new string?[1001];

    /// <summary>
    /// عددِ پول با شمارِ اعشارِ ثابت — همتای ‎n2fa(x.toFixed(d))‎ نسخهٔ وب،
    /// که «۰» را هم «0.0» می‌نویسد.
    /// </summary>
    public static string Money(decimal v, int decimals) =>
        v.ToString("#,##0." + new string('0', decimals), CultureInfo.InvariantCulture);

    /// <summary>
    /// ══ صفرِ نامرئی ═══════════════════════════════════════════════════════
    /// گزارشِ صاحب ریپو: «توی همهٔ جدول‌ها صفر نوشته است؛ صفر نامرئی باشد نه
    /// این‌که خودِ صفر باشد — موقعِ تایپ به مشکل می‌خورند.»
    ///
    /// حق داشت و سایت هم همین کار را می‌کند. هر خانهٔ عددیِ جدول در سایت
    /// این‌طور نوشته می‌شود:
    ///
    ///     &lt;input class="xls-in" value="${t.liters||''}" placeholder="0"&gt;
    ///
    /// یعنی صفر ⇒ **رشتهٔ خالی**، و «۰» فقط یک ‎placeholder‎ی کم‌رنگ است.
    /// این‌طور کاربر روی خانه که می‌رود لازم نیست اول صفر را پاک کند.
    ///
    /// ⚠️ فقط برای خانه‌های **تایپ‌شدنی**. جمع‌ها و عددهای محاسبه‌شده همان
    /// ‎Money‎ی معمولی را می‌گیرند، چون «۰» آن‌جا خودش یک خبر است.
    /// </summary>
    public static string MoneyOrBlank(decimal v) => v == 0m ? "" : Money(v);

    /// <summary>مقدارِ تایپ‌شده → عدد. مثل <c>parseFloat(x)||0</c>ِ نسخهٔ وب.</summary>
    /// <remarks>
    /// ⛔ متنِ ناخوانا این‌جا ۰ می‌شود — پس هر جا نوشتهٔ <b>کاربر</b> به عدد تبدیل
    /// می‌شود، اول <see cref="TryNum"/> بپرسد (شورای ۱۴۰۵/۰۷/۱۹، بندِ ۱): «12a» در
    /// خانهٔ مبلغ نباید بی‌صدا صفر شود و در جمع‌ها صفر شمرده شود.
    /// </remarks>
    public static decimal Num(string? s) => TryNum(s, out var d) ? d : 0m;

    /// <summary>
    /// خوانا هست؟ خالی (و فقط فاصله/جداکننده) ⇐ خوانا با مقدارِ ۰ — خانهٔ خالی یعنی صفر،
    /// همان قاعدهٔ «صفرِ نامرئی». هر نوشتهٔ دیگری که عدد نیست ⇐ نه.
    /// </summary>
    public static bool IsReadable(string? s) => TryNum(s, out _);

    /// <summary>
    /// برچسبِ نخستین کادرِ ناخوانا، یا ‎null‎ — پیش از هر «ذخیره»ی فرمی که عدد می‌خواند
    /// (شورا، بندِ ۱): «12a» دیگر ۰ ذخیره نمی‌شود، فرم می‌گوید کدام کادر.
    /// </summary>
    public static string? FirstUnreadable(params (string Label, string? Text)[] fields)
    {
        foreach (var (label, text) in fields)
            if (!IsReadable(text)) return label;
        return null;
    }

    public static bool TryNum(string? s, out decimal value)
    {
        //  ⛔ نویسه‌های نامرئیِ صفحه‌کلید (‎RLM/LRM/ZWNJ‎، فاصلهٔ نشکن) و «٫»ی
        //  اعشارِ فارسی، عدد را صفر نکنند — «۷۰۰۰» با یک ‎RLM‎ پیش از این صفر
        //  خوانده می‌شد و رسیدِ سربرگ بی‌صدا هیچ ردیفی نمی‌ساخت.
        var sb = new StringBuilder();
        foreach (var ch in ToEnDigits(s))
        {
            if (ch == '٫') { sb.Append('.'); continue; }
            //  «،» (U+060C) هم جداکنندهٔ هزارهاست — «۱۲،۵۰۰» تا ۱۴۰۵/۰۷/۱۶ صفر می‌شد
            if (ch is ',' or '٬' or '،' || char.IsWhiteSpace(ch)
                || char.GetUnicodeCategory(ch) == UnicodeCategory.Format) continue;
            sb.Append(ch);
        }
        var t = sb.ToString();
        value = 0m;
        if (t.Length == 0) return true;
        //  ⚠️ ‎NumberStyles.Any‎ «$» و پرانتزِ حسابداری را هم می‌پذیرد و همیشه می‌پذیرفت —
        //  همان می‌ماند تا هیچ عددِ خوانای امروزی ناخوانا نشود.
        return decimal.TryParse(t, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
    }
}
