using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views;
using PumpYaqobi.Application.Localization;

namespace PumpYaqobi.UiTests;

/// <summary>
/// ══ پنج سال کار با برنامه — «ببین چقدر کند می‌شود و چه باگ‌هایی رو می‌کند» ═══
///
/// خواستهٔ صاحب ریپو: «همه را با پنج سال استفاده از اپ تست کن.»
///
/// این سنجش یک دیتابیس می‌سازد که شکلش شکلِ دفترِ واقعیِ یک پمپ بعد از پنج
/// سال است: هر روز چند ردیف در هر دفتر، هر روز یک ورق با دو شیفت، صدها
/// قرض‌دار با ردیف‌هایی که در پنج سال پخش شده‌اند، شرکت‌ها، امانت، خریدها،
/// حاضری… بعد همان پنجرهٔ واقعی باز می‌شود و کارهای روزمره زمان می‌گیرند —
/// نه فقط «باز کردنِ بخش» که بارها سنجیده شده، بلکه رفتن به ماهِ سه سال پیش،
/// باز کردنِ حسابی که پنج سال ردیف دارد، ورقِ پنج سال پیش، تاریخچه‌ها…
///
///     dotnet run --project PumpYaqobi.UiTests -- years
///
/// ریشه‌یابیِ یک کندی (۱۴۰۵/۰۷/۲۲)، بی دوازده دقیقه انتظار:
///     PUMP_YEARS_ONLY=debt,invoices   فقط همین بخش‌ها
///     PUMP_YEARS_REPEAT=3             هر زیربخش چند بارِ دیگر (بارِ دوم: ساختِ صفحه، شمارِ ردیف‌ها)
///     PUMP_YEARS_SETTLED=1            اول کارِ پس‌زمینهٔ «فروشِ ورق‌های قدیم» تمام شود
///     PUMP_YEARS_IDLE=40              و چند ثانیه بی‌کاری (کارهای روزانهٔ پس از ورود)
/// </summary>
internal static class YearsAudit
{
    /// <summary>
    /// چند سال داده — پیش‌فرض پنج (همانی که CI می‌دواند). ‎PUMP_YEARS=10‎ همان
    /// دفتر را ده‌ساله می‌سازد: ردیف‌ها با سال‌ها بزرگ می‌شوند، نه فقط تاریخ‌ها
    /// پخش‌تر (خواستهٔ صاحب ریپو، ۱۴۰۵/۰۷/۱۴: «با ده سال اطلاعات تست کن»).
    /// </summary>
    private static readonly int Years =
        int.TryParse(Environment.GetEnvironmentVariable("PUMP_YEARS"), out var y) && y is >= 1 and <= 20 ? y : 5;
    private const int People = 600;
    private static readonly int RowsPerPerson = 20 * Years;     // پنج سال ⇒ ۶۰ هزار ردیفِ قرض‌دار
    private const int Companies = 15;
    private static readonly int CompanyRows = 80 * Years;
    private const int Amanats = 20;
    private static readonly int AmanatRows = 60 * Years;
    private const int Staff = 8;

    private const long Slow = 1_000;
    private const long Broken = 3_000;

    private static readonly List<(string What, long Ms)> Marks = new();
    private static readonly Stopwatch Budget = Stopwatch.StartNew();
    private static readonly long BudgetMs = 120_000L * Years;
    private static bool _outOfTime;

    private static int ParityBad;
    private static int Sales;

    public static int Run()
    {
        if (Inventory && Console.IsOutputRedirected) Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        if (Environment.GetEnvironmentVariable("PUMP_SCALE_ROWS") is { Length: > 0 } scale &&
            (!int.TryParse(scale, out Sales) || Sales is not (100000 or 200000 or 1000000 or 10000000 or 25000000 or 50000000 or 100000000 or 500000000)))
            throw new ArgumentException("Unsupported PUMP_SCALE_ROWS. Use 100k, 200k, 1M, 10M, 25M, 50M, 100M or 500M as an integer.");
        if (Sales >= 10_000_000)
        {
            // Include WAL, indexes and temporary work, not only the final database.
            long free = new DriveInfo(Path.GetPathRoot(Path.GetTempPath())!).AvailableFreeSpace;
            long reserve = 15L * 1024 * 1024 * 1024 + 768L * Sales;
            Console.WriteLine($"CAPACITY rows={Sales} freeBytes={free} reservedBytes={reserve}");
            if (free < reserve)
            {
                Console.Error.WriteLine("NOT TESTED: insufficient space for an isolated fixture. No records created.");
                return 2;
            }
        }
        var dir = Path.Combine(Path.GetTempPath(), "pump-years-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "pump.db");

        var sw = Stopwatch.StartNew();
        var stats = Seed(file);
        if (Environment.GetEnvironmentVariable("PUMP_ROUTE_AUDIT") != null || Environment.GetEnvironmentVariable("PUMP_QUERY_AUDIT") == "1")
        {
            // The original seed contains exclusively approved invoices. Exercise
            // both filters in the route fixture without changing the years audit.
            using var fixture = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file }.ToString());
            fixture.Open();
            using var seed = fixture.CreateCommand();
            seed.CommandText = "UPDATE Invoices SET Status=1, ApprovedAtUtc=NULL WHERE Id<=1744 AND Id%4=0";
            seed.ExecuteNonQuery();
        }
        sw.Stop();
        // A multi-million-row fixture can take longer to create than the
        // entire UI budget. Keep setup time visible, but time the product
        // separately. Do not change the measured operation thresholds.
        if (Sales > 0) Budget.Restart();
        Console.WriteLine($"{Years} سال داده ساخته شد در {sw.ElapsedMilliseconds:N0} ms — {new FileInfo(file).Length / 1_048_576.0:0.0} MB");
        foreach (var (k, v) in stats) Console.WriteLine($"   {k,-28}{v,10:N0}");

        AppHost.Start(file);

        //  سنجه با نصبِ **پلن‌دار** می‌دود — وگرنه داشبورد و مفاد/ضرر و
        //  تاریخچه‌ها قفل‌اند و باز نمی‌شوند. شرحش در `FakeLicense`؛ خودِ
        //  قفل در بندِ ۱۷ی `verify` و در `EntitlementsTests` سنجیده می‌شود.
        FakeLicense.Grant();

        var host = AppHost.Current;
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        if (Environment.GetEnvironmentVariable("PUMP_QUERY_AUDIT") == "1")
            return QueryAudit(host);

        Console.WriteLine();
        Console.WriteLine("کار                                              زمان");
        Console.WriteLine(new string('-', 58));

        Mark("خواندنِ فهرستِ قرض‌داران (بی صفحه)", () => host.Debtors.ListAsync(false).GetAwaiter().GetResult());
        Mark("جمع‌های همهٔ حساب‌ها (بی صفحه)", () => host.Debtors.CardAccountsAsync(false).GetAwaiter().GetResult());
        if (Sales < 1000000)
            Mark("عکسِ زندهٔ ایستگاه (StationSnapshot)", () => StationSnapshot.BuildAsync(host).GetAwaiter().GetResult());
        else Console.WriteLine("NOT TESTED StationSnapshot: unbounded retail ledger");
        //  ⛔ شورا، الف۳: سنجهٔ برابری روی همین دادهٔ چندساله باید صفر ناجور بدهد
        var parity = new List<PumpYaqobi.Services.Data.ParityMismatch>();
        Mark("سنجهٔ برابری (همهٔ حساب‌ها، فقط خواندن)", () => parity = host.Parity.CheckAsync(fix: false).GetAwaiter().GetResult());
        Console.WriteLine($"   ناجورِ عددهای مشتق: {parity.Count}");
        foreach (var m in parity.Take(5)) Console.WriteLine($"     · حساب {m.AccountId} ردیف {m.RowId} {m.Field}: {m.Stored} ≠ {m.Truth}");
        if (parity.Count > 0) ParityBad = parity.Count;
        Mark("قرض‌های کهنه (همهٔ ردیف‌ها)", () =>
            host.Tools.AgingAsync(PumpYaqobi.Application.Services.AgingFilter.All).GetAwaiter().GetResult());

        AppBuilder.Configure<PumpYaqobi.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var win = new MainWindow { Width = 1440, Height = 900 };
        var vm = (MainViewModel)win.DataContext!;
        Mark("باز شدنِ پنجره", () => { win.Show(); Pump(win); });

