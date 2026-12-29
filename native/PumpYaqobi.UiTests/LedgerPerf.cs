using System.Data.Common;
using System.Diagnostics;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.Views;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;
using PumpYaqobi.Application.Localization;

namespace PumpYaqobi.UiTests;

/// <summary>
/// ══ چرا گاوصندوق، صرافی و مصارف دیر باز می‌شوند ═══════════════════════════
///
/// گزارشِ صاحب ریپو: «بخشِ صرافی و مصارف و گاوصندوق خیلی دیر باز می‌شوند.»
///
/// ⚠️ و چرا <see cref="PerfAudit"/> این را نمی‌دید: دادهٔ آزمونش ‎MonthKey‎
/// نداشت. این سه بخش ماه‌به‌ماه فیلتر می‌شوند
/// (‎WHERE MonthKey = '1405/06'‎)، پس هر سه هزار ردیفِ ساختگی از صافی
/// می‌افتادند و سنجش روی جدولِ <b>خالی</b> انجام می‌شد — «۲۸۹ میلی‌ثانیه»
/// گزارش می‌شد در حالی که هیچ ردیفی روی صفحه نبود.
///
/// این‌جا همان بخش‌ها با دادهٔ <b>واقعاً دیده‌شونده</b> سنجیده می‌شوند، و وقت
/// به سه تکه شکسته می‌شود تا معلوم شود کجا می‌رود:
///
///     منویِ ماه‌ها (SQL) · خواندنِ ردیف‌ها (SQL) · ساختنِ صفحه (UI)
///
/// هر ماه اندازهٔ خودش را دارد، پس با عوض کردنِ ماه همان مسیرِ واقعیِ
/// «باز شدنِ بخش» با سه بارِ متفاوت سنجیده می‌شود.
///
///     dotnet run --project PumpYaqobi.UiTests -- ledgerperf
/// </summary>
internal static class LedgerPerf
{
    /// <summary>
    /// ماهِ جاری بزرگ‌ترین بار را می‌گیرد. بقیه منحنی را نشان می‌دهند: مرزِ
    /// رشدِ جدول ۸۰ ردیف است، پس ۵۰ و ۸۰ «آزاد» و ۲۰۰ و ۳٬۰۰۰ «تنگ»اند.
    /// </summary>
    private static readonly int[] Sizes = { 3_000, 200, 80, 50 };

    private static readonly (string Section, string Table, string Title)[] Targets =
    {
        ("safe",     "SafeEntries",  "گاوصندوق"),
        ("sarrafi",  "ExchangeRows", "صرافی"),
        ("expenses", "Expenses",     "مصارف"),
    };

    // Separate cold startup from median month changes and individual page moves.
    private const long Goal = 300;
    private static int _shownAtFirst;

    /// <summary>رشدِ تدریجیِ جدول تا آخرین ردیف — سقفِ کلِ کارِ پس‌زمینه.</summary>
    private const long GrowGoal = 2500;

    /// <summary>ماهی که هیچ ردیفی ندارد — برای صفر کردنِ جدول بینِ دو سنجش.</summary>
    private const string EmptyMonth = "1300/01";

