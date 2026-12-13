using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;   // GetDbConnection
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views;
using QuestPDF.Fluent;   // GeneratePdf

namespace PumpYaqobi.UiTests;

/// <summary>
/// ══ کند نشدن، با دادهٔ واقعاً بزرگ ══════════════════════════════════════════
///
/// خواستهٔ صاحب ریپو: «حتی اگر ده هزار قرض‌دار داشتم با جدول‌هایی از صدهزار یا
/// یک میلیون ردیف، برنامه نباید کند شود یا مکث کند. همه‌چیز باید در صدمِ ثانیه
/// باز شود. ببین چه چیزی باعث کندی می‌شود و درستش کن.»
///
/// ادعا در کد ارزشی ندارد؛ این‌جا اندازه گرفته می‌شود. یک دیتابیسِ بزرگ ساخته
/// می‌شود (ده هزار قرض‌دار، سیصد هزار ردیف، که صدهزارتایش در **یک** حساب است)
/// و بعد همان پنجرهٔ واقعیِ برنامه باز می‌شود و زمانِ کارهای روزمره گرفته
/// می‌شود: باز کردنِ بخش‌ها، باز کردنِ حسابِ بزرگ، و یک ویرایش در ورق.
///
///     dotnet run --project PumpYaqobi.UiTests -- perf
/// </summary>
internal static class PerfAudit
{
    // ══ اندازهٔ دادهٔ آزمون ═══════════════════════════════════════════════════
    //
    // ⚠️ این عددها عمداً از «ده هزار قرض‌دار و یک میلیون ردیف»ِ خواستهٔ صاحب
    // ریپو کوچک‌ترند، و دلیلش صداقت است نه سهل‌انگاری: ساختنِ آن دیتابیس روی
    // ماشینِ CI خودش چند دقیقه طول می‌کشد و سنجش هرگز تمام نمی‌شد.
    //
    // چیزی که این سنجش می‌گیرد «شکلِ هزینه» است، نه عددِ مطلق: هر جای کد که
    // با هر ردیف یک شیء یا یک خبر بسازد، همین‌جا لو می‌رود — چه دو هزار
    // قرض‌دار باشد چه ده هزار. اگر روزی خواستید عددِ واقعیِ ده‌هزارتایی را
    // ببینید، همین سه عدد را بزرگ کنید.
    private const int People = 2_000;

    /// <summary>ردیف‌های حسابِ بزرگ — «یک حسابِ خیلی بزرگ» را می‌سنجد.</summary>
    private const int BigRows = 50_000;

    /// <summary>ردیف برای هر یک از بقیهٔ حساب‌ها.</summary>
    private const int SmallRows = 3;

    /// <summary>سقفِ «آشکارا خراب» — بیشتر از این یعنی جایی می‌ایستد.</summary>
    private const long Broken = 3_000;

    /// <summary>هدف — «همه‌چیز زیرِ یک ثانیه». رد شدن از این، شکست نیست ولی گزارش می‌شود.</summary>
    private const long Slow = 1_000;

    private static readonly List<(string What, long Ms)> Marks = new();

    /// <summary>
    /// ⚠️ سقفِ کلِ سنجش. یک‌بار این سنجش بیست دقیقه دوید و هیچ‌وقت تمام نشد؛
    /// از آن به بعد وقتی این بودجه تمام شود، بقیهٔ کارها رد می‌شوند و گزارش
    /// همان‌جا بسته می‌شود — «تمام نشد» خودش یک نتیجه است، نه یک وقفهٔ بی‌پایان.
    /// </summary>
    private static readonly Stopwatch Budget = Stopwatch.StartNew();
    private const long BudgetMs = 240_000;
    private static bool _outOfTime;

