using Avalonia;
using Avalonia.Media;

namespace PumpYaqobi.App.Themes;

/// <summary>
/// ══ تم‌های برنامه ══════════════════════════════════════════════════════════
/// دو تمی که صاحب ریپو از روی دو عکسِ نمونه انتخاب کرد — نه یکی بیشتر، نه کمتر:
///   blue   «آبیِ روشن»   روشن — لایت مود، بومِ سفیدِ خالص
///   gold   «مشکی و زرد»  تیره — دارک مود، بومِ #0B0B0F و تاکیدِ #FFD700
///
/// مرمرِ شرابی، اُبسیدین و پنج نمونهٔ میانی همه برداشته شدند (۱۴۰۵/۰۶/۲۵).
///
/// ⚠️ سه قاعده‌ای که این پالت‌ها را «گران‌قیمت» می‌کند و نباید شکسته شود:
///   ۱) رنگِ تاکید خسیس خرج می‌شود — تبِ فعال، دکمهٔ اصلی، عددهای کلیدی. بس.
///   ۲) هر سطح با یک خطِ نازک و یک پلهٔ روشناییِ کم جدا می‌شود، نه با رنگِ پررنگ.
///   ۳) هیچ سایه و گرادیانی روی چیزهای تکرارشونده (کارت، ردیف) نمی‌نشیند —
///      در Avalonia هر سایه یک لایهٔ رندرِ جداست و صدتا از آن، بخش را کند می‌کند.
///      برای همین این‌جا گرادیان فقط برای سربرگ/نوار/دکمهٔ اصلی تعریف شده است.
///
/// ⚠️ قاعدهٔ چهارم که با گزارشِ «کادرها دیده نمی‌شوند» اضافه شد:
///
///     هر کارت باید **هم** از بوم پله بخورد **هم** لبه‌اش از خودش جدا باشد.
///
/// پیش از این مرمر بومِ ‎#f3f1f1‎ داشت و کارتِ سفید: پلهٔ ۰٫۰۵۳ که روی نمایشگرِ
/// روشن اصلاً دیده نمی‌شد، و لبهٔ ‎#e2dcdc‎ هم یک خطِ محوِ ۰٫۱۳. گزارشِ صاحب
/// ریپو دقیقاً همین بود: «کادرها با بک‌گراند تفاوت رنگ ندارن، فقط یک خط نازک
/// دارن که اونو هم ندارن — هیچ‌کدوم دیده نمی‌شد، حتی خودِ جدول‌ها.»
///
/// حالا بوم ‎#e9e5e5‎ است (پلهٔ ۰٫۰۹۹) و لبه ‎#d5cacb‎ (رِیمِ ۰٫۱۹۸). در تمِ تیره
/// همان دو شرط با لبهٔ ‎#333b63‎ برقرار است. ‎LookAudit‎ این را قفل کرده — هر
/// پالتِ تازه‌ای که از آستانه پایین‌تر بیفتد، سنجش قرمز می‌شود.
///
/// «نور پس‌زمینه» (hexfx/atmo) عمداً وجود ندارد — پاک شده و برنمی‌گردد.
/// </summary>
public sealed record PumpTheme(
    string Id,
    string Title,
    bool IsDark,
    Color Dark,        // بومِ صفحه
    Color Panel,       // سطحِ پنل
    Color Card,        // سطحِ کارت/جدول
    Color Border,
    Color Text,
    Color Muted,
    Color Label,
    Color Accent,
    Color OnAccent,
    Color HeaderTitle,
    Color ChromeBorder,
    Color HeadBand,    // نوارِ سرِ جدول و ردیفِ «جمله»
    Color OnHeadBand,  // نوشتهٔ روی همان نوار
    Color[] HeaderBg,   // گرادیانِ افقیِ سربرگ
    Color[] BannerBg,
    Color[] NavBg,
    Color[] AppBg,      // گرادیانِ عمودیِ بوم
    Color[] AccentGrad, // گرادیانِ دکمه‌های اصلی
    Color? Section = null, // بدنهٔ کادرِ بخش — بینِ بوم و کارت (پیش‌فرض: پنل)
    Color? Input = null,   // کادرِ تایپ (پیش‌فرض: مخلوطِ پنل و بوم)
    Color[]? NavActiveBg = null, // زمینهٔ تبِ فعالِ نوار (پیش‌فرض: AccentGrad)
    Color? NavActiveFg = null,   // نوشتهٔ تبِ فعال (پیش‌فرض: OnAccent)
    string CardShadow = "",      // نورِ لبه + سایهٔ کارت (BoxShadows)
    string CardShadowHover = "", // همان، کمی پررنگ‌تر زیرِ ماوس
    bool FlatCanvas = false,     // بوم و کارت عمداً هم‌رنگ‌اند؛ جدایی از سایه و خط می‌آید
    string SectionShadow = "")   // سایهٔ کادرهای صفحه‌قد — بی محو (شرحش پایین)
{
    /// <summary>
    /// ══ سایهٔ کادرِ بزرگ، بی محو ═══════════════════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو: «موقعِ اسکرول کادرها خیلی دیر می‌آیند و لگ می‌زند.»
    /// سنجشِ ‎scrollperf‎ ریشه را نشان داد: بدنهٔ بخش (‎Border.card.section‎) یک
    /// کادرِ **صفحه‌قد** است و سایهٔ محوِ آن با هر فریمِ اسکرول از نو کشیده
    /// می‌شود — با هر شعاعِ محوی (۲، ۶ یا ۱۲ پیکسل) هر گامِ چرخ ۲۶ تا ۳۰
    /// میلی‌ثانیه گران‌تر بود؛ همان سایه بی محو (خط + جابه‌جایی) صفر هزینه داشت:
    ///
    ///     همه‌چیز روشن ۹۴ms · بی سایه ۳۸ms · خط + محوِ ۱۲ ۶۵ms · خط + بی‌محو ۳۸ms
    ///
    /// پس کادرهای بزرگ (بدنهٔ بخش و ‎.panel‎) این سایه را می‌گیرند: خطِ ۱ پیکسلیِ
    /// لبه، هالهٔ ۳ پیکسلیِ کم‌آلفا (با ‎spread‎، نه ‎blur‎) و یک خطِ سایهٔ کوتاهِ
    /// زیرِ کادر. کارت‌های کوچک (‎.stat‎ و ‎.card‎ی معمولی) همان سایهٔ محوِ
    /// <see cref="CardShadow"/> را نگه می‌دارند — مساحتشان کم است و ارزان.
    /// </summary>
    public string SectionShadowOrCard => string.IsNullOrEmpty(SectionShadow) ? CardShadow : SectionShadow;

    /// <summary>
    /// ══ سه طبقه، نه دو ═══════════════════════════════════════════════════════
    /// گزارشِ صاحب ریپو با عکس (۱۴۰۵/۰۶/۲۵): «کادرهای آبی که کشیدم باید متفاوت
    /// باشن با اون جاهای خالیِ بغلِ کادر… برای همه جای برنامه همین مشکل است.»
    ///
    /// ریشه: هر بخش یک کادرِ بزرگ است (‎SectionPage‎، رنگِ ‎Card‎) و داخلش
    /// کادرهای کوچک (‎.panel‎ / ‎.stat‎، رنگِ ‎Panel‎) و کادرِ تایپ (‎TextBox‎،
    /// باز هم ‎Panel‎). در تمِ روشن هر سه سفید بودند، پس «جای خالیِ بغلِ کادر»
    /// و خودِ کادر یک رنگ می‌شد و فقط یک خطِ نازک می‌ماند.
    ///
    ///     بوم (Dark)  <  بدنهٔ بخش (Section)  <  کارتِ داخلی (Panel/Card)  <  کادرِ تایپ (Input)
    ///
    /// ‎Section‎ همین‌جا در پالت می‌نشیند و ‎Input‎ در ‎ThemeManager‎ از پنل و بوم
    /// مخلوط می‌شود. ‎LookAudit‎ هر سه پله را می‌سنجد.
    /// </summary>
    public Color SectionBg => Section ?? Panel;

    public static Color C(string hex) => Color.Parse(hex);

    // Preserve the persisted theme IDs when switching palettes.
    public static readonly PumpTheme Blue = new(
        "blue", "روشن", false,
        C("#C9DBF6"), C("#FFFFFF"), C("#FFFFFF"), C("#A3BADA"),
        C("#0B1F3A"), C("#445873"), C("#21477E"), C("#2563EB"), C("#FFFFFF"),
        C("#F5FAFF"), C("#A3BADA"),
        C("#DFECFF"), C("#173F7A"),
        new[] { C("#2563EB") },
        new[] { C("#F7FAFF") },
        new[] { C("#FFFFFF") },
        new[] { C("#C9DBF6") },
        new[] { C("#2563EB") },
        Section: C("#E5EFFF"), Input: C("#E5EFFF"),
        NavActiveBg: new[] { C("#2563EB") }, NavActiveFg: C("#FFFFFF"));

    public static readonly PumpTheme Gold = new(
        "gold", "تیره", true,
        C("#0D182A"), C("#1B2E47"), C("#20344E"), C("#48668F"),
        C("#EAF3FF"), C("#AEC4E1"), C("#D5E7FF"), C("#81B4FF"), C("#0A254C"),
        C("#EAF3FF"), C("#49688F"),
        C("#233A59"), C("#E5F0FF"),
        new[] { C("#112E58") },
        new[] { C("#172943") },
        new[] { C("#193252") },
        new[] { C("#0D182A") },
        new[] { C("#81B4FF") },
        Section: C("#15243A"), Input: C("#293F5D"),
        NavActiveBg: new[] { C("#81B4FF") }, NavActiveFg: C("#0A254C"));

    public static readonly PumpTheme[] All = { Blue, Gold };

    /// <summary>شناسهٔ ذخیره‌شده ← تم. شناسه‌های تیرهٔ قدیمی به «مشکی و زرد» می‌رسند، بقیه به «آبیِ روشن».</summary>
    public static PumpTheme ById(string? id) =>
        All.FirstOrDefault(t => t.Id == id)
        ?? (id is "obsidian" or "graphite" or "navy" ? Gold : Blue);
}