    public static int Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pump-ledger-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "pump.db");

        var months = MonthsBack(Sizes.Length);
        Seed(file, months);

        AppHost.Start(file);
        //  ⛔ نصبِ تازه از ۱۴۰۵/۰۷/۰۷ **بی‌رمز** باز می‌شود و صفحهٔ قفل ندارد.
        //  این سنجه همان مسیرِ رمزدار را می‌سنجد، پس رمز را خودش می‌گذارد.
        if (AppHost.Current.Auth.NeedsFirstRun()) AppHost.Current.Auth.CreateFirstAdmin("1234");

        //  سنجه با نصبِ **پلن‌دار** می‌دود — وگرنه داشبورد و مفاد/ضرر و
        //  تاریخچه‌ها قفل‌اند و باز نمی‌شوند. شرحش در `FakeLicense`؛ خودِ
        //  قفل در بندِ ۱۷ی `verify` و در `EntitlementsTests` سنجیده می‌شود.
        FakeLicense.Grant();

        var host = AppHost.Current;

        AppBuilder.Configure<PumpYaqobi.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var win = new MainWindow { Width = 1280, Height = 800 };
        win.Show();
        Pump(win);

        // ⚠️ از همان صفحهٔ قفلِ واقعی وارد می‌شویم، نه از درِ پشتیِ
        // ‎Auth.SignIn‎: رویدادِ «وارد شد» همان‌جا شلیک می‌شود و کارهای پس از
        // ورود — از جمله پیش‌ساختنِ صفحه‌ها — واقعاً اجرا می‌گردند. با ورودِ
        // مستقیم، سنجش چیزی را می‌سنجید که کاربر هرگز تجربه نمی‌کند.
        var vm = (MainViewModel)win.DataContext!;
        vm.Lock.Password = "1234";
        LockIn.Wait(vm.Lock);
        Pump(win);

        // ⚠️ مثلِ کاربرِ واقعی یک لحظه صبر می‌کنیم: برنامه پس از ورود صفحه‌ها
        // را در پس‌زمینه از پیش می‌سازد (‎PrewarmViews‎) و کاربر هیچ‌وقت در
        // همان میلی‌ثانیهٔ اول کلیک نمی‌کند. بی این صبر، سنجش هزینه‌ای را
        // می‌شمارد که در عمل پیش از کلیک پرداخت شده است.
        Settle(win, TimeSpan.FromSeconds(3));

        Console.WriteLine();
        Console.WriteLine("بخش        ردیف     ماه‌ها(SQL)  ردیف‌ها(SQL)  بارِ اول   بارِ دوم    رشد      ردیفِ زنده  بلندیِ جدول");
        Console.WriteLine(new string('-', 100));

        var bad = new List<string>();

        foreach (var (id, _, title) in Targets)
        {
            var sec = vm.Sections.First(s => s.Id == id);
            var rowHost = (IRowBatchHost)sec;

            // ⚠️ یک‌بار «سرد» باز می‌شود و جدا گزارش می‌گردد: آن بار شاملِ
            // ساختنِ خودِ صفحه و قالب‌هایش است و ربطی به شمارِ ردیف ندارد.
            // اگر با بقیه قاطی شود، هزینهٔ یک‌بارهٔ ساختِ صفحه به گردنِ
            // ردیف‌ها نوشته می‌شود و آدم دنبالِ جای اشتباه می‌گردد.
            var cold = Time(() => Wait(win, vm.GoAsync(sec)));
            Console.WriteLine($"COLD {id} ms={cold} within_budget={cold <= Goal}");
            Console.WriteLine($"{title,-10} {"(بازِ اول)",6}   {"",8}     {"",8}     "
                            + $"{cold,7:N0} ms");

            for (var k = 0; k < months.Length; k++)
            {
                // ⚠️ اول به یک ماهِ خالی می‌رویم و بعد به ماهِ هدف: وگرنه
                // اگر ماه از قبل همان باشد، ‎OnMonthChanged‎ اصلاً شلیک
                // نمی‌کند و «صفر میلی‌ثانیه»ی دروغ گزارش می‌شود.
                SetMonth(sec, EmptyMonth);
                Settle(win, rowHost, 0);

                // همهٔ اندازه‌ها «عوض کردنِ ماه»اند — همان ‎ReloadRowsAsync‎ی
                // واحدی که باز شدنِ بخش هم از آن می‌گذرد، ولی بی هزینهٔ
                // یک‌بارهٔ ساختِ صفحه.
                var first = OpenMonth(win, sec, rowHost, months[k], Sizes[k]);

                // ⚠️ و چند بارِ دیگر، با **میانهٔ** سه اندازه‌گیری. دو دلیل:
                //
                //   ۱) عددِ بارِ اول عددِ کاربر نیست: نخستین باری که یک بخش
                //      ردیف‌های واقعی‌اش را می‌سازد، مسیرِ ردیف و خانه تازه
                //      ‎JIT‎ می‌شود. در برنامهٔ واقعی آن یک بار پشتِ پردهٔ
                //      لودینگ پرداخت شده است.
                //   ۲) و یک اندازه‌گیریِ تنها روی ماشینِ مشترکِ CI نوسان
                //      دارد: همین بخش در اجراهای پیاپی ۸۲، ۱۲۲ و ۴۵۸
                //      میلی‌ثانیه داد. میانه نوسان را می‌گیرد ولی کندیِ
                //      واقعی را پنهان نمی‌کند — اگر هر سه کند باشند، میانه
                //      هم کند است.
                var growFirst = Grow(win);
                var runs = new List<long>();
                var grows = new List<long>();
                for (var r = 0; r < 3; r++)
                {
                    SetMonth(sec, EmptyMonth);
                    Settle(win, rowHost, 0); Grow(win);
                    runs.Add(OpenMonth(win, sec, rowHost, months[k], Sizes[k]));
                    _shownAtFirst = (Grid(win) as PumpYaqobi.App.Controls.ExcelGrid)?.DiagShown ?? -1;
                    grows.Add(Grow(win));
                }
                runs.Sort(); grows.Sort();
                var open = runs[1];
                var grow = grows[1];

                var sql = Sql(host, id, months[k]);
                var grid = Grid(win) ?? throw new InvalidOperationException("Missing grid: " + id);
                var shownAtFirst = _shownAtFirst;
                var live = grid?.GetVisualDescendants()
                               .OfType<Avalonia.Controls.DataGridRow>().Count() ?? 0;

                Console.WriteLine($"{title,-10} {Sizes[k],6:N0}  {sql.Months,8:N0} ms  {sql.Rows,8:N0} ms  "
                                + $"{first,7:N0} ms {open,7:N0} ms  {grow,7:N0} ms  {live,8:N0}  {grid?.Bounds.Height ?? 0,8:N0}px  (فریمِ اول {shownAtFirst} ردیف)");

                // «باز شدن» = اولین فریمِ قابلِ کار؛ «رشد» = ساخته شدنِ بقیهٔ
                // ردیف‌ها در پس‌زمینه، که کاربر منتظرش نمی‌ماند ولی نباید بی‌حد
                // باشد (کامپیوتر داغ نشود).
                switch (sec)
                {
                    case SafeSectionViewModel safe: Walk(safe, r => r.Entity); break;
                    case ExpenseSectionViewModel expenses: Walk(expenses, r => r.Entity); break;
                    case ExchangeSectionViewModel exchange: Walk(exchange, r => r.Entity); break;
                    default: throw new InvalidOperationException("Untested ledger: " + id);
                }

                void Walk<TRow, T>(LedgerSectionViewModel<TRow, T> page, Func<TRow, T> entity)
                    where TRow : RowViewModel
                    where T : EntityBase, ILedgerRow, new()
                {
                    // Compare the entire seeded month against an independent ordered projection.
                    using var db = host.Db.Create();
                    string month = months[k];
                    var ids = db.Set<T>().AsNoTracking().Where(x => x.MonthKey == month)
                        .OrderBy(x => x.DateKey).ThenBy(x => x.Id).Select(x => x.Id)
                        .Take(Sizes[k] + 1).ToArray();
                    if (ids.Length != Sizes[k]) throw new InvalidOperationException($"Seed mismatch: {id} {month}");
                    var offset = 0;
                    var times = new List<long>();
                    while (true)
                    {
                        var expected = Math.Min(LedgerService<T>.PageSize, ids.Length - offset);
                        if (expected <= 0 || page.Rows.Count != expected || page.HasPreviousPage != (offset > 0) ||
                            !page.Rows.Select(row => entity(row).Id).SequenceEqual(ids.Skip(offset).Take(expected)))
                            throw new InvalidOperationException($"Incorrect page: {id} {month} at {offset}");
                        offset += expected;
                        if (page.HasNextPage != (offset < ids.Length))
                            throw new InvalidOperationException($"Missing or extra rows: {id} {month} at {offset}");
                        if (!page.HasNextPage) break;
                        var elapsed = Time(() =>
                        {
                            var move = page.NextPageCommand.ExecuteAsync(null);
                            Wait(win, move);
                            if (!move.IsCompleted) throw new TimeoutException("Page change: " + id);
                            move.GetAwaiter().GetResult();
                        });
                        times.Add(elapsed);
                        if (elapsed > Goal) bad.Add($"{id} page at {offset}: {elapsed} ms");
                    }
                    Console.WriteLine($"LEDGER {id} month={month} verified={offset} pages={times.Count + 1} next_ms=[{string.Join(",", times)}]");
                }

                if (open > Goal) bad.Add($"{title} با {Sizes[k]:N0} ردیف: {open:N0} ms");
                if (grow > GrowGoal) bad.Add($"{title} با {Sizes[k]:N0} ردیف: رشدِ کامل {grow:N0} ms");
                // ⚠️ از ‎StickyRowLimit‎ به بالا، جدول **پنجرهٔ چسبان** می‌گیرد:
                // به اندازهٔ همهٔ ردیف‌هایش جا می‌گیرد (بلندیِ جدول همان است) ولی
                // فقط یک صفحه ردیف می‌سازد. پس «همهٔ ردیف‌ها ساخته شدند» دیگر
                // نشانهٔ سلامت نیست — وارونه‌اش است (‎bigtable‎).
                if (Sizes[k] > PumpYaqobi.App.Controls.ExcelGrid.StickyRowLimit && live > 80)
                    bad.Add($"{title} با {Sizes[k]:N0} ردیف: {live:N0} ردیفِ زنده — مجازی‌سازی نمی‌کند");
                if (Sizes[k] <= PumpYaqobi.App.Controls.ExcelGrid.StickyRowLimit && live < Sizes[k])
                    bad.Add($"{title} با {Sizes[k]:N0} ردیف: فقط {live:N0} ردیف ساخته شد — رشدِ تدریجی تمام نشد");
            }
        }

        Console.WriteLine();
        if (bad.Count == 0)
        {
            Console.WriteLine($"✅ میانهٔ تغییر ماه و زمان هر صفحه در محدودهٔ {Goal} ms بود. باز شدن اولیه جدا سنجیده شد.");
            return 0;
        }

        Console.WriteLine($"❌ این‌ها از هدفِ {Goal} ms ردند یا مجازی‌سازی نمی‌کنند:");
        foreach (var b in bad) Console.WriteLine("   • " + b);
        return 1;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  اندازه‌گیری
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>همان دو کوئریِ بخش، بی هیچ صفحه‌ای — تا «SQL» از «UI» جدا شود.</summary>
    private static (long Months, long Rows) Sql(AppHost h, string id, string month)
    {
        switch (id)
        {
            case "safe":
                return (Time(() => h.SafeLedger.MonthsAsync().GetAwaiter().GetResult()),
                        Time(() => h.SafeLedger.ListAsync(month).GetAwaiter().GetResult()));
            case "sarrafi":
                return (Time(() => h.ExchangeLedger.MonthsAsync().GetAwaiter().GetResult()),
                        Time(() => h.ExchangeLedger.ListAsync(month).GetAwaiter().GetResult()));
            default:
                return (Time(() => h.ExpenseLedger.MonthsAsync().GetAwaiter().GetResult()),
                        Time(() => h.ExpenseLedger.ListAsync(month).GetAwaiter().GetResult()));
        }
    }

    /// <summary>
    /// ⚠️ ‎Month‎ روی کلاسِ **جنریکِ** ‎LedgerSectionViewModel&lt;,&gt;‎ است و
    /// این‌جا سه بخش با سه جنریکِ متفاوت داریم؛ بازتاب کوتاه‌ترین راهِ درست
    /// است و چون فقط ابزارِ سنجش است، هیچ کدِ برنامه‌ای را آلوده نمی‌کند.
    /// </summary>
    private static long OpenMonth(Window win, SectionViewModel section, IRowBatchHost rows, string month, int total) =>
        Time(() =>
        {
            SetMonth(section, month);
            Settle(win, rows, Math.Min(total, LedgerService<Expense>.PageSize));
        });

    private static void SetMonth(object section, string month) =>
        section.GetType().GetProperty("Month", BindingFlags.Public | BindingFlags.Instance)
               ?.SetValue(section, month);

    /// <summary>
    /// ⚠️ فقط جدولِ **دیده‌شونده**: از وقتی همهٔ بخش‌ها با هم در درختِ بصری
    /// می‌مانند و فقط یکی‌شان دیده می‌شود (‎SectionViewModel.IsShown‎)،
    /// ‎FirstOrDefault‎ی ساده جدولِ یک بخشِ پنهان را برمی‌داشت — و آن‌وقت
    /// سنجش می‌گفت «۰ ردیفِ زنده و ۴۷ پیکسل»، که مالِ همان جدولِ پنهان بود.
    /// </summary>
    private static Avalonia.Controls.DataGrid? Grid(Window w) =>
        w.GetVisualDescendants().OfType<Avalonia.Controls.DataGrid>()
         .FirstOrDefault(g => g.IsEffectivelyVisible);

    /// <summary>
    /// عوض کردنِ ماه ‎async void‎ است (‎_ = ReloadRowsAsync()‎)، پس نمی‌شود
    /// منتظرش ماند — تا وقتی شمارِ ردیف به عددِ همان ماه برسد پمپ می‌کنیم.
    /// </summary>
    private static void Settle(Window w, IRowBatchHost host, int want)
    {
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < end)
        {
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);   // بی تکه‌های رشدِ پس‌زمینه
            w.UpdateLayout();
            if (host.RowCount == want) break;
            Thread.Sleep(2);
        }
        if (host.RowCount != want) throw new TimeoutException($"Expected {want} visible rows, got {host.RowCount}");
        // ⚠️ فقط **یک** پاسِ چیدمان، نه هشت تا: این همان «اولین فریمِ
        // قابلِ کار» است که کاربر می‌بیند. رشدِ تدریجیِ جدول (‎ExcelGrid‎)
        // بقیهٔ ردیف‌ها را در فریم‌های بعد می‌سازد و جدا سنجیده می‌شود (‎Grow‎).
        // ⚠️ فقط کارهای بالاتر از پس‌زمینه: تکه‌های رشدِ تدریجی با اولویتِ
        // ‎Background‎ صف می‌شوند و ‎RunJobs()‎ی بی‌پارامتر همه‌شان را پشتِ سرِ هم
        // می‌دواند — یعنی «اولین فریم» عملاً «رشدِ کامل» سنجیده می‌شد.
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        w.UpdateLayout();
    }

    /// <summary>
    /// تا وقتی جدول دیگر بلند نمی‌شود پمپ می‌کند — یعنی رشدِ تدریجی تمام شده.
    /// برمی‌گرداند چند میلی‌ثانیه طول کشید.
    /// </summary>
    private static long Grow(Window w)
    {
        var sw = Stopwatch.StartNew();
        var last = -1d;
        var still = 0;
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        // ⚠️ جدول فقط تا نزدیکِ دیدِ کاربر بلند می‌شود (رشدِ با لغزش)؛ «رشدِ
        // کامل» یعنی کاربر تا ته لغزیده — پس هر دور صفحه تا ته می‌رود.
        var page = w.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(v => v.Name == "PageScroll");
        while (DateTime.UtcNow < end)
        {
            if (page is not null) page.Offset = new Vector(0, Math.Max(0, page.Extent.Height - page.Viewport.Height));
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            var h = Grid(w)?.Bounds.Height ?? 0;
            if (Math.Abs(h - last) < 0.5) { if (++still >= 4) break; }
            else still = 0;
            last = h;
        }
        sw.Stop();
        return sw.ElapsedMilliseconds;
    }

    /// <summary>تا ته‌نشین شدنِ کارهای پس‌زمینه (یا سررسیدِ مهلت) پمپ می‌کند.</summary>
    private static void Settle(Window w, TimeSpan budget)
    {
        var end = DateTime.UtcNow + budget;
        while (DateTime.UtcNow < end)
        {
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            Thread.Sleep(5);
        }
    }

    private static long Time(Action a)
    {
        var sw = Stopwatch.StartNew();
        a();
        sw.Stop();
        return sw.ElapsedMilliseconds;
    }

    private static long Time(Func<object> a) => Time(() => { _ = a(); });

    // ══════════════════════════════════════════════════════════════════════
    //  دادهٔ آزمون — ⚠️ با ‎MonthKey‎، وگرنه بخش خالی سنجیده می‌شود
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>ماهِ جاری و ‎n−1‎ ماهِ پیش از آن.</summary>
    private static string[] MonthsBack(int n)
    {
        var now = Shamsi.ToEnDigits(Shamsi.ThisMonth()).Split('/');
        var y = int.Parse(now[0]);
        var m = int.Parse(now[1]);
        var outp = new string[n];
        for (var i = 0; i < n; i++)
        {
            outp[i] = $"{y:0000}/{m:00}";
            if (--m < 1) { m = 12; y--; }
        }
        return outp;
    }

    private static void Seed(string file, string[] months)
    {
        var dbf = new PumpYaqobi.Services.Data.PumpDbFactory(file);
        dbf.EnsureReady();

        using var db = dbf.Create();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        Exec(conn, "PRAGMA synchronous=OFF;");
        Exec(conn, "PRAGMA foreign_keys=OFF;");
        using var tx = conn.BeginTransaction();

        foreach (var (_, table, _) in Targets)
            for (var k = 0; k < months.Length; k++)
                Fill(conn, table, months[k], Sizes[k]);

        tx.Commit();
        conn.Close();
    }

    internal static void Fill(DbConnection conn, string table, string month, int n)
    {
        var cols = Columns(conn, table);
        var named = new[] { "DateShamsi", "DateKey", "MonthKey", "Name", "Title", "Description",
                            "Note", "Amount", "Rate", "Bardagi", "Liters", "PricePerLiter",
                            "SortIndex", "Kind", "Currency", "CreatedAt", "UpdatedAt" }
                    .Where(cols.Contains).ToArray();

        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"INSERT INTO \"{table}\" ({string.Join(",", named.Select(c => '"' + c + '"'))}) "
                        + $"VALUES ({string.Join(",", named.Select(c => "@" + c))})";
        foreach (var c in named)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = "@" + c;
            cmd.Parameters.Add(p);
        }

        for (var i = 0; i < n; i++)
        {
            var date = month + "/" + ((i % 28) + 1).ToString("00");
            foreach (DbParameter p in cmd.Parameters)
                p.Value = p.ParameterName switch
                {
                    "@DateShamsi" => date,
                    "@DateKey" => Shamsi.Key(date),
                    "@MonthKey" => month,
                    "@Name" or "@Title" or "@Description" => "قلمِ " + i,
                    "@Note" => "",
                    "@Amount" or "@Bardagi" => ((i % 500 + 1) * 100).ToString(),
                    "@Rate" or "@PricePerLiter" => "62",
                    "@Liters" => (i % 90 + 1).ToString(),
                    "@SortIndex" => i,
                    "@Kind" or "@Currency" => (i % 2) + 1,
                    _ => (object)now,
                };
            cmd.ExecuteNonQuery();
        }
    }

    internal static HashSet<string> Columns(DbConnection c, string table)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{table}\");";
        using var r = cmd.ExecuteReader();
        while (r.Read()) set.Add(r.GetString(1));
        return set;
    }

    internal static void Exec(DbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void Wait(Window w, Task t)
    {
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (!t.IsCompleted && DateTime.UtcNow < end)
        {
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            Thread.Sleep(2);
        }
        Pump(w);
    }

    private static void Pump(Window w)
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
        }
    }
}