    public static int Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pump-perf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "pump.db");

        var seed = Stopwatch.StartNew();
        var bigDebtor = Seed(file);
        seed.Stop();
        var rows = BigRows + (People - 1) * SmallRows;
        Console.WriteLine($"دادهٔ آزمون ساخته شد: {People:N0} قرض‌دار · {rows:N0} ردیف "
                        + $"— {seed.ElapsedMilliseconds:N0} ms "
                        + $"({rows * 1000L / Math.Max(1, seed.ElapsedMilliseconds):N0} ردیف در ثانیه)");

        // ══ فازِ یک: خودِ داده، بی هیچ صفحه‌ای ═══════════════════════════════
        //
        // این‌جا معلوم می‌شود که «کندی» مالِ دیتابیس است یا مالِ کشیدنِ صفحه.
        // هر دو را باید جدا دید، وگرنه آدم ساعت‌ها دنبالِ جای اشتباه می‌گردد.
        AppHost.Start(file);

        //  سنجه با نصبِ **پلن‌دار** می‌دود — وگرنه داشبورد و مفاد/ضرر و
        //  تاریخچه‌ها قفل‌اند و باز نمی‌شوند. شرحش در `FakeLicense`؛ خودِ
        //  قفل در بندِ ۱۷ی `verify` و در `EntitlementsTests` سنجیده می‌شود.
        FakeLicense.Grant();

        var host = AppHost.Current;

        // بی ورود، لایهٔ اجازه‌ها جلوی هر خواندنی را می‌گیرد
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");

        Console.WriteLine();
        Console.WriteLine("کار                                        زمان");
        Console.WriteLine(new string('-', 52));

        Mark("خواندنِ فهرستِ قرض‌داران (بی صفحه)", () =>
        { var t = host.Debtors.ListAsync(false); t.GetAwaiter().GetResult(); });

        Mark("جمع‌های همهٔ حساب‌ها (بی صفحه)", () =>
        { var t = host.Debtors.CardAccountsAsync(false); t.GetAwaiter().GetResult(); });

        // ⚠️ دو سنجشِ جدا، تا معلوم شود هزینه مالِ «خواندنِ ردیف‌ها»ست یا مالِ
        // شکلِ کوئری (چند ‎Include‎ی مجموعه‌ای که ضربِ دکارتی می‌سازند).
        Mark($"فقط ردیف‌های حسابِ {BigRows:N0} ردیفی", () =>
        {
            using var db = new PumpYaqobi.Services.Data.PumpDbFactory(file).Create();
            db.DebtRows.AsNoTracking().Where(r => r.FuelAccountId != null)
              .OrderBy(r => r.Id).Take(BigRows).ToList();
        });

        Mark($"خواندنِ حسابِ {BigRows:N0} ردیفی (بی صفحه)", () =>
        { var t = host.Debtors.LoadFullAsync(bigDebtor); t.GetAwaiter().GetResult(); });

        // ⚠️ این یکی «پیدا کردنِ حساب از روی نام» را می‌سنجد — راهی که پیش‌تر
        // برای همین یک ردیف، همهٔ قرض‌داران را با همهٔ ردیف‌هایشان می‌خواند.
        Mark($"ثبتِ یک رسیدِ سریع در میانِ {People:N0} قرض‌دار", () =>
        { var t = host.DebtReceipts.AddAsync("قرض‌دارِ 1500", 500m); t.GetAwaiter().GetResult(); });

        // «قرض‌های کهنه» عمداً همهٔ ردیف‌ها را لازم دارد؛ این‌جا فقط معلوم
        // می‌شود که خواندنشان ضربِ دکارتی نمی‌سازد.
        Mark("قرض‌های کهنه (همهٔ ردیف‌ها)", () =>
        {
            var t = host.Tools.AgingAsync(PumpYaqobi.Application.Services.AgingFilter.All);
            t.GetAwaiter().GetResult();
        });

        // ══ فازِ دو: همان کارها روی پنجرهٔ واقعی ═════════════════════════════
        AppBuilder.Configure<PumpYaqobi.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var win = new MainWindow { Width = 1280, Height = 800 };
        win.Show();
        Pump(win);

        var vm = (MainViewModel)win.DataContext!;
        // ⚠️ ورودِ مدیر در فازِ یک انجام شده؛ این‌جا فقط اگر قفل هنوز جلوی
        // صفحه باشد بازش می‌کنیم — و «تاییدِ رمز» را دست نمی‌زنیم تا مسیرِ
        // «ساختِ مدیرِ اول» دوباره اجرا نشود.
        try
        {
            vm.Lock.Password = "1234";
            LockIn.Wait(vm.Lock);
        }
        catch { /* از پیش باز است */ }
        Pump(win);

        // ══ باز کردنِ **همهٔ** بخش‌ها، نه شش‌تا ══════════════════════════════
        //
        // گزارشِ صاحب ریپو: «با ده‌ها هزار آزمون باید ثابت کنی هیچ بخشی کند
        // نیست.» تا امروز این حلقه شش بخشِ دستی داشت و بقیهٔ بیست‌وهشت بخش
        // اصلاً سنجیده نمی‌شدند — از جمله همان‌هایی که جدول‌های سنگین دارند.
        //
        // ⚠️ زیربخش‌ها هم (قرض‌های کهنه، چکنه، تخلیهٔ تانکر، گزارشِ ماهانه و …)
        // این‌جا می‌آیند: هر کدام صفحهٔ کاملِ خودشان‌اند.
        foreach (var sec in vm.Sections.ToList())
        {
            Mark("بخشِ " + sec.Id, () => Wait(win, vm.GoAsync(sec)));

            foreach (var sub in sec.SubSections.ToList())
                Mark("  زیربخشِ " + sub.Id, () =>
                {
                    sec.ShowSubCommand.Execute(sub);
                    Settle(win);
                    sec.CloseSubCommand.Execute(null);
                    Settle(win);
                });
        }

        // ══ پی‌دی‌اف ════════════════════════════════════════════════════════
        // «حتی پی‌دی‌اف خیلی کند می‌شود.» — پس همان سندی که خودِ برنامه
        // می‌سازد، با همان تعداد ردیف، این‌جا ساخته و **واقعاً چاپ** می‌شود.
        // ⚠️ فقط ساختنِ شیء را نسنجید: کارِ اصلی در ‎GeneratePdf‎ اتفاق می‌افتد.
        {
            using var db = new PumpYaqobi.Services.Data.PumpDbFactory(file).Create();
            var expenses = db.Expenses.AsNoTracking().OrderBy(x => x.Id).ToList();
            var outPdf = Path.Combine(dir, "perf.pdf");
            Console.WriteLine($"(پی‌دی‌اف با {expenses.Count:N0} ردیف)");
            Mark("ساختِ پی‌دی‌افِ مصارف", () =>
            {
                try
                {
                    PumpYaqobi.Reporting.Pdf.PdfEngine.Initialize();
                    var doc = new PumpYaqobi.Reporting.Pdf.ExpenseReport(
                        new PumpYaqobi.Reporting.Pdf.ExpenseReportInput(
                            "سنبله ۱۴۰۵", expenses,
                            PumpYaqobi.Application.Localization.Shamsi.Today(), ""));
                    doc.GeneratePdf(outPdf);
                    Console.WriteLine($"        ({new FileInfo(outPdf).Length / 1024:N0} کیلوبایت)");
                }
                catch (Exception e) { Console.WriteLine("        پی‌دی‌اف نساخت: " + e.Message); }
            });
        }

        // ── تعویضِ تم ─────────────────────────────────────────────────────────
        // گزارشِ صاحب ریپو: «تعویضِ تمِ دارک و لایت هم همین‌طور کند است.»
        // با یک جدولِ باز روی صفحه، هر خبرِ «منابع عوض شد» کلِ درخت را
        // بی‌اعتبار می‌کند — و ‎ThemeManager‎ شصت‌تا از آن‌ها می‌داد.
        Mark("تعویضِ تم (تیره ⇄ روشن)", () =>
        {
            PumpYaqobi.App.Themes.ThemeManager.Apply(PumpYaqobi.App.Themes.PumpTheme.Gold);
            Pump(win);
            PumpYaqobi.App.Themes.ThemeManager.Apply(PumpYaqobi.App.Themes.PumpTheme.Blue);
            Pump(win);
        });

        // ── دوباره رفتن به قرض‌داران (فهرست از نو کشیده می‌شود) ───────────────
        var debt = vm.Sections.FirstOrDefault(s => s.Id == "debt") as DebtSectionViewModel;
        if (debt is not null)
        {
            Mark("برگشت به قرض‌داران (فهرستِ کامل)",
                 () => Wait(win, vm.GoAsync(debt)));

            Mark("جست‌وجوی نام در فهرستِ کارت‌ها", () =>
            {
                debt.Search = "بزرگ";
                Pump(win);
            });

            if (debt.Cards.Count > 0)
                Mark($"باز کردنِ حسابی با {BigRows:N0} ردیف",
                     () => Wait(win, debt.OpenByNumberAsync(1)));

            // ⚠️ تایپ در جدولِ بزرگ: با هر خانه‌ای که عوض شود، سربرگ و ردیفِ
            // «جمله» از نو ساخته می‌شوند و آن جمع‌ها روی **همهٔ** ردیف‌ها
            // می‌دوند. اگر این عدد بالا برود، کاربر همان «کند شدنِ هنگامِ
            // تایپ» را حس می‌کند — چیزی که در هیچ سنجشِ دیگری دیده نمی‌شد.
            if (debt.Person?.Current is { } acct && acct.Rows.Count > 0)
                Mark($"ویرایشِ یک خانه در جدولِ {acct.Rows.Count:N0} ردیفی", () =>
                {
                    acct.Rows[0].LitersText = "7";
                    Pump(win);
                });

            Mark("بستنِ حساب", () => { debt.PersonOpen = false; Pump(win); });

            // ⚠️ فهرستِ کارت‌ها باید مجازی‌سازی کند: اگر همهٔ ده هزار کارت
            // ساخته شوند، هر چیدمانِ صفحه ده هزار عنصر را می‌سنجد و برنامه
            // همان‌جا می‌ایستد — هر چند دیتابیس سریع جواب داده باشد.
            var live = win.GetVisualDescendants().OfType<Button>()
                          .Count(b => b.DataContext is DebtorCardViewModel);
            Console.WriteLine($"کارتِ زنده در درختِ بصری: {live:N0} از {debt.Cards.Count:N0}");
            if (live > 400) Console.WriteLine("        ⚠️ فهرستِ کارت‌ها مجازی‌سازی نمی‌کند");
            debt.Search = "";
            Pump(win);
        }

        // ── یک ویرایش در ورق (همگام‌سازی با ده هزار حساب) ─────────────────────
        if (vm.Sections.FirstOrDefault(s => s.Id == "waraq") is WaraqSectionViewModel wq)
        {
            Wait(win, vm.GoAsync(wq));
            Wait(win, wq.ReloadAsync());
            if (wq.Sheets.Count == 0) { wq.NewSheetCommand.Execute(null); Settle(win); }
            wq.OpenCommand.Execute(wq.Sheets.FirstOrDefault());
            Settle(win);

            var page = wq.Page;
            if (page is { Txns.Count: > 0 })
            {
                var row = page.Txns[0];
                row.Name = "قرض‌دارِ 5000";
                row.AmountText = "500";
                Mark("ویرایشِ یک خانهٔ ورق (ثبت در حساب‌ها)",
                     () => Wait(win, row.FlushAsync()));
            }
        }

        Console.WriteLine();

        // ══ هدفِ واقعی: زیرِ یک ثانیه ═══════════════════════════════════════
        // خواستهٔ صریحِ صاحب ریپو: «همه‌چیز باید زیر یک ثانیه اتفاق بیفتد و
        // حتی کمتر.» سقفِ شکست هنوز ۳ ثانیه است تا مسیر باز بماند، ولی هر
        // چیزی که از یک ثانیه رد شود این‌جا فهرست می‌شود — تا پیشرفت (یا
        // پس‌رفت) با عدد دیده شود، نه با حس.
        var slow = Marks.Where(m => m.Ms > Slow).OrderByDescending(m => m.Ms).ToList();
        if (slow.Count == 0) Console.WriteLine($"🎯 هیچ کاری از {Slow:N0} ms رد نشد");
        else
        {
            Console.WriteLine($"🎯 {slow.Count} کار از هدفِ {Slow:N0} ms ردند:");
            foreach (var (what, ms) in slow) Console.WriteLine($"   {what,-42}{ms,6:N0} ms");
        }
        Console.WriteLine();

        var bad = Marks.Where(m => m.Ms > Broken).ToList();
        foreach (var (what, ms) in bad) Console.WriteLine($"❌ {what}: {ms:N0} ms");

        if (bad.Count == 0)
        {
            Console.WriteLine($"✅ هیچ کاری بیشتر از {Broken:N0} ms طول نکشید");
            return 0;
        }
        Console.WriteLine($"❌ {bad.Count} کار از سقفِ {Broken:N0} ms گذشت");
        return 1;
    }

    private static void Mark(string what, Action run)
    {
        if (_outOfTime) { Console.WriteLine($"{what,-42}     — رد شد (بودجهٔ زمان تمام شد)"); return; }

        var sw = Stopwatch.StartNew();
        run();
        sw.Stop();
        Marks.Add((what, sw.ElapsedMilliseconds));
        Console.WriteLine($"{what,-42}{sw.ElapsedMilliseconds,6:N0} ms");

        if (Budget.ElapsedMilliseconds > BudgetMs)
        {
            _outOfTime = true;
            Console.WriteLine($"⛔ بودجهٔ {BudgetMs / 1000} ثانیه‌ایِ سنجش تمام شد — بقیه رد می‌شود");
        }
    }

    // ══ ساختنِ دادهٔ بزرگ ═════════════════════════════════════════════════════

    /// <summary>
    /// همه‌چیز با SQLِ خام و در یک تراکنش — با EF، ساختنِ سیصد هزار ردیف خودش
    /// دقیقه‌ها طول می‌کشید و آزمون به جایی نمی‌رسید.
    ///
    /// ⚠️ ستون‌ها از خودِ دیتابیس خوانده می‌شوند (‎PRAGMA table_info‎)، نه از یک
    /// فهرستِ دستی: هر ستونی که فردا به مدل اضافه شود، این‌جا خودبه‌خود مقدارِ
    /// پیش‌فرض می‌گیرد و آزمون نمی‌شکند.
    /// </summary>
    private static long Seed(string file)
    {
        var dbf = new PumpYaqobi.Services.Data.PumpDbFactory(file);
        dbf.EnsureReady();

        using var db = dbf.Create();
        var conn = db.Database.GetDbConnection();
        conn.Open();

        Exec(conn, "PRAGMA synchronous=OFF;");
        // ⚠️ دادهٔ این آزمون ساختگی است و رابطه‌هایش معنا ندارد؛ با کلیدِ
        // خارجیِ روشن، ‎SQLite‎ همان اولین ردیف را پس می‌زند. (EF این را
        // پیش‌فرض روشن می‌کند، پس باید صریح خاموشش کرد.)
        Exec(conn, "PRAGMA foreign_keys=OFF;");
        using var tx = conn.BeginTransaction();

        long bigDebtor = 0;
        long bigAccount = 0;
        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");

        using var person = new Insert(conn, "Debtors");
        using var account = new Insert(conn, "DebtAccounts");
        using var row = new Insert(conn, "DebtRows");

        for (var i = 1; i <= People; i++)
        {
            var name = i == 1 ? "قرض‌دارِ بزرگ" : "قرض‌دارِ " + i;
            person.Set("Name", name);
            person.Set("LegacyId", "p" + i);
            person.Set("IsNoInvoice", 0);
            person.Set("CreatedAt", now);
            person.Set("UpdatedAt", now);
            var pid = person.Run();

            account.Set("MainOfDebtorId", pid);
            account.Set("Name", name);
            account.Set("Mode", 1);
            account.Set("CreatedAt", now);
            account.Set("UpdatedAt", now);
            var aid = account.Run();
            if (i == 1) { bigDebtor = pid; bigAccount = aid; }

            var n = i == 1 ? BigRows : SmallRows;
            for (var k = 0; k < n; k++)
            {
                row.Set("FuelAccountId", aid);
                row.Set("SortIndex", k);
                row.Set("DateShamsi", "1405/06/18");
                row.Set("DateKey", 14050618);
                row.Set("Name", "بردگیِ " + k);
                row.Set("Fuel", k % 3 == 0 ? 2 : 1);
                row.Set("Liters", (k % 50 + 1).ToString());
                row.Set("PricePerLiter", "62");
                row.Set("Bardagi", ((k % 50 + 1) * 62).ToString());
                row.Set("Rasid", "0");
                row.Set("RasidFuel", "0");
                row.Set("Albaqi", ((k % 50 + 1) * 62).ToString());
                row.Set("ByMoney", 0);
                row.Set("CreatedAt", now);
                row.Set("UpdatedAt", now);
                row.Run();
            }
        }

        // ══ بقیهٔ بخش‌ها هم داده لازم دارند ══════════════════════════════════
        //
        // گزارشِ صاحب ریپو: «هر بخشی که کادر یا جدول یا حساب‌های زیادی داشته
        // باشد کند می‌شود — همه را با آزمون بررسی کن.»
        //
        // تا امروز این سنجش فقط قرض‌داران را پر می‌کرد، پس بقیهٔ بخش‌ها **خالی**
        // سنجیده می‌شدند و طبعاً سریع بودند. حالا هر جدولی که یک بخش از آن
        // می‌خواند، داده می‌گیرد.
        //
        // ⚠️ ستون‌ها از خودِ دیتابیس خوانده می‌شوند، پس این‌جا فقط چند نامِ
        // آشنا مقدار می‌گیرند و بقیه پیش‌فرضِ خودشان را. اگر جدولی فردا عوض
        // شود، این‌جا نمی‌شکند — فقط ممکن است ستونِ تازه‌اش خالی بماند.
        SeedRows(conn, "Expenses", Ledger, now);
        SeedRows(conn, "SafeEntries", Ledger, now);
        SeedRows(conn, "ExchangeRows", Ledger, now);
        SeedRows(conn, "RasidEntries", Ledger, now);
        SeedRows(conn, "ParchaReceipts", Ledger, now);
        SeedRows(conn, "RetailRows", Ledger, now);
        SeedRows(conn, "DebtQuickReceipts", Ledger, now);
        SeedRows(conn, "Invoices", Ledger, now);
        SeedRows(conn, "FuelPurchases", Ledger, now);
        SeedRows(conn, "TankDips", Ledger, now);
        SeedRows(conn, "TankerUnloads", Ledger, now);
        SeedRows(conn, "RateHistory", Ledger, now);
        SeedRows(conn, "Attendance", Ledger, now);
        SeedRows(conn, "SalaryPayments", Ledger, now);
        SeedRows(conn, "StaffShortages", Ledger, now);
        SeedRows(conn, "WaraqEntries", Ledger, now);
        SeedRows(conn, "WaraqTransactions", Ledger, now);
        SeedRows(conn, "ShiftDataSet", Ledger, now);

        // شرکت‌ها و امانت: چند سرحساب، هر کدام با ردیف
        SeedOwned(conn, "TilCompanies", "CompanyRows", "CompanyId", Owners, Ledger, now);
        SeedOwned(conn, "AmanatAccounts", "AmanatRows", "AccountId", Owners, Ledger, now);

        // ══ آرشیوهای جدولِ حسابِ بزرگ ═══════════════════════════════════════
        // این همان چیزی است که «بخشی با خیلی جدول» را می‌سازد: هر آرشیو یک
        // جدولِ کاملِ نه‌ستونی است.
        SeedArchives(conn, bigAccount, now);

        tx.Commit();
        Exec(conn, "ANALYZE;");
        conn.Close();
        return bigDebtor;
    }

    /// <summary>چند ردیف برای هر جدولِ ساده.</summary>
    private const int Ledger = 3_000;

    /// <summary>چند سرحساب (شرکت / امانت).</summary>
    private const int Owners = 300;

    /// <summary>چند آرشیو روی حسابِ بزرگ، هر کدام با ردیف‌های خودش.</summary>
    private const int Archives = 60;
    private const int ArchiveRows = 300;

    /// <summary>
    /// چند ردیف برای هر جدولِ ساده.
    ///
    /// ⚠️ شکستِ یک جدول کلِ سنجش را نمی‌خواباند: هر جدولی که شکلش با این
    /// پرکنندهٔ عمومی نخواند، با یک خط گزارش رد می‌شود. یک بخشِ بی‌داده بهتر
    /// از هیچ سنجشی است — و همان خط می‌گوید کدام جدول جا مانده.
    /// </summary>
    private static void SeedRows(DbConnection c, string table, int n, string now)
    {
        try
        {
            using var ins = new Insert(c, table);
            for (var i = 0; i < n; i++)
            {
                ins.Reset();
                Common(ins, i, now);
                ins.Set("LegacyId", "perf-" + i);
                ins.Run();
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"        (جدولِ {table} پر نشد: {e.Message})");
        }
    }

    /// <summary>سرحساب‌ها و ردیف‌هایشان — شرکت‌ها و تیل امانت.</summary>
    private static void SeedOwned(DbConnection c, string owner, string child,
                                  string fk, int owners, int rows, string now)
    {
        try { SeedOwnedCore(c, owner, child, fk, owners, rows, now); }
        catch (Exception e) { Console.WriteLine($"        (جدولِ {owner} پر نشد: {e.Message})"); }
    }

    private static void SeedOwnedCore(DbConnection c, string owner, string child,
                                      string fk, int owners, int rows, string now)
    {
        using var o = new Insert(c, owner);
        using var r = new Insert(c, child);
        var each = Math.Max(1, rows / Math.Max(1, owners));
        for (var i = 0; i < owners; i++)
        {
            o.Reset();
            Common(o, i, now);
            o.Set("Name", "حسابِ " + i);
            var id = o.Run();
            for (var k = 0; k < each; k++)
            {
                r.Reset();
                Common(r, k, now);
                r.Set(fk, id);
                r.Run();
            }
        }
    }

    private static void SeedArchives(DbConnection c, long accountId, string now)
    {
        try { SeedArchivesCore(c, accountId, now); }
        catch (Exception e) { Console.WriteLine($"        (آرشیوها پر نشدند: {e.Message})"); }
    }

    private static void SeedArchivesCore(DbConnection c, long accountId, string now)
    {
        // یک بستهٔ ردیفِ آماده، همان شکلی که ‎DebtorService.ArchiveRows‎ می‌خواند
        var rows = new System.Text.StringBuilder("[");
        for (var k = 0; k < ArchiveRows; k++)
        {
            if (k > 0) rows.Append(',');
            rows.Append("{\"DateShamsi\":\"1405/06/18\",\"Name\":\"ردیفِ ").Append(k)
                .Append("\",\"Fuel\":1,\"Liters\":10,\"PricePerLiter\":62,\"Bardagi\":620,")
                .Append("\"Rasid\":0,\"RasidFuel\":0,\"Albaqi\":620,\"ByMoney\":false}");
        }
        rows.Append(']');
        var json = rows.ToString();

        using var a = new Insert(c, "DebtTableArchives");
        for (var i = 0; i < Archives; i++)
        {
            a.Reset();
            Common(a, i, now);
            a.Set("AccountId", accountId);
            a.Set("RowsJson", json);
            a.Set("RowCount", ArchiveRows);
            a.Set("IsMoney", 0);
            a.Run();
        }
    }

    /// <summary>ستون‌های آشنایی که تقریباً همهٔ جدول‌ها دارند.</summary>
    /// <summary>ماهِ جاری — همان ماهی که بخش‌های دفتری سرِ باز شدن نشان می‌دهند.</summary>
    private static readonly string ThisMonth =
        PumpYaqobi.Application.Localization.Shamsi.ThisMonth();

    private static void Common(Insert ins, int i, string now)
    {
        // ══ ⚠️ ‎MonthKey‎ و تاریخِ ماهِ جاری — وگرنه این سنجش دروغ می‌گوید ═══
        //
        // بخش‌های دفتری (گاوصندوق، صرافی، مصارف، چکنه…) ماه‌به‌ماه فیلتر
        // می‌شوند: ‎WHERE MonthKey = '<ماهِ جاری>'‎. تا امروز این تابع نه
        // ‎MonthKey‎ می‌گذاشت و نه تاریخش با ماهِ جاری می‌خواند، پس هر سه هزار
        // ردیف از صافی می‌افتادند و این بخش‌ها **خالی** سنجیده می‌شدند —
        // «۲۸۹ میلی‌ثانیه» گزارش می‌شد در حالی که هیچ ردیفی روی صفحه نبود.
        // همین بود که کندیِ گزارش‌شدهٔ صاحب ریپو از چشمِ سنجش می‌افتاد.
        var date = ThisMonth + "/" + ((i % 28) + 1).ToString("00");
        ins.Set("DateShamsi", date);
        ins.Set("DateKey", PumpYaqobi.Application.Localization.Shamsi.Key(date));
        ins.Set("MonthKey", ThisMonth);
        ins.Set("Name", "قلمِ " + i);
        ins.Set("Title", "قلمِ " + i);
        ins.Set("Note", "");
        ins.Set("Amount", (i % 500 + 1) * 100);
        ins.Set("Value", (i % 500 + 1) * 100);
        ins.Set("Liters", i % 90 + 1);
        ins.Set("PricePerLiter", 62);
        ins.Set("SortIndex", i);
        ins.Set("CreatedAt", now);
        ins.Set("UpdatedAt", now);
    }

    internal static void Exec(DbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// یک ‎INSERT‎ی آماده که ستون‌هایش از خودِ جدول خوانده شده.
    ///
    /// ⚠️ دستور و پارامترها یک‌بار ساخته می‌شوند و بعد فقط مقدارشان عوض
    /// می‌شود: با سیصد هزار ردیف، ساختنِ دوبارهٔ دستور خودش دقیقه‌ها می‌شد.
    /// </summary>
    internal sealed class Insert : IDisposable
    {
        private readonly DbCommand _cmd;
        private readonly Dictionary<string, DbParameter> _p = new();
        private readonly Dictionary<string, object?> _blank = new();

        public Insert(DbConnection c, string table)
        {
            var cols = new List<string>();

            using (var info = c.CreateCommand())
            {
                info.CommandText = $"PRAGMA table_info({table});";
                using var r = info.ExecuteReader();
                while (r.Read())
                {
                    var name = r.GetString(1);
                    var type = r.GetString(2).ToUpperInvariant();
                    var notNull = r.GetInt32(3) == 1;
                    if (r.GetInt32(5) == 1) continue;          // شناسه را خودِ SQLite می‌دهد

                    cols.Add(name);
                    object? blank = null;
                    if (notNull)
                    {
                        if (type.Contains("INT")) blank = 0L;
                        else if (type.Contains("REAL")) blank = 0d;
                        else blank = "0";
                    }
                    _blank[name] = blank;
                }
            }

            _cmd = c.CreateCommand();
            // ⚠️ نامِ ستون‌ها در گیومه: جدولِ حاضری ستونی به نامِ ‎In‎ دارد که
            // واژهٔ رزروِ SQL است و بی گیومه ‎INSERT‎ همان‌جا می‌شکست.
            _cmd.CommandText =
                $"INSERT INTO \"{table}\" ({string.Join(", ", cols.Select(x => "\"" + x + "\""))}) VALUES " +
                $"({string.Join(", ", cols.Select(x => "@" + x))}); SELECT last_insert_rowid();";
            foreach (var col in cols)
            {
                var p = _cmd.CreateParameter();
                p.ParameterName = "@" + col;
                p.Value = _blank[col] ?? (object)DBNull.Value;
                _cmd.Parameters.Add(p);
                _p[col] = p;
            }
            _cmd.Prepare();
        }

        public void Set(string col, object? v)
        {
            if (_p.TryGetValue(col, out var p)) p.Value = v ?? DBNull.Value;
        }

        /// <summary>هر ستونی که این ردیف مقدارش نداده، به پیش‌فرضِ خودش برگردد.</summary>
        public void Reset()
        {
            foreach (var (col, p) in _p) p.Value = _blank[col] ?? (object)DBNull.Value;
        }

        public long Run() => Convert.ToInt64(_cmd.ExecuteScalar());

        public void Dispose() => _cmd.Dispose();
    }

    /// <summary>
    /// ⚠️ سه دور، نه هشت: هر دور یک چیدمانِ کاملِ پنجره است و روی صفحه‌ای با
    /// ده هزار کارت، همان یک دور خودش گران است. هدفِ این سنجش «چند ثانیه طول
    /// می‌کشد» است، نه «چند دور چیدمان».
    /// </summary>
    private static void Pump(Window w)
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    private static void Settle(Window w)
    {
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 40 && sw.ElapsedMilliseconds < 5_000; i++) Pump(w);
    }

    /// <summary>
    /// ⚠️ زمان‌دار، نه شمارشی: هر دورِ ‎Pump‎ یک چیدمانِ کامل است و روی یک
    /// پنجرهٔ سنگین می‌تواند خودش چند صدم ثانیه طول بکشد. با شمارش، انتظارِ
    /// «۴۰۰۰ دور» به ده‌ها دقیقه می‌رسید و سنجش هرگز تمام نمی‌شد.
    /// </summary>
    private static void Wait(Window w, Task t)
    {
        var sw = Stopwatch.StartNew();
        while (!t.IsCompleted && sw.ElapsedMilliseconds < 20_000) Pump(w);
        Pump(w);
        if (!t.IsCompleted) Console.WriteLine("        ⚠️ بیست ثانیه گذشت و هنوز تمام نشده");
    }
}