        Mark("ورود و لودینگ", () =>
        {
            vm.Lock.Password = "1234";
            LockIn.Wait(vm.Lock);
            var end = DateTime.UtcNow + TimeSpan.FromSeconds(180);
            while (vm.Phase == MainViewModel.AppPhase.Starting && DateTime.UtcNow < end)
            { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); Thread.Sleep(2); }
            Settle(win);
        });

        if (Environment.GetEnvironmentVariable("PUMP_YEARS_SETTLED") == "1")
        {
            var fx = Stopwatch.StartNew();
            var t = AppHost.Current.ShiftWaraqSync.FixOldSalesTask;
            //  ⏳ نشانِ کارِ پس‌زمینه وسطِ همین کارِ واقعی چه می‌گوید (بندِ ۴ِ کندی‌ها)
            if (t is not null)
            {
                var peek = DateTime.UtcNow.AddSeconds(3);
                while (!t.IsCompleted && DateTime.UtcNow < peek) { Pump(win); Thread.Sleep(20); }
                Console.WriteLine($"   نشانِ کارِ پس‌زمینه وسطِ کار: «{vm.BackgroundWorkText}»");
                Wait(win, t, Sales > 0 ? 180_000 : 30_000);
                Pump(win);
                Console.WriteLine($"   و پس از پایان: «{vm.BackgroundWorkText}»");
            }
            var idle = int.TryParse(Environment.GetEnvironmentVariable("PUMP_YEARS_IDLE"), out var ii) ? ii : 0;
            var until = DateTime.UtcNow.AddSeconds(idle);
            while (DateTime.UtcNow < until) { Pump(win); Thread.Sleep(20); }
            Console.WriteLine($"کارِ پس‌زمینهٔ «فروشِ ورق‌های قدیم» تمام شد: {fx.ElapsedMilliseconds}ms · نتیجه {(t?.IsCompleted == true ? t.Result : -99)}");
        }
        var thisMonth = Shamsi.ThisMonth();
        var oldMonth = (int.Parse(thisMonth[..4]) - 3) + "/03";

        // ══ هر بخش و هر زیربخش ═════════════════════════════════════════════
        //  ‎PUMP_YEARS_ONLY=debt,invoices‎ — فقط همین بخش‌ها (برای ریشه‌یابیِ یک کندی، بی دوازده دقیقه انتظار)
        if (Environment.GetEnvironmentVariable("PUMP_ROUTE_AUDIT") is { Length: > 0 } routes)
            return Routes(win, vm, routes);
        if (Environment.GetEnvironmentVariable("PUMP_NAV_AUDIT") == "1")
        {
            // Measure first visits AND returns, including the final layout pass.
            // This is deliberately separate from the full years/scroll scenario.
            int failures = 0;
            for (int pass = 1; pass <= 3; pass++)
            foreach (var section in vm.Sections.ToArray())
            {
                var watch = Stopwatch.StartNew();
                var task = vm.GoAsync(section);
                var dispatch = watch.Elapsed.TotalMilliseconds;
                Wait(win, task, 120_000);
                task.GetAwaiter().GetResult();
                var ready = watch.Elapsed.TotalMilliseconds;
                Settle(win);
                var total = watch.Elapsed.TotalMilliseconds;
                bool mounted = ReferenceEquals(vm.Current, section) && section.IsLoaded;
                if (!mounted || total > 300) failures++;
                int pending = PumpYaqobi.App.Controls.ExcelGrid.ParkPendingCount;
                if (pending > 8) throw new InvalidOperationException("Hidden viewport budget exceeded");
                Console.WriteLine($"VIEWPORTS {section.Id} pass={pass} retained={pending} workingMiB={Process.GetCurrentProcess().WorkingSet64 / 1048576}");
                Console.WriteLine(FormattableString.Invariant($"NAV {section.Id} pass={pass} mounted={mounted} dispatch={dispatch:F2} ready={ready:F2} settled={total:F2}"));
            }
            if (Sales > 0) CheckSales(file);
            PumpYaqobi.App.Controls.ExcelGrid.ParkPendingNow();
            if (PumpYaqobi.App.Controls.ExcelGrid.ParkPendingCount != 0)
                throw new InvalidOperationException("Hidden viewport queue did not drain");
            Console.WriteLine($"NAV-END overBudgetOrNotMounted={failures} parityBad={ParityBad}");
            return failures == 0 && ParityBad == 0 ? 0 : 1;
        }
        var only = (Environment.GetEnvironmentVariable("PUMP_YEARS_ONLY") ?? "")
                   .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var sec in vm.Sections.ToList())
        {
            if (_outOfTime) break;
            if (only.Length > 0 && !only.Contains(sec.Id)) continue;
            Mark("بخشِ " + sec.Id + " — رفتن (داده + اولین چیدمان)", () => Wait(win, vm.GoAsync(sec)));
            Mark("  " + sec.Id + ": ته‌نشین شدنِ چیدمان", () => Settle(win));
            InventoryPage(win, sec.Id, ReferenceEquals(vm.Current, sec));
            if (_outOfTime) break;
            if (Sales > 0) MeasurePage(win, sec.Id);
            Console.WriteLine($"     ({LastPasses} پاس · {GridDiag(win)})");
            foreach (var sub in sec.SubSections.ToList())
            {
                // ⚠️ مثلِ خودِ کاربر: فقط باز کردن، و انتظار برای همان باری که
                // ‎MainViewModel‎ می‌کند — نه یک ‎OnActivatedAsync‎ی اضافه از این‌جا.
                Mark("  زیربخشِ " + sub.Id, () => { sec.ShowSub(sub); Wait(win, vm.LastSubOpen ?? Task.CompletedTask); Settle(win); });
                InventoryPage(win, sec.Id + "/" + sub.Id, ReferenceEquals(vm.Current, sec) && ReferenceEquals(sec.OpenSub, sub));
                if (_outOfTime) break;
                if (Sales > 0) MeasurePage(win, sec.Id + "/" + sub.Id);
                Console.WriteLine($"     ({LastPasses} پاس · {GridDiag(win)})");
                sec.CloseSub();
                Settle(win);
                var reps = int.TryParse(Environment.GetEnvironmentVariable("PUMP_YEARS_REPEAT"), out var rr) ? rr : 1;
                for (var rep = 0; only.Length > 0 && rep < reps; rep++)
                {
                    //  بارِ دوم — بی خواندنِ دوبارهٔ داده (فعال‌سازی رد می‌شود): فقط ساختِ صفحه و چیدمان
                    var v0 = PumpYaqobi.Services.Data.DataVersion.Current;
                    long tw = 0, ts = 0;
                    Mark("  زیربخشِ " + sub.Id + " (بارِ دوم)", () =>
                    {
                        var q = Stopwatch.StartNew();
                        var loads = 0;
                        var grids = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win).OfType<PumpYaqobi.App.Controls.ExcelGrid>().ToList();
                        EventHandler<DataGridRowEventArgs> onLoad = (_, _) => loads++;
                        foreach (var g in grids) g.LoadingRow += onLoad;
                        sec.ShowSub(sub); var tShow = q.ElapsedMilliseconds;
                        var t = vm.LastSubOpen ?? Task.CompletedTask; var pumps = 0; long tDone = -1;
                        while (!t.IsCompleted) { Pump(win); pumps++; }
                        tDone = q.ElapsedMilliseconds;
                        var p1 = Stopwatch.StartNew(); Dispatcher.UIThread.RunJobs(); var rj = p1.ElapsedMilliseconds;
                        win.UpdateLayout(); var ul = p1.ElapsedMilliseconds - rj;
                        Pump(win); tw = q.ElapsedMilliseconds;
                        foreach (var g in grids) g.LoadingRow -= onLoad;
                        Console.WriteLine($"     ({grids.Count} جدول در درخت · {loads} بار ساختِ ردیف)");
                        Console.WriteLine($"     (ShowSub {tShow}ms · کارِ داده تا {tDone}ms در {pumps} پمپ · RunJobs {rj}ms · UpdateLayout {ul}ms)");
                        Settle(win); ts = q.ElapsedMilliseconds - tw;
                    });
                    Console.WriteLine($"     (نسخهٔ داده {v0} ⇒ {PumpYaqobi.Services.Data.DataVersion.Current} · باز شدن {tw}ms · چیدمان {ts}ms)");
                    sec.CloseSub();
                    Settle(win);
                }
            }

            // ماهِ سه سال پیش و برگشت — دفترهای ماهانه
            if (sec.GetType().GetProperty("Month") is { } mp && mp.PropertyType == typeof(string) && mp.CanWrite)
            {
                Mark($"  {sec.Id}: خواندنِ ماهِ {oldMonth} (فقط داده)", () => { mp.SetValue(sec, oldMonth); WaitIdle(); });
                Mark($"  {sec.Id}: چیدمانِ همان ماه", () => Settle(win));
                Console.WriteLine($"     ({LastPasses} پاس · {GridDiag(win)})");
                Mark($"  {sec.Id}: برگشت به ماهِ جاری", () => { mp.SetValue(sec, thisMonth); WaitIdle(); Settle(win); });
            }
        }

        // ══ صفحهٔ اصلی — رفت‌وبرگشت ═══════════════════════════════════════
        var home = vm.Sections.First(s => s.Id == "dashboard");
        var other = vm.Sections.First(s => s.Id == "expenses");
        for (var i = 1; i <= 3; i++)
        {
            Wait(win, vm.GoAsync(other)); Settle(win);
            Mark($"بازگشت به صفحهٔ اصلی (بارِ {i})", () => { Wait(win, vm.GoAsync(home)); Settle(win); });
        }

        // ══ قرض‌داران: حسابی با پنج سال ردیف ═══════════════════════════════
        if (vm.Sections.FirstOrDefault(s => s.Id == "debt") is DebtSectionViewModel debt)
        {
            Wait(win, vm.GoAsync(debt)); Settle(win);
            if (Sales > 0)
            {
                var box = win.GetVisualDescendants().OfType<TextBox>().Single(x =>
                    x.IsEffectivelyVisible && x.DataContext == debt && x.Watermark?.Contains("نام یا شماره") == true);
                box.Focus();
                foreach (var ch in "بزرگ")
                    Mark("TYPE " + ch, () => { win.KeyTextInput(ch.ToString()); Settle(win); });
                if (debt.Search != "بزرگ") throw new InvalidOperationException("Search input lost");
                debt.Search = ""; Settle(win);
            }
            // The comparator also builds this fixture against releases where
            // filtering is synchronous and ReadingCards doesn't exist.
            var reading = debt.GetType().GetProperty("ReadingCards");
            bool IsReading() => reading?.GetValue(debt) is true;
            void FinishSearch()
            {
                var sw = Stopwatch.StartNew();
                while (IsReading() && sw.ElapsedMilliseconds < 30_000)
                {
                    Pump(win);
                    Thread.Sleep(1);
                }
                Pump(win);
                if (IsReading()) throw new TimeoutException("Debtor search did not settle");
            }
            long largeId = 0;
            Mark("جست‌وجوی نام در فهرستِ کارت‌ها", () =>
            {
                debt.Search = "بزرگ"; FinishSearch();
                largeId = debt.Cards.Single(c => c.Name == "قرض‌دارِ بزرگ").Entity.Id;
                debt.Search = ""; FinishSearch();
            });
            long expectedId;
            using (var db = host.Db.Create())
                expectedId = db.Debtors.AsNoTracking().Where(x => !x.IsNoInvoice && x.DeletedAt == null)
                    .OrderBy(x => x.Name).ThenBy(x => x.Phone).ThenBy(x => x.Id)
                    .Select(x => x.Id).Skip(299).First();
            Mark($"باز کردنِ حسابی با {RowsPerPerson * 5:N0} ردیفِ {Years}ساله", () =>
            {
                var open = debt.OpenPersonAsync(largeId);
                Wait(win, open); SettleLong(win);
                if (!debt.PersonOpen || debt.Person?.Entity.Id != largeId ||
                    (debt.Person?.Current?.Rows.Count ?? 0) < RowsPerPerson * 5)
                    throw new InvalidOperationException("Large ledger did not load");
            });
            if (debt.Person?.Current is { } acct && acct.Rows.Count > 0)
            {
                if (Sales > 0) MeasurePage(win, "debt/person");
                Mark($"ویرایشِ یک خانه در جدولِ {acct.Rows.Count:N0} ردیفی", () => { acct.Rows[0].LitersText = "7"; Pump(win); });
                Mark("رسیدِ سربرگ در حسابِ بزرگ", () => { acct.RasidFuelPetrolText = "500"; SettleLong(win); });
            }
            Mark("بستنِ حساب", () => { debt.PersonOpen = false; Pump(win); });
            Mark("باز کردنِ حسابِ معمولی (شمارهٔ ۳۰۰)", () =>
            {
                Wait(win, debt.OpenByNumberAsync(300)); Settle(win);
                if (!debt.PersonOpen || debt.Person?.Entity.Id != expectedId)
                    throw new InvalidOperationException("Card 300 did not open on the expected person");
            });
            Console.WriteLine($"VERIFIED_HEAVY_AND_ORDINAL rows={RowsPerPerson * 5} ordinal=300");
            debt.PersonOpen = false; Pump(win);
        }

        // ══ ورق: امروز و پنج سال پیش ═══════════════════════════════════════
        if (vm.Sections.FirstOrDefault(s => s.Id == "waraq") is WaraqSectionViewModel wq)
        {
            Wait(win, vm.GoAsync(wq));
            Mark("ورق: فهرستِ ورق‌ها", () => { Wait(win, wq.ReloadAsync()); Settle(win); });
            Console.WriteLine($"   ({wq.Sheets.Count:N0} ورق در فهرست)");
            if (wq.Sheets.Count > 0)
            {
                Mark("ورق: باز کردنِ ورقِ امروز", () => { wq.OpenCommand.Execute(wq.Sheets.First()); SettleLong(win); });
                if (wq.Page is { Txns.Count: > 0 } page)
                {
                    if (Sales > 0) MeasurePage(win, "waraq/sheet");
                    var row = page.Txns[0];
                    Mark("ورق: ویرایشِ یک خانه (ثبت در حساب‌ها)", () =>
                    { row.Name = "قرض‌دارِ 5"; row.AmountText = "500"; Wait(win, row.FlushAsync()); });
                }
                Mark("ورق: باز کردنِ ورقِ پنج سال پیش", () => { wq.OpenCommand.Execute(wq.Sheets.Last()); SettleLong(win); });
            }
        }

        // ══ شرکت‌ها و امانت: باز کردنِ یک حساب ════════════════════════════
        if (vm.Sections.OfType<CompanySectionViewModel>().FirstOrDefault() is { } co)
        {
            Wait(win, vm.GoAsync(co)); Settle(win);
            if (co.Cards.Count > 0 && co.GetType().GetProperty("OpenCommand")?.GetValue(co) is System.Windows.Input.ICommand oc)
                Mark($"شرکت: باز کردنِ حسابی با {CompanyRows:N0} ردیف", () => { oc.Execute(co.Cards[0]); SettleLong(win); });
        }
        if (vm.Sections.FirstOrDefault(s => s.Id == "amanat") is AmanatSectionViewModel am)
        {
            Wait(win, vm.GoAsync(am)); Settle(win);
            if (am.Cards.Count > 0 && am.GetType().GetProperty("OpenCommand")?.GetValue(am) is System.Windows.Input.ICommand oc)
                Mark($"امانت: باز کردنِ حسابی با {AmanatRows:N0} ردیف", () => { oc.Execute(am.Cards[0]); SettleLong(win); });
        }

        // ══ تاریخچه‌ها ═════════════════════════════════════════════════════
        if (vm.Sections.FirstOrDefault(s => s.Id == "history") is HistorySectionViewModel hs)
        {
            Wait(win, vm.GoAsync(hs)); Settle(win);
            foreach (var (k, l) in PumpYaqobi.Services.Data.HistoryService.Kinds)
            {
                if (Sales >= 1000000 && k == "chakana")
                {
                    Console.WriteLine("NOT TESTED history/chakana: unbounded retail ledger");
                    continue;
                }
                //  جدا کردنِ «خواندنِ داده» از «ساختنِ صفحه» — تا کندی سرِ جای درستش گفته شود
                var n = 0;
                Mark("  تاریخچه (فقط داده): " + l, () => n = host.History.FeedAsync(k).GetAwaiter().GetResult().Count);
                Console.WriteLine($"     ({n:N0} ردیف)");
                Mark("تاریخچه: " + l, () => { Wait(win, hs.OpenAsync(k)); Settle(win); });
                if (Sales > 0) MeasurePage(win, "history/" + k);
            }
        }

        // ══ تم ═════════════════════════════════════════════════════════════
        // ⚠️ روی همان بخشی که کاربر ایستاده (این‌جا: تاریخچه با فهرستِ بلند)،
        // چون هزینهٔ تعویضِ تم همان درختِ جلوی چشم است، نه صفحه‌های کش‌شده.
        Mark("تعویضِ تم (آبی ⇄ طلایی)", () =>
        {
            Mark("  تم ⇒ طلایی (فقط Apply)", () => PumpYaqobi.App.Themes.ThemeManager.Apply(PumpYaqobi.App.Themes.PumpTheme.Gold));
            Mark("  تم ⇒ طلایی (چیدمان)", () => Pump(win));
            Mark("  تم ⇒ آبی (فقط Apply)", () => PumpYaqobi.App.Themes.ThemeManager.Apply(PumpYaqobi.App.Themes.PumpTheme.Blue));
            Mark("  تم ⇒ آبی (چیدمان)", () => Pump(win));
        });
        Mark("تعویضِ تم روی داشبورد (آبی ⇄ طلایی)", () =>
        {
            Wait(win, vm.GoAsync(home)); Settle(win);
            PumpYaqobi.App.Themes.ThemeManager.Apply(PumpYaqobi.App.Themes.PumpTheme.Gold); Pump(win);
            PumpYaqobi.App.Themes.ThemeManager.Apply(PumpYaqobi.App.Themes.PumpTheme.Blue); Pump(win);
        });

        // ══ گزارش ══════════════════════════════════════════════════════════
        Console.WriteLine();
        var slow = Marks.Where(m => m.Ms > Slow).OrderByDescending(m => m.Ms).ToList();
        if (slow.Count == 0) Console.WriteLine($"🎯 هیچ کاری از {Slow:N0} ms رد نشد");
        else
        {
            Console.WriteLine($"🎯 {slow.Count} کار از هدفِ {Slow:N0} ms ردند:");
            foreach (var (what, ms) in slow) Console.WriteLine($"   {what,-46}{ms,6:N0} ms");
        }
        if (Sales > 0)
        {
            CheckSales(file);
            using var process = Process.GetCurrentProcess();
            Console.WriteLine($"FINISH sales={Sales} peakMiB={process.PeakWorkingSet64 / 1048576} cpuSec={process.TotalProcessorTime.TotalSeconds:F2}");
            if (_outOfTime) return 1;
        }
        var bad = Marks.Where(m => m.Ms > Broken).ToList();
        Console.WriteLine();
        if (ParityBad > 0) { Console.WriteLine($"❌ سنجهٔ برابری: {ParityBad} عددِ مشتقِ ناجور"); return 1; }
        if (bad.Count == 0) { Console.WriteLine($"✅ با {Years} سال داده هیچ کاری از {Broken:N0} ms نگذشت"); return 0; }
        foreach (var (what, ms) in bad) Console.WriteLine($"❌ {what}: {ms:N0} ms");
        return 1;
    }

    private static void CheckSales(string file)
    {
        var days = Days().Count;
        long liters = 0, receipts = 0;
        for (int d = 0; d < days; d++)
        {
            int n = Sales / days + (d < Sales % days ? 1 : 0);
            int r = n % 6;
            liters += n * 10L + n / 6 * 15 + r * (r - 1) / 2;
            receipts += (n + 1) / 2 * 400L;
        }
        using var db = new PumpYaqobi.Services.Data.PumpDbFactory(file).Create();
        db.Database.OpenConnection();
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = """
            SELECT count(*), count(DISTINCT SyncUid), sum(CAST(Liters AS INTEGER)),
                   sum(CAST(Liters AS INTEGER)*CAST(PricePerLiter AS INTEGER)), sum(CAST(Rasid AS INTEGER))
            FROM RetailRows WHERE DeletedAt IS NULL AND SyncUid GLOB 'scale-*'
            """;
        using var result = cmd.ExecuteReader();
        if (!result.Read() || result.GetInt64(0) != Sales || result.GetInt64(1) != Sales ||
            result.GetInt64(2) != liters || result.GetInt64(3) != liters * 62 || result.GetInt64(4) != receipts)
            throw new InvalidOperationException("Synthetic retail count, IDs or totals changed");
        Console.WriteLine($"CHECK rows={Sales} liters={liters} gross={liters * 62} received={receipts}");
    }

    // Layout and headless Skia capture are separate costs. Do not time a stationary scrollbar.
    // Opt-in structural inventory. No text, values or account identifiers are logged.
    // This measures mounted controls only. TypeAll independently exercises input.
    private static readonly bool Inventory = Environment.GetEnvironmentVariable("PUMP_UI_INVENTORY") == "1";

    private static void InventoryPage(Window win, string id, bool opened)
    {
        if (!Inventory) return;
        var controls = win.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToArray();
        var grids = controls.OfType<DataGrid>().ToArray();
        var boxes = controls.OfType<TextBox>().ToArray();
        var writable = boxes.Count(b => b.IsEnabled && !b.IsReadOnly && b.PasswordChar == default);
        var columns = grids.SelectMany(g => g.Columns).Where(c => c.IsVisible).ToArray();
        Console.WriteLine($"INVENTORY {id} opened={opened} grids={grids.Length} columns={columns.Length} " +
            $"textColumns={columns.Count(c => c is DataGridTextColumn && !c.IsReadOnly)} " +
            $"boxes={boxes.Length} editable={writable} buttons={controls.OfType<Button>().Count()}");
    }

    private static void MeasurePage(Window win, string id)
    {
        using var first = win.CaptureRenderedFrame() ?? throw new InvalidOperationException(id);
        var page = win.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(v => v.Name == "PageScroll" && v.IsEffectivelyVisible);
        if (page is null || page.Extent.Height <= page.Viewport.Height + 1)
        {
            Console.WriteLine($"STATIC {id}");
            return;
        }
        var start = page.Offset;
        var layout = new List<double>();
        var frame = new List<double>();
        for (var i = 1; i <= 24; i++)
        {
            var max = page.Extent.Height - page.Viewport.Height;
            var before = page.Offset.Y;
            var pos = i <= 12 ? i : 24 - i;
            var sw = Stopwatch.StartNew();
            page.Offset = new Vector(start.X, pos * Math.Min(max / 12, 108));
            Settle(win);
            var ms = sw.Elapsed.TotalMilliseconds;
            using var shot = win.CaptureRenderedFrame() ?? throw new InvalidOperationException(id);
            if (Math.Abs(before - page.Offset.Y) < 0.01) continue;
            layout.Add(ms);
            frame.Add(sw.Elapsed.TotalMilliseconds);
        }
        page.Offset = start;
        Settle(win);
        if (frame.Count == 0) throw new InvalidOperationException("No movement: " + id);
        layout.Sort(); frame.Sort();
        int p95 = (int)Math.Ceiling(frame.Count * .95) - 1;
        Console.WriteLine(FormattableString.Invariant($"SCROLL {id} n={frame.Count} layout95={layout[p95]:F2} frame95={frame[p95]:F2} max={frame[^1]:F2}"));
    }

    private static void Mark(string what, Action run)
    {
        if (_outOfTime) { Console.WriteLine($"{what,-48}     — رد شد (بودجهٔ زمان تمام شد)"); return; }
        var sw = Stopwatch.StartNew();
        try { run(); }
        catch (Exception e) { Console.WriteLine($"{what,-48}  ✖ {e.GetType().Name}: {e.Message}"); Marks.Add((what + " (خطا)", Broken + 1)); return; }
        sw.Stop();
        if (Sales > 0 && Inventory)
            Console.WriteLine($"MEMORY workingMiB={Environment.WorkingSet / 1048576} heapMiB={GC.GetTotalMemory(false) / 1048576}");
        Marks.Add((what, sw.ElapsedMilliseconds));
        Console.WriteLine($"{what,-48}{sw.ElapsedMilliseconds,6:N0} ms");
        if (Budget.ElapsedMilliseconds > BudgetMs) { _outOfTime = true; Console.WriteLine("⛔ بودجهٔ زمان تمام شد"); }
    }

    // ══ ساختنِ پنج سال داده ═══════════════════════════════════════════════════

    internal static List<(string, long)> Seed(string file)
    {
        var dbf = new PumpYaqobi.Services.Data.PumpDbFactory(file);
        dbf.EnsureReady();
        using var db = dbf.Create();
        var conn = db.Database.GetDbConnection();
        conn.Open();
        PerfAudit.Exec(conn, "PRAGMA synchronous=OFF;");
        PerfAudit.Exec(conn, "PRAGMA foreign_keys=OFF;");
        using var tx = conn.BeginTransaction();

        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        var stats = new List<(string, long)>();
        var days = Days();
        stats.Add(("روز", days.Count));
        var rnd = new Random(7);

        // ── اشخاص و کارمندان ──────────────────────────────────────────────
        var accounts = new List<long>();
        var names = new List<string>();
        using (var person = new PerfAudit.Insert(conn, "Debtors"))
        using (var account = new PerfAudit.Insert(conn, "DebtAccounts"))
        {
            for (var i = 1; i <= People; i++)
            {
                var name = i == 1 ? "قرض‌دارِ بزرگ" : "قرض‌دارِ " + i;
                names.Add(name);
                person.Reset();
                person.Set("Name", name); person.Set("LegacyId", "p" + i); person.Set("IsNoInvoice", i % 20 == 0 ? 1 : 0);
                person.Set("Phone", "07000" + i.ToString("00000"));
                person.Set("CreatedAt", now); person.Set("UpdatedAt", now);
                var pid = person.Run();
                account.Reset();
                account.Set("MainOfDebtorId", pid); account.Set("Name", name); account.Set("Mode", i % 5 == 0 ? 2 : 1);
                account.Set("PercentPetrol", i % 3 == 0 ? "2" : null);
                account.Set("CreatedAt", now); account.Set("UpdatedAt", now);
                accounts.Add(account.Run());
                if (i % 15 == 0)
                {
                    account.Reset();
                    account.Set("DebtorId", pid); account.Set("Name", "فرعی " + i); account.Set("LegacySubId", "s" + i);
                    account.Set("Mode", 1); account.Set("CreatedAt", now); account.Set("UpdatedAt", now);
                    accounts.Add(account.Run());
                }
            }
        }
        stats.Add(("قرض‌دار", People));

        var staffIds = new List<long>();
        using (var st = new PerfAudit.Insert(conn, "StaffMembers"))
            for (var i = 1; i <= Staff; i++)
            {
                st.Reset(); st.Set("Name", "کارمندِ " + i); st.Set("Salary", 15000 + i * 500); st.Set("PayDay", 1);
                st.Set("ShiftIn", "07:00"); st.Set("ShiftOut", "19:00"); st.Set("CreatedAt", now); st.Set("UpdatedAt", now);
                staffIds.Add(st.Run());
            }

        // ── ردیف‌های قرض‌داران، پخش در پنج سال ────────────────────────────
        long debtRows = 0;
        using (var row = new PerfAudit.Insert(conn, "DebtRows"))
        {
            for (var a = 0; a < accounts.Count; a++)
            {
                var n = a == 0 ? RowsPerPerson * 5 : RowsPerPerson;
                for (var k = 0; k < n; k++)
                {
                    var d = days[(a * 131 + k * 17) % days.Count];
                    row.Reset();
                    row.Set("FuelAccountId", accounts[a]); row.Set("SortIndex", k);
                    row.Set("DateShamsi", d.Date); row.Set("DateKey", d.Key);
                    row.Set("Name", "بردگیِ " + k); row.Set("Hawala", "ح" + k);
                    row.Set("Fuel", k % 3 == 0 ? 2 : 1);
                    var liters = k % 50 + 5;
                    row.Set("Liters", liters.ToString()); row.Set("PricePerLiter", "62");
                    var rRasid = k % 4 == 0 ? 1000 : 0;
                    row.Set("Bardagi", (liters * 62).ToString()); row.Set("Rasid", rRasid.ToString());
                    //  الباقی = بردگی − رسید (همان ‎NormalizeRow‎) — داده‌ای که خودِ برنامه می‌سازد
                    row.Set("RasidFuel", "0"); row.Set("Albaqi", (liters * 62 - rRasid).ToString()); row.Set("ByMoney", 0);
                    row.Set("CreatedAt", now); row.Set("UpdatedAt", now);
                    row.Run(); debtRows++;
                }
            }
        }
        stats.Add(("ردیفِ قرض‌دار", debtRows));

        // ── دفترهای روزانه ───────────────────────────────────────────────
        long ledger = 0;
        using var safe = new PerfAudit.Insert(conn, "SafeEntries");
        using var exp = new PerfAudit.Insert(conn, "Expenses");
        using var exch = new PerfAudit.Insert(conn, "ExchangeRows");
        using var retail = new PerfAudit.Insert(conn, "RetailRows");
        using var rasid = new PerfAudit.Insert(conn, "RasidEntries");
        using var quick = new PerfAudit.Insert(conn, "DebtQuickReceipts");
        using var inv = new PerfAudit.Insert(conn, "Invoices");
        using var dip = new PerfAudit.Insert(conn, "TankDips");
        using var buy = new PerfAudit.Insert(conn, "FuelPurchases");
        using var unload = new PerfAudit.Insert(conn, "TankerUnloads");
        using var rate = new PerfAudit.Insert(conn, "RateHistory");
        using var att = new PerfAudit.Insert(conn, "Attendance");
        using var sal = new PerfAudit.Insert(conn, "SalaryPayments");
        using var shortage = new PerfAudit.Insert(conn, "StaffShortages");
        using var precpt = new PerfAudit.Insert(conn, "ParchaReceipts");
        using var wentry = new PerfAudit.Insert(conn, "WaraqEntries");
        using var wshift = new PerfAudit.Insert(conn, "WaraqShifts");
        using var wpump = new PerfAudit.Insert(conn, "WaraqPumps");
        using var wtxn = new PerfAudit.Insert(conn, "WaraqTransactions");
        using var shiftData = new PerfAudit.Insert(conn, "ShiftDataSet");
        using var report = new PerfAudit.Insert(conn, "Reports");

        void Base(PerfAudit.Insert ins, Day d, int i, string title)
        {
            ins.Reset();
            ins.Set("DateShamsi", d.Date); ins.Set("DateKey", d.Key); ins.Set("MonthKey", d.Month);
            ins.Set("Name", title); ins.Set("Title", title); ins.Set("Description", title); ins.Set("Note", "");
            ins.Set("SortIndex", i); ins.Set("CreatedAt", now); ins.Set("UpdatedAt", now);
        }

        var dayNo = 0;
        foreach (var d in days)
        {
            dayNo++;
            for (var i = 0; i < 5; i++)
            {
                Base(safe, d, i, i % 2 == 0 ? "ماندگیِ شیفت" : "بردگیِ روزانه");
                safe.Set("Kind", i % 3 == 0 ? 1 : 2); safe.Set("Amount", 1000 + (dayNo * 7 + i) % 9000); safe.Set("Currency", i % 7 == 0 ? 2 : 1);
                safe.Run(); ledger++;
            }
            for (var i = 0; i < 4; i++)
            {
                Base(exp, d, i, i % 2 == 0 ? "نانِ کارمندان" : "ترمیم"); exp.Set("Amount", 200 + (dayNo * 3 + i) % 1500);
                exp.Run(); ledger++;
            }
            for (var i = 0; i < 2; i++)
            {
                Base(exch, d, i, "حوالهٔ " + dayNo); exch.Set("Amount", 100000 + (dayNo % 50) * 1000); exch.Set("Currency", i % 2 + 1);
                exch.Set("Rate", 70 + dayNo % 5); exch.Set("Bardagi", i == 0 ? 300 : 0);
                exch.Run(); ledger++;
            }
            int nSales = Sales == 0 ? 6 : Sales / days.Count + (dayNo <= Sales % days.Count ? 1 : 0);
            if (Sales >= 10_000_000)
            {
                // Generate the same day as the per-record fixture in one statement.
                // Keep the real table, indexes, timestamps and individual sync IDs.
                using var fill = conn.CreateCommand();
                fill.Transaction = tx;
                fill.CommandText = """
                    WITH RECURSIVE seq(i) AS (
                        VALUES(0) UNION ALL SELECT i+1 FROM seq WHERE i+1 < $n
                    )
                    INSERT INTO RetailRows
                    (DateShamsi,DateKey,MonthKey,Name,Fuel,Liters,PricePerLiter,Rasid,
                     ByMoney,Bardagi,Note,CreatedAt,UpdatedAt,SyncUid)
                    SELECT $date,$day,$month,'چکنهٔ '||i,CASE WHEN i%3=0 THEN 2 ELSE 1 END,
                           10+i%6,62,CASE WHEN i%2=0 THEN 400 ELSE 0 END,
                           0,0,'',$now,$now,'scale-'||$number||'-'||i FROM seq
                    """;
                foreach (var (name, value) in new (string, object)[] {
                    ("$n", nSales), ("$date", d.Date), ("$day", d.Key), ("$month", d.Month),
                    ("$now", now), ("$number", dayNo) })
                {
                    var parameter = fill.CreateParameter();
                    parameter.ParameterName = name;
                    parameter.Value = value;
                    fill.Parameters.Add(parameter);
                }
                if (fill.ExecuteNonQuery() != nSales) throw new InvalidOperationException("Incomplete scale fixture");
                ledger += nSales;
                if (dayNo % 200 == 0) Console.WriteLine($"SEED day={dayNo}/{days.Count}");
            }
            else for (var i = 0; i < nSales; i++)
            {
                Base(retail, d, i, "چکنهٔ " + i); retail.Set("Fuel", i % 3 == 0 ? 2 : 1); retail.Set("Liters", 10 + i % 6);
                if (Sales > 0) retail.Set("SyncUid", $"scale-{dayNo}-{i}");
                retail.Set("PricePerLiter", 62); retail.Set("Rasid", i % 2 == 0 ? 400 : 0); retail.Set("Bardagi", 0); retail.Set("ByMoney", 0);
                retail.Run(); ledger++;
            }
            for (var i = 0; i < 2; i++)
            {
                Base(rasid, d, i, ""); rasid.Set("AccountId", accounts[(dayNo * 13 + i) % accounts.Count]);
                rasid.Set("Unit", 1); rasid.Set("Fuel", 1); rasid.Set("Value", 500 + i * 100);
                rasid.Run(); ledger++;
            }
            Base(quick, d, 0, names[dayNo % names.Count]); quick.Set("LegacyId", "q" + dayNo); quick.Set("Amount", 700); quick.Run(); ledger++;
            Base(inv, d, 0, "مشتری " + dayNo); inv.Set("InvoiceNumber", dayNo); inv.Set("CustomerName", "مشتری " + dayNo);
            inv.Set("Fuel", dayNo % 2 + 1); inv.Set("PricePerLiter", "62"); inv.Set("Liters", "100"); inv.Set("Status", 2); inv.Set("CreatedAtUtc", now); inv.Run(); ledger++;
            Base(dip, d, 0, ""); dip.Set("Fuel", 1); dip.Set("Measured", 8000 - dayNo % 3000); dip.Set("Expected", 8100 - dayNo % 3000); dip.Run(); ledger++;
            if (dayNo % 7 == 0)
            {
                Base(buy, d, 0, ""); buy.Set("Fuel", dayNo % 14 == 0 ? 2 : 1); buy.Set("Seller", "شرکتِ تیلِ " + (dayNo % Companies + 1));
                buy.Set("Kg", 20000); buy.Set("Density", "0.73"); buy.Set("PriceTon", 1200); buy.Set("UsdRate", 65);
                buy.Set("Ton", 20); buy.Set("Liters", 27397); buy.Set("TotalUsd", 24000); buy.Set("TotalAfn", 1560000); buy.Set("PerLiter", "56.9");
                buy.Run(); ledger++;
                Base(unload, d, 0, ""); unload.Set("Fuel", 1); unload.Set("Manifest", "27000"); unload.Set("Actual", "26900"); unload.Run(); ledger++;
                Base(shortage, d, 0, "کارمندِ " + (dayNo % Staff + 1)); shortage.Set("StaffId", staffIds[dayNo % Staff]); shortage.Set("Amount", 500); shortage.Set("Paid", 0); shortage.Run(); ledger++;
            }
            if (d.Date.EndsWith("/01"))
            {
                Base(rate, d, 0, ""); rate.Set("Fuel", 1); rate.Set("Rate", "70"); rate.Set("Value", "70"); rate.Set("AtUtc", now); rate.Run();
                foreach (var sid in staffIds)
                {
                    Base(sal, d, 0, ""); sal.Set("StaffId", sid); sal.Set("Amount", 15000); sal.Run(); ledger++;
                }
            }
            foreach (var sid in staffIds)
            {
                Base(att, d, 0, ""); att.Set("StaffId", sid); att.Set("In", "07:00"); att.Set("Out", "19:00"); att.Run(); ledger++;
            }
            for (var i = 0; i < 2; i++)
            {
                Base(precpt, d, i, names[(dayNo + i) % names.Count]); precpt.Set("Account", names[(dayNo + i) % names.Count]);
                precpt.Set("Hawala", "ح" + dayNo); precpt.Set("Liters", 50); precpt.Set("PricePerLiter", 62); precpt.Set("Rasid", 3100); precpt.Set("Posted", 1);
                precpt.Run(); ledger++;
            }

            // ورق: یک ورق در روز، دو شیفت، هر شیفت چهار پایه و شش ردیفِ قرض/مصرف
            Base(wentry, d, 0, ""); wentry.Set("Station", "پمپ یعقوبی"); wentry.Set("ActiveShift", 1);
            var wid = wentry.Run();
            for (var s = 1; s <= 2; s++)
            {
                wshift.Reset(); wshift.Set("WaraqId", wid); wshift.Set("Kind", s); wshift.Set("WorkerName", "کارمندِ " + s);
                wshift.Set("PricePerLiter", 62); wshift.Set("PricePerLiterDiesel", 58); wshift.Set("CreatedAt", now); wshift.Set("UpdatedAt", now);
                var shid = wshift.Run();
                for (var p = 1; p <= 4; p++)
                {
                    wpump.Reset(); wpump.Set("ShiftId", shid); wpump.Set("SortIndex", p); wpump.Set("Num", p); wpump.Set("Fuel", p % 2 == 0 ? 2 : 1);
                    wpump.Set("Worker", "کارمندِ " + p); wpump.Set("Start", dayNo * 1000 + p * 100); wpump.Set("End", dayNo * 1000 + p * 100 + 350);
                    wpump.Set("PricePerLiter", 62); wpump.Set("Debt", 0); wpump.Set("DateShamsi", d.Date); wpump.Set("CreatedAt", now); wpump.Set("UpdatedAt", now);
                    wpump.Run();
                }
                for (var t = 0; t < 6; t++)
                {
                    wtxn.Reset(); wtxn.Set("ShiftId", shid); wtxn.Set("SortIndex", t); wtxn.Set("Name", names[(dayNo * 5 + t) % names.Count]);
                    wtxn.Set("Liters", 20 + t); wtxn.Set("Amount", (20 + t) * 62); wtxn.Set("Type", t % 5 == 4 ? 2 : 1); wtxn.Set("Fuel", t % 2 + 1);
                    wtxn.Set("Unit", 1); wtxn.Set("CreatedAt", now); wtxn.Set("UpdatedAt", now);
                    wtxn.Run();
                }
                ledger += 10;
            }

            // پارچه: هر روز یک گزارش با شیفتِ روز
            shiftData.Reset(); shiftData.Set("Name", "کارمندِ 1"); shiftData.Set("PumpNum", 1); shiftData.Set("Start", dayNo * 1000); shiftData.Set("End", dayNo * 1000 + 900);
            shiftData.Set("Price", 62); shiftData.Set("ProfitPer", 3); shiftData.Set("BuyPerLiter", 59); shiftData.Set("Sale", 55800); shiftData.Set("Money", 40000);
            shiftData.Set("Debt", 15800); shiftData.Set("Available", 40000); shiftData.Set("CreatedAt", now); shiftData.Set("UpdatedAt", now);
            var sd = shiftData.Run();
            Base(report, d, 0, ""); report.Set("ReportNum", dayNo); report.Set("Fuel", 1); report.Set("DayShiftId", sd); report.Set("LegacyId", "r" + dayNo); report.Run();
            ledger += 2;
        }
        stats.Add(("ردیفِ دفترها و ورق‌ها", ledger));

        // ── شرکت‌ها و امانت ───────────────────────────────────────────────
        using (var co = new PerfAudit.Insert(conn, "TilCompanies"))
        using (var cr = new PerfAudit.Insert(conn, "CompanyRows"))
            for (var i = 1; i <= Companies; i++)
            {
                co.Reset(); co.Set("Name", "شرکتِ تیلِ " + i); co.Set("LegacyId", "c" + i); co.Set("CreatedAt", now); co.Set("UpdatedAt", now);
                var cid = co.Run();
                for (var k = 0; k < CompanyRows; k++)
                {
                    var d = days[(i * 97 + k * 23) % days.Count];
                    cr.Reset(); cr.Set("CompanyId", cid); cr.Set("Fuel", k % 3 == 0 ? 2 : 1); cr.Set("SortIndex", k);
                    cr.Set("DateShamsi", d.Date); cr.Set("DateKey", d.Key); cr.Set("Name", k % 4 == 0 ? "پرداخت" : "خرید");
                    cr.Set("Kg", k % 4 == 0 ? 0 : 20000); cr.Set("Ton", k % 4 == 0 ? 0 : 20); cr.Set("Usd", k % 4 == 0 ? 0 : 24000); cr.Set("Rate", 65);
                    cr.Set("Poul", k % 4 == 0 ? 500000 : 0); cr.Set("PoulCurrency", 1); cr.Set("CreatedAt", now); cr.Set("UpdatedAt", now);
                    cr.Run();
                }
            }
        stats.Add(("ردیفِ شرکت‌ها", Companies * CompanyRows));

        using (var aa = new PerfAudit.Insert(conn, "AmanatAccounts"))
        using (var ar = new PerfAudit.Insert(conn, "AmanatRows"))
            for (var i = 1; i <= Amanats; i++)
            {
                aa.Reset(); aa.Set("Name", "امانتِ " + i); aa.Set("Fuel", i % 2 + 1); aa.Set("MyPct", "2"); aa.Set("CreatedAt", now); aa.Set("UpdatedAt", now);
                var aid = aa.Run();
                for (var k = 0; k < AmanatRows; k++)
                {
                    var d = days[(i * 89 + k * 19) % days.Count];
                    ar.Reset(); ar.Set("AccountId", aid); ar.Set("SortIndex", k); ar.Set("DateShamsi", d.Date); ar.Set("DateKey", d.Key);
                    ar.Set("Name", "تانکرِ " + k); ar.Set("Liters", "20000"); ar.Set("Taken", k % 3 == 0 ? "0" : "19500"); ar.Set("Days", "12");
                    ar.Set("Temp", "28"); ar.Set("State", k % 3 == 0 ? 1 : 2); ar.Set("CreatedAt", now); ar.Set("UpdatedAt", now);
                    ar.Run();
                }
            }
        stats.Add(("ردیفِ امانت", Amanats * AmanatRows));

        // ── آرشیوهای جدولِ چهل حساب ───────────────────────────────────────
        var rowsJson = "[" + string.Join(",", Enumerable.Range(0, 200).Select(k =>
            "{\"DateShamsi\":\"" + days[k % days.Count].Date + "\",\"Name\":\"ردیفِ " + k +
            "\",\"Fuel\":1,\"Liters\":10,\"PricePerLiter\":62,\"Bardagi\":620,\"Rasid\":0,\"RasidFuel\":0,\"Albaqi\":620,\"ByMoney\":false}")) + "]";
        using (var arc = new PerfAudit.Insert(conn, "DebtTableArchives"))
            for (var a = 0; a < 40; a++)
                for (var i = 0; i < 4; i++)
                {
                    arc.Reset(); arc.Set("AccountId", accounts[a]); arc.Set("RowsJson", rowsJson); arc.Set("RowCount", 200);
                    arc.Set("IsMoney", 0); arc.Set("CreatedShamsi", days[(a * 200 + i * 300) % days.Count].Date);
                    arc.Set("CreatedAt", now); arc.Set("UpdatedAt", now);
                    arc.Run();
                }
        stats.Add(("آرشیوِ جدول", 160));

        tx.Commit();
        if (Sales > 0) PerfAudit.Exec(conn, "PRAGMA foreign_keys=ON; PRAGMA synchronous=FULL;");
        PerfAudit.Exec(conn, "ANALYZE;");
        conn.Close();

        //  ⛔ آمار پس از پر شدنِ SyncUid، نه پیش از آن. ردیف‌های خام SyncUid ندارند
        //  و `EnsureReady` فقط با عوض شدنِ مهرِ ساخت (که همین ANALYZE با ساختنِ
        //  sqlite_stat1 عوضش می‌کند) پرشان می‌کند. ANALYZEی پیش از پر شدن به
        //  SQLite می‌گفت همهٔ SyncUidها یکی‌اند و ایندکسش کنار گذاشته می‌شد —
        //  هر جست‌وجوی SyncUid روی DebtRows یک اسکنِ کامل (۱۷ms). سنجهٔ `tensync`
        //  ۶ برابر کند شده بود و مقصر خودِ سنجه بود، نه برنامه.
        dbf.EnsureReady();
        using (var again = dbf.Create())
        {
            var c2 = again.Database.GetDbConnection();
            c2.Open();
            PerfAudit.Exec(c2, "ANALYZE;");
            c2.Close();
        }
        if (Sales > 0) CheckSales(file);
        return stats;
    }

    private readonly record struct Day(string Date, int Key, string Month);

    /// <summary>هر روزِ پنج سالِ گذشته تا امروز — به شمسی.</summary>
    private static List<Day> Days()
    {
        var today = Shamsi.Today();
        var todayKey = Shamsi.Key(today);
        var y0 = int.Parse(today[..4]) - (Years - 1);
        var list = new List<Day>();
        for (var y = y0; y <= y0 + Years - 1; y++)
            for (var m = 1; m <= 12; m++)
            {
                var len = m <= 6 ? 31 : m <= 11 ? 30 : 29;
                for (var d = 1; d <= len; d++)
                {
                    var s = $"{y}/{m:00}/{d:00}";
                    var k = Shamsi.Key(s);
                    if (k > todayKey) break;
                    list.Add(new Day(s, k, s[..7]));
                }
            }
        return list;
    }

    // Measure the awaited navigation, then the final layout. Scroll is a separate operation.
    private static int QueryAudit(AppHost host)
    {
        var failures = 0;
        void Sample(string key, Func<int> query)
        {
            for (int i = 1; i <= 5; i++)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    int count = query();
                    var time = timer.Elapsed.TotalMilliseconds;
                    Console.WriteLine(FormattableString.Invariant($"QUERY {key} pass={i} ms={time:F2} rows={count}"));
                    if (time > 300 || count <= 0) failures++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"QUERY-ERROR {key} {ex}");
                    failures++;
                    break;
                }
            }
        }
        Sample("rasid", () => host.ParchaReceipts.ReadPage().Items.Count);
        Sample("debt/person/archive", () => host.Debtors.ReadArchives(1).Items.Count);
        foreach (var status in new PumpYaqobi.Domain.Entities.InvoiceStatus?[] { null,
            PumpYaqobi.Domain.Entities.InvoiceStatus.Pending, PumpYaqobi.Domain.Entities.InvoiceStatus.Approved })
            Sample("invoices/" + (status?.ToString() ?? "all"), () => host.Invoices.ReadWindow(status, null, null, false, default).Rows.Count);
        Sample("debtrasid/chakana", () => host.RetailLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        Sample("expenses", () => host.ExpenseLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        Sample("sarrafi", () => host.ExchangeLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        Sample("safe", () => host.SafeLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        foreach (var kind in new[] { "chakana", "debt", "rasid", "invoice", "storage", "expense", "attend", "safe" })
        {
            Sample("history/" + kind, () => host.History.TryPageAsync(kind, opening: false).GetAwaiter().GetResult()!.Rows.Count);
            var init = host.History.TryPageAsync(kind).GetAwaiter().GetResult();
            if (init is not { Months.Length: > 0 }) continue;
            int month = int.Parse(init.Months[^1].Replace("/", ""));
            int year = month / 100;
            Sample("history/" + kind + "/old-month", () => host.History.TryPageAsync(kind, month*100, month*100+99,
                opening: false).GetAwaiter().GetResult()!.Rows.Count);
            Sample("history/" + kind + "/old-year", () => host.History.TryPageAsync(kind, year*10000, year*10000+9999,
                opening: false).GetAwaiter().GetResult()!.Rows.Count);
        }
        Console.WriteLine($"QUERY-END overBudgetOrMissing={failures}");
        return failures == 0 ? 0 : 1;
    }

    private static int Routes(MainWindow win, MainViewModel vm, string filter)
    {
        var wanted = filter.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool Include(string id) => wanted.Contains("*") || wanted.Any(k => k == id || id.StartsWith(k + "/") || k.StartsWith(id + "/"));
        var failures = 0;
        var attempts = 0;
        var passes = int.TryParse(Environment.GetEnvironmentVariable("PUMP_ROUTE_PASSES"), out var n)
            ? Math.Clamp(n, 1, 10) : 1;
        for (int pass = 1; pass <= passes; pass++)
        {
            bool Visit(string name, Func<Task> open, Func<bool> loaded, Func<int>? count = null)
            {
                attempts++;
                Console.WriteLine($"START {name} pass={pass}");
                var clock = Stopwatch.StartNew();
                try
                {
                    var task = open();
                    var dispatch = clock.Elapsed.TotalMilliseconds;
                    Wait(win, task, 120000);
                    task.GetAwaiter().GetResult();
                    var ready = clock.Elapsed.TotalMilliseconds;
                    Settle(win);
                    var total = clock.Elapsed.TotalMilliseconds;
                    var shown = loaded() && win.IsMeasureValid && win.IsArrangeValid;
                    if (!shown || total > 300) failures++;
                    using var proc = Process.GetCurrentProcess();
                    Console.WriteLine(FormattableString.Invariant($"ROUTE {name} pass={pass} mounted={shown} dispatch={dispatch:F2} ready={ready:F2} settled={total:F2} rows={count?.Invoke() ?? -1} workingMiB={proc.WorkingSet64 / 1048576}"));
                    InventoryPage(win, name, shown);
                    if (shown && Environment.GetEnvironmentVariable("PUMP_ROUTE_SCROLL") == "1")
                        MeasurePage(win, name);
                    return shown;
                }
                catch (Exception ex)
                {
                    failures++;
                    Console.WriteLine($"ROUTE-ERROR {name} pass={pass} {ex}");
                    return false;
                }
            }
            foreach (var sec in vm.Sections.ToArray())
            {
                if (!Include(sec.Id)) continue;
                bool Active() => ReferenceEquals(vm.Current, sec) && sec.IsLoaded;
                if (!Visit(sec.Id, () => vm.GoAsync(sec), Active,
                    sec is ParchaReceiptSectionViewModel q ? () => q.Rows.Count : null)) continue;
                foreach (var sub in sec.SubSections.ToArray())
                {
                    string path = sec.Id + "/" + sub.Id;
                    if (!Include(path)) continue;
                    Visit(path, () => { sec.ShowSub(sub); return vm.LastSubOpen ?? Task.CompletedTask; },
                        () => Active() && ReferenceEquals(sec.OpenSub, sub) && sub.IsLoaded);
                    sec.CloseSub();
                    Settle(win);
                }
                if (sec is InvoiceSectionViewModel invoices)
                {
                    foreach (var pane in new[] { "pending", "approved", "all" })
                    {
                        var key = "invoices/" + pane;
                        if (!Include(key)) continue;
                        Visit(key, () =>
                        {
                            invoices.OpenListCommand.Execute(pane);
                            return invoices.Pager.Current;
                        }, () => Active() && invoices.Pane.ToString().Equals(pane, StringComparison.OrdinalIgnoreCase),
                           () => invoices.Rows.Count);
                    }
                    invoices.CloseListCommand.Execute(null);
                }
                if (sec is ParchaReceiptSectionViewModel receipts && receipts.IsPaged)
                {
                    foreach (var (key, cmd) in new[] { ("next", receipts.NextPageCommand), ("previous", receipts.PreviousPageCommand),
                             ("last", receipts.LastPageCommand), ("first", receipts.FirstPageCommand) })
                    {
                        var start = receipts.Rows.First().Entity.Id;
                        Visit("rasid/" + key, () => cmd.ExecuteAsync(null),
                            () => Active() && receipts.Rows.Count > 0 && receipts.Rows[0].Entity.Id != start,
                            () => receipts.Rows.Count);
                    }
                }
                if (sec is HistorySectionViewModel { } pending && !pending.CardsTask.IsCompleted)
                    Console.WriteLine("PENDING history counts");
                if (sec is HistorySectionViewModel hs)
                    foreach (var (kind, _) in PumpYaqobi.Services.Data.HistoryService.Kinds)
                    {
                        var path = "history/" + kind;
                        if (!Include(path)) continue;
                        if (!Visit(path, () => hs.OpenAsync(kind), () => Active() && hs.IsPageOpen && hs.OpenKind == kind,
                                () => hs.Rows.Count)) continue;
                        var old = hs.Months.LastOrDefault(m => m.Length == 7 && m[4] == '/');
                        if (old is null) continue;
                        foreach (var (suffix, selection) in new[] { ("month", old), ("year", old[..4] + YearMonthPicker.AllMark) })
                        {
                            Visit(path + "/" + suffix, () => { hs.Month = selection; return hs.FilterTask; },
                                () => Active() && hs.Rows.Count > 0 && hs.Rows.All(r => suffix == "month"
                                    ? r.Entity.MonthKey == old : r.Entity.MonthKey.StartsWith(old[..4] + "/")),
                                () => hs.Rows.Count);
                        }
                    }
                if (sec is DebtSectionViewModel debt && Include("debt/person") &&
                    Visit("debt/person", () => debt.OpenPersonAsync(1),
                        () => Active() && debt.PersonOpen && debt.Person?.Current != null))
                {
                    var person = debt.Person!;
                    var acct = person.Current!;
                    if (Include("debt/person/archive"))
                    {
                        Visit("debt/person/archive", () => debt.OpenArchivesAsync(person, acct),
                            () => Active() && debt.Overlay is DebtArchivePageViewModel,
                            () => (debt.Overlay as DebtArchivePageViewModel)?.Archives.Count ?? -1);
                        if (debt.Overlay is DebtArchivePageViewModel archive && archive.Archives.FirstOrDefault() is { } table)
                        {
                            Visit("debt/person/archive/table", () => { table.ToggleCommand.Execute(null); return Task.CompletedTask; },
                                () => Active() && table.IsOpen, () => table.Rows.Count);
                            if (archive.Older)
                                Visit("debt/person/archive/older", () => archive.OlderPageCommand.ExecuteAsync(null),
                                    () => Active() && archive.Newer);
                        }
                        Wait(win, debt.CloseOverlayAsync());
                    }
                    if (Include("debt/person/hawala"))
                    {
                        Visit("debt/person/hawala", () => debt.OpenHawalasAsync(person, acct),
                            () => Active() && debt.Overlay is HawalaPageViewModel);
                        Wait(win, debt.CloseOverlayAsync());
                    }
                    debt.PersonOpen = false;
                    Settle(win);
                }
                if (sec is WaraqSectionViewModel w && w.Sheets.Count > 0 && Include("waraq/sheet"))
                {
                    foreach (var (key, sheet) in new[] { ("recent", w.Sheets.First()), ("old", w.Sheets.Last()) })
                    {
                        Visit("waraq/sheet/" + key, () => w.OpenCommand.ExecuteAsync(sheet),
                            () => Active() && w.Page != null, () => w.Page?.Txns.Count ?? 0);
                        Wait(win, w.BackCommand.ExecuteAsync(null));
                    }
                }
            }
        }
        Console.WriteLine($"ROUTE-END attempts={attempts} overBudgetOrNotMounted={failures}");
        return attempts > 0 && failures == 0 ? 0 : 1;
    }

    private static void Pump(Window w)
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    /// <summary>کارِ پس‌زمینهٔ ویومدل (خواندنِ دیتابیس) تمام شود — بی چیدمان.</summary>
    private static void WaitIdle()
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 20_000)
        {
            Dispatcher.UIThread.RunJobs();
            if (!Dispatcher.UIThread.HasJobsWithPriority(DispatcherPriority.Background)) { Thread.Sleep(30); Dispatcher.UIThread.RunJobs(); break; }
            Thread.Sleep(2);
        }
    }

    /// <summary>وضعِ اولین جدولِ دیده‌شده: چند ردیف، چند ساخته، چند پاسِ اندازه‌گیری.</summary>
    private static string GridDiag(Window w)
    {
        var g = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w)
                 .OfType<PumpYaqobi.App.Controls.ExcelGrid>().FirstOrDefault(x => x.IsEffectivelyVisible);
        if (g is null) return "بی جدول";
        var rows = g.ItemsSource is System.Collections.ICollection c ? c.Count : -1;
        var live = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(g).OfType<DataGridRow>().Count();
        return $"جدول: {rows} ردیف · {live} زنده · نمایش تا {g.DiagShown} · اندازه‌گیری‌ها {PumpYaqobi.App.Controls.ExcelGrid.DiagMeasure}";
    }

    /// <summary>چند پاس تا چیدمان معتبر شد — برای فهمیدنِ «حلقهٔ چیدمان».</summary>
    private static int LastPasses;

    private static void Settle(Window w)
    {
        var sw = Stopwatch.StartNew();
        var n = 0;
        for (var i = 0; i < 60 && sw.ElapsedMilliseconds < 5_000; i++)
        {
            n++;
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            if (w.IsMeasureValid && w.IsArrangeValid && !Dispatcher.UIThread.HasJobsWithPriority(DispatcherPriority.Background)) break;
        }
        LastPasses = n;
    }

    /// <summary>کارهای پس‌زمینه (خواندنِ ماه، باز کردنِ حساب) را هم صبر می‌کند.</summary>
    private static void SettleLong(Window w)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 400) { Pump(w); Thread.Sleep(5); }
        Settle(w);
    }

    private static void Wait(Window w, Task t, int limitMs = 30_000)
    {
        var sw = Stopwatch.StartNew();
        while (!t.IsCompleted && sw.ElapsedMilliseconds < limitMs)
        {
            Pump(w);
            if (Sales > 0) Thread.Sleep(1);
        }
        Pump(w);
        if (Sales > 0)
        {
            if (!t.IsCompleted) throw new TimeoutException($"UI operation exceeded {limitMs} ms");
            t.GetAwaiter().GetResult();
        }
        if (!t.IsCompleted) Console.WriteLine("        ⚠️ سی ثانیه گذشت و هنوز تمام نشده");
    }
}
