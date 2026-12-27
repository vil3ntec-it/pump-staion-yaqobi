using System.Text.RegularExpressions;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ اندازه‌ها همان اندازه‌های خودِ سایت بمانند ═══════════════════════════════
///
/// این عددها حدس نیستند. با یک کرومیومِ واقعی، ‎index.html‎ در پنجرهٔ ۱۴۴۰
/// پیکسلی باز شد و مقدارِ <b>محاسبه‌شدهٔ</b> خودِ مرورگر برای هر عنصر خوانده
/// شد (‎getComputedStyle‎ + ‎getBoundingClientRect‎):
///
///   .header        ۷۵ پیکسل بلند · padding 12/20 · عنوان ۲۱٫۱ وزنِ ۹۰۰
///   .top-banner    ۷۴ پیکسل بلند · padding 8/20 · برچسب ۱۶/۸۰۰ · عدد ۱۶٫۸/۸۰۰
///   .nav           ۶۰ پیکسل بلند · padding 8/12
///   .nav-btn       padding 8/16 · شعاعِ ۱۱ · فونتِ ۱۶ · وزنِ ۸۰۰
///   .xls-tbl       فونتِ ۱۷٫۲۸ · th با padding 9/8 و قدِ ۴۴ · قدِ ردیف ۴۴
///   .stat-value    ۲۴٫۸ · .stat-label ۱۶ وزنِ ۸۰۰
///
/// چرا آزمون: خواندنِ CSS جواب نمی‌دهد — فایل ۴ مگابایتی است و همان قاعده‌ها
/// چند بار بازنویسی می‌شوند. مثلاً در CSS نوشته ‎.card{border-radius:14px}‎
/// ولی مقدارِ واقعی ۱۸ است، و ‎.nav-btn{border-radius:7px}‎ در عمل ۱۱ می‌شود.
/// اگر روزی کسی این عددها را در ‎Controls.axaml‎ عوض کند، این‌جا قرمز می‌شود.
/// </summary>
public class SiteMetricsTests
{
    private static readonly string Root =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

    private static string Controls() =>
        SrcText.Read(Path.Combine(Root, "PumpYaqobi.App", "Themes", "Controls.axaml"));

    private static string MainWindow() =>
        SrcText.Read(Path.Combine(Root, "PumpYaqobi.App", "Views", "MainWindow.axaml"));

    /// <summary>مقدارِ یک ‎Setter‎ داخلِ سبکی که با ‎selector‎ شروع می‌شود.</summary>
    private static string? Setter(string xaml, string selector, string property)
    {
        var i = xaml.IndexOf($"Selector=\"{selector}\"", StringComparison.Ordinal);
        if (i < 0) return null;
        var end = xaml.IndexOf("</Style>", i, StringComparison.Ordinal);
        if (end < 0) return null;
        var m = Regex.Match(xaml[i..end], $"Property=\"{property}\"\\s+Value=\"([^\"]+)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    // ══ جدول‌ها ══
    [Fact]
    public void Table_row_height_matches_the_site()
        => Assert.Equal("44", Setter(Controls(), "DataGrid", "RowHeight"));

    [Fact]
    public void Table_cell_font_matches_the_site()
        => Assert.Equal("17", Setter(Controls(), "DataGridCell", "FontSize"));

    [Fact]
    public void Table_header_font_and_padding_match_the_site()
    {
        var c = Controls();
        Assert.Equal("17", Setter(c, "DataGridColumnHeader", "FontSize"));
        Assert.Equal("8,9", Setter(c, "DataGridColumnHeader", "Padding"));
        Assert.Equal("44", Setter(c, "DataGridColumnHeader", "MinHeight"));
    }

    // ══ نوارِ ناوبری ══
    [Fact]
    public void Nav_button_matches_the_site()
    {
        var c = Controls();
        const string rail = "Button.nav, Button.rail-toggle";
        Assert.Equal("8,5", Setter(c, rail, "Padding"));
        Assert.Equal("10", Setter(c, rail, "CornerRadius"));
        Assert.Equal("37", Setter(c, rail, "MinHeight"));
        Assert.Equal("14,5", Setter(c, "Border.rail.expanded Button.nav, Border.rail.expanded Button.rail-toggle", "Padding"));
    }

    [Fact]
    public void Rail_label_font_is_compact()
        => Assert.Matches("Classes=\"rail-label\"[^>]*FontSize=\"14[.]5\"", MainWindow());

    // ══ کادرِ عددِ خلاصه ══
    [Fact]
    public void Stat_box_matches_the_site()
    {
        var c = Controls();
        // ‎.stat-box‎ — شعاعِ محاسبه‌شده روی هر ۱۷ کادرِ صفحه ‎13px‎ است.
        // این‌جا ۱۰ قفل شده بود، پس آزمون سبز می‌ماند و اختلاف را نمی‌گرفت.
        // ⚠️ این سه عدد دیگر از سایت گرفته نمی‌شوند: صاحب ریپو از روی
        // نمونه‌ها تصمیم گرفت ظاهرِ برنامه مستقل از سایت باشد.
        Assert.Equal("12", Setter(c, "Border.stat", "CornerRadius"));
        Assert.Equal("13", Setter(c, "Border.stat", "Padding"));
        Assert.Equal("82", Setter(c, "Border.stat", "MinHeight"));
    }

    // ══ کارت ══
    /// <summary>
    /// ⚠️ این دو عدد همان تله‌ای هستند که در سربرگِ این فایل توضیح داده شده:
    /// در CSS نوشته ‎border:1.5px; border-radius:14px‎، ولی مقدارِ **محاسبه‌شدهٔ**
    /// مرورگر روی هر ۳۵ کارتِ صفحه ‎2px‎ و ‎18px‎ است. نیتیو عددِ نوشته‌شده در
    /// CSS را برداشته بود، نه عددِ واقعی را — پس کارت‌ها یک درجه تیزتر و
    /// نازک‌تر از نسخهٔ وب دیده می‌شدند.
    /// </summary>
    [Fact]
    public void Card_radius_and_border_match_the_site()
    {
        var c = Controls();
        // ⚠️ همان تصمیم: خطِ ۲ پیکسلی روی ده‌ها کادرِ یک صفحه قفس می‌ساخت.
        Assert.Equal("14", Setter(c, "Border.card", "CornerRadius"));
        Assert.Equal("1", Setter(c, "Border.card", "BorderThickness"));
    }

    /// <summary>
    /// ‎.card-head‎ → ‎padding: 15.84px 22px‎ روی هر ۳۵ سربرگ. در اِوالونیا
    /// ترتیب برعکس است (افقی، عمودی) پس ‎22,16‎.
    /// </summary>
    [Fact]
    public void Card_head_padding_matches_the_site()
        => Assert.Equal("18,13", Setter(Controls(), "Border.card-head", "Padding"));

    [Fact]
    public void Stat_value_font_matches_the_site()
        => Assert.Equal("24", Setter(Controls(), "TextBlock.num", "FontSize"));

    // ══ سربرگ و نوارِ خبر ══
    [Fact]
    public void Header_padding_and_title_match_the_site()
    {
        var w = MainWindow();
        Assert.Contains("Padding=\"16,10\"", w);
        Assert.Contains("FontSize=\"18\"", w);        // عنوان
        Assert.Contains("FontWeight=\"Black\"", w);   // وزنِ ۹۰۰
    }

    [Fact]
    public void Banner_is_two_lines_at_the_sites_sizes()
    {
        var w = MainWindow();
        Assert.Contains("Padding=\"20,8\"", w);       // ‎.top-banner‎
        Assert.Contains("FontSize=\"16.8\"", w);      // ‎.tb-value‎
        Assert.Contains("MinWidth=\"140\"", w);       // ‎.tb-item{min-width:140px}‎
    }

    /// <summary>
    /// سربرگ باید دکمهٔ قفل و نشانِ نقش داشته باشد — هر دو در نسخهٔ وب هستند و
    /// در نیتیو نبودند. ‎SignOut‎ ساخته شده بود ولی هیچ دکمه‌ای صدایش نمی‌زد.
    /// </summary>
    [Fact]
    public void Header_has_the_lock_button_and_role_badge()
    {
        var w = MainWindow();
        Assert.Contains("SignOutCommand", w);
        //  ⛔ نشانِ نقش («مدیر») به خواستهٔ صاحب ریپو برداشته شد (۱۴۰۵/۰۷/۲۲): «لازم نیست»
        Assert.DoesNotContain("Binding RoleText", w);
        Assert.Contains("Classes=\"pill-btn round\"", w);
    }

    /// <summary>
    /// ستون‌ها باید به اندازهٔ محتوا باشند، نه پهنای دستی. جدولِ HTML چیدمانِ
    /// خودکار دارد؛ وقتی نیتیو پهنای ثابت داشت، با رسیدن به فونتِ واقعیِ سایت
    /// سرِ ستون‌ها بریده شد («رسید به صرافی» شد «مید به صرافی»).
    /// </summary>
    [Fact]
    public void Grid_columns_size_to_their_content()
    {
        var dir = Path.Combine(Root, "PumpYaqobi.App", "Views", "Sections");
        var offenders = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.axaml"))
        {
            var s = SrcText.Read(f);
            var i = s.IndexOf("<DataGrid.Columns>", StringComparison.Ordinal);
            if (i < 0) continue;
            var end = s.IndexOf("</DataGrid.Columns>", i, StringComparison.Ordinal);
            var body = s[i..(end < 0 ? s.Length : end)];
            // ⚠️ «‎(?<![A-Za-z])‎» لازم است: بدونِ آن، ‎MinWidth="150"‎ و
            // ‎MaxWidth="320"‎ هم شمرده می‌شدند. کفِ پهنا و سقفِ پهنا اشکالی
            // ندارند — چیزی که ممنوع است پهنای *ثابت* است، چون سرِ ستون را
            // با فونتِ واقعی می‌بُرد.
            var fixedW = Regex.Matches(body, "(?<![A-Za-z])Width=\"\\d+\"").Count;
            if (fixedW > 0) offenders.Add($"{Path.GetFileName(f)}: {fixedW}");
        }
        Assert.True(offenders.Count == 0,
            "ستونِ با پهنای ثابت مانده: " + string.Join(" · ", offenders));
    }
}
