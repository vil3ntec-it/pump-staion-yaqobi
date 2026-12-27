using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using PumpYaqobi.App.Themes;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.Views;

namespace PumpYaqobi.UiTests;

/// <summary>
/// ══ عکس‌گیرِ بی‌نمایشگر ═════════════════════════════════════════════════════
/// همان پنجرهٔ واقعیِ برنامه را با موتورِ رسمِ Skia می‌سازد و PNG می‌گیرد.
/// این‌طور هر بخشی که تحویل می‌دهیم، پیش از تحویل با چشم دیده شده است.
///
///     dotnet run --project PumpYaqobi.UiTests -- shots
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : "shots";

        //  🌐 ‎PUMP_LANG=ps‎ ⇒ هر سنجه و عکس به پشتو (‎Domain.Lang‎ · ‎LangHook‎)
        if (Environment.GetEnvironmentVariable("PUMP_LANG") is { Length: > 0 } lang)
        {
            PumpYaqobi.Domain.Lang.Use(lang);
            PumpYaqobi.App.Controls.LangHook.Install();
            //  ‎PUMP_LANG_MISS=فایل‎ ⇒ هر نوشته‌ای که برگردانده نشد، برای تکمیلِ فرهنگ
            if (Environment.GetEnvironmentVariable("PUMP_LANG_MISS") is { Length: > 0 } missFile
                && PumpYaqobi.Domain.Lang.Current is { } cur)
            {
                var miss = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>();
                cur.Missed = s => miss.TryAdd(s, 0);
                AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                    File.WriteAllText(missFile, System.Text.Json.JsonSerializer.Serialize(miss.Keys.Order(),
                        new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true }));
            }
        }

        //  ⚡ مهلتِ پارکِ جدول‌ها (۱۴۰۵/۰۷/۲۲) در سنجه‌ها صفر است، تا هر سنجه‌ای که ردیفِ زنده
        //  می‌شمارد همان رفتارِ پیشین را ببیند؛ فقط ‎idle‎ (خودِ مهلت را می‌سنجد) و ‎years‎
        //  (سرعتِ برگشت با همان چیزی که کاربر دارد) مهلتِ واقعیِ برنامه را نگه می‌دارند.
        if (!outDir.Equals("idle", StringComparison.OrdinalIgnoreCase)
            && !outDir.Equals("years", StringComparison.OrdinalIgnoreCase))
            PumpYaqobi.App.Controls.ExcelGrid.ParkGrace = TimeSpan.Zero;
        //  ⚡ و کارهای پس از ورود بی مکث (‎StartDelay‎) — هر سنجه همان ترتیبِ پیشین را می‌بیند
        if (Environment.GetEnvironmentVariable("PUMP_START_DELAY") != "1")
            PumpYaqobi.Services.Data.StartDelay.Factor = 0;
        //  عکسِ نمودار وسطِ انیمیشنِ «بالا آمدن» گرفته نشود (‎PUMP_ANIM=1‎ ⇒ همان رفتارِ برنامه)
        if (Environment.GetEnvironmentVariable("PUMP_ANIM") != "1")
            PumpYaqobi.App.Controls.SparkChart.AnimMs = 0;

        // ══ حلقهٔ همگام‌سازی در سنجه‌ها روشن نمی‌شود ═════════════════════════
        //
        // ⛔ هر سنجه‌ای که پنجره می‌سازد از راهِ `Lock.SignedIn` موتورِ
        // همگام‌سازی را راه می‌انداخت، و چون `FakeLicense.Grant()` توکنِ
        // دستگاه می‌نشاند، آن موتور واقعاً به سرورِ حسابِ **زنده** درخواست
        // می‌زد — از رانرِ CI، با دادهٔ ساختگی. و برای سنجهٔ `idle` هم یعنی
        // خواندنِ دیتابیس به گردنِ بخشی که همان لحظه باز بود.
        //
        // ⚠️ سنجهٔ خودِ همگام‌سازی (`syncui`) صفحه را می‌سنجد، نه حلقه را؛
        // حلقه در `PumpYaqobi.Tests` سنجیده می‌شود، بی پنجره و بی شبکه.
        PumpYaqobi.App.Services.SyncEngine.Disabled = true;
        PumpYaqobi.App.ViewModels.MainViewModel.RestoreDrillDisabled = true;   // شورا ب۵: فقط در ‎RestoreDrillTests‎
        PumpYaqobi.App.Services.ExitBackup.Disabled = true;    // پرسشِ پیش از بستن هیچ سنجه‌ای را نگه نمی‌دارد
        PumpYaqobi.App.Services.Hints.Quiet = true;   // «💡 می‌دانستید؟» هیچ توستی وسطِ سنجه نمی‌گذارد (شورا، ث۲)
        PumpYaqobi.App.Update.AutoUpdate.Disabled = true;   // به‌روزرسانیِ خودکار هیچ‌وقت از سنجه به گیت‌هاب نمی‌رود
        PumpYaqobi.App.Services.SectionGate.TestOpenAll = true;   // سنجه‌ها همان بخش‌های در حالِ ساخت را هم می‌سنجند
        PumpYaqobi.App.Services.CrashGuard.ReportingOff = true;
        //  ⚠️ همان تورِ خودِ برنامه: خطای ‎Task‎ی که کسی نخوانده (‎_ = DoAsync()‎)
        //  در ‎crash.log‎ِ پوشهٔ همان سنجه می‌نشیند، نه این‌که بی‌صدا گم شود —
        //  وگرنه سنجه سبز است و برنامهٔ واقعی همان خطا را می‌خورد. گزارش به
        //  سرور خاموش است (خطِ بالا).
        PumpYaqobi.App.Services.CrashGuard.Install();

        // ══ سنجه‌ها به سرورِ حسابِ **زنده** نمی‌روند ══════════════════════════
        //
        // ⛔ `FakeLicense.Grant()` توکنِ دستگاهِ ساختگی می‌نشاند. رانرِ CI اینترنت
        // دارد، پس هر درخواستی که برنامه با آن توکن به سرورِ واقعی می‌زد
        // `401 device_not_registered` می‌گرفت و برنامه — درست — توکن را پاک
        // می‌کرد؛ یعنی سنجه‌ای که در سندباکسِ بی‌اینترنت سبز بود، در CI با
        // قفلِ روشن سرخ می‌شد (۱۴۰۵/۰۷/۱۴، بندهای ۵ و ۱۶ و ۱۷ی `verify`).
        // پس پیش‌فرض «شبکه نیست» است — همان حالِ کامپیوترِ بی‌اینترنت. هر
        // سنجه‌ای که ابرِ ساختگیِ خودش یا پشتهٔ محلی را می‌خواهد، مثلِ همیشه
        // `CloudLink.TestTransport` را خودش می‌گذارد.
        // ⚠️ `PUMP_VERIFY_CLOUD=1` تنها راهِ رفتن به سرورِ واقعی است.
        if (Environment.GetEnvironmentVariable("PUMP_VERIFY_CLOUD") != "1")
            PumpYaqobi.App.Services.CloudLink.TestTransport = (_, _) =>
                throw new HttpRequestException("سنجه: شبکهٔ بیرونی بسته است");

        // ══ حالتِ «سنجشِ اسکرول» ═════════════════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- scroll
        //
        // گزارشِ صاحب ریپو: «جز جدول‌ها دیگر هیچ چیزی اسکرول نمی‌شود». این
        // حالت به‌جای حدس زدن، در همان پنجرهٔ واقعی و در کوچک‌ترین اندازهٔ
        // مجاز، بخش‌به‌بخش می‌سنجد که محتوا از پنجره بلندتر است یا نه و آیا
        // اصلاً راهی برای رسیدن به بخشِ بیرون‌افتاده هست.
        if (outDir.Equals("scroll", StringComparison.OrdinalIgnoreCase)) return ScrollAudit();
        // ══ حالتِ «سنجشِ صفحهٔ حسابِ قرض‌دار» ═══════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- person
        // چرایی و کارش در ‎PersonAudit‎ نوشته شده.
        if (outDir.Equals("person", StringComparison.OrdinalIgnoreCase)) return PersonAudit.Run();
        if (outDir.Equals("headrasid", StringComparison.OrdinalIgnoreCase)) return HeadRasidProbe.Run();
        if (outDir.Equals("readonly", StringComparison.OrdinalIgnoreCase)) return ReadOnlyProbe.Run();
        if (outDir.Equals("sectiongate", StringComparison.OrdinalIgnoreCase)) return SectionGateProbe.Run();
        if (outDir.Equals("ux", StringComparison.OrdinalIgnoreCase)) return UxProbe.Run(args);
        if (outDir.Equals("quickstart", StringComparison.OrdinalIgnoreCase)) return QuickStartProbe.Run(args);
        if (outDir.Equals("clockjump", StringComparison.OrdinalIgnoreCase)) return ClockJumpProbe.Run();
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- marketing [پوشه]   عکس‌های تبلیغاتی، ۲ برابر
        if (outDir.Equals("marketing", StringComparison.OrdinalIgnoreCase)) return MarketingShots.Run(args.Length > 1 ? args[1] : null);
        // ══ «فایلِ کاملِ برنامه» + دکمه‌های «فرستادن به سرور» و «نصب از فایل» (۱۴۰۵/۰۷/۱۵)
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- fullbackup [پوشهٔ عکس]
        if (outDir.Equals("fullbackup", StringComparison.OrdinalIgnoreCase))
            return FullBackupProbe.Run(args.Length > 1 ? args[1] : null);
        // ══ حالتِ «سنجشِ پارچه‌ها و ورق‌ها» ═══════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- parcha
        if (outDir.Equals("parcha", StringComparison.OrdinalIgnoreCase)) return ParchaWaraqAudit.Run();
        // ══ حالتِ «کند نشدن با دادهٔ بزرگ» ═════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- perf
        // ده هزار قرض‌دار و سیصد هزار ردیف (صدهزارتا در یک حساب)، بعد
        // زمان‌گیریِ کارهای روزمره. چرایی‌اش در ‎PerfAudit‎ نوشته شده.
        if (outDir.Equals("perf", StringComparison.OrdinalIgnoreCase)) return PerfAudit.Run();
        // ══ حالتِ «پنجره‌های گفت‌وگو» ══════════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- dialogs
        // چرایی‌اش در ‎DialogAudit‎ نوشته شده: تنها مسیری که هیچ سنجشی نداشت.
        if (outDir.Equals("dialogs", StringComparison.OrdinalIgnoreCase)) return DialogAudit.Run();
        // ══ حالتِ «چرا این سه بخش دیر باز می‌شوند» ═════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- ledgerperf
        // گاوصندوق، صرافی و مصارف با دادهٔ واقعاً دیده‌شونده. چرایی‌اش در
        // ‎LedgerPerf‎ نوشته شده — ‎PerfAudit‎ این سه را **خالی** می‌سنجید.
        if (outDir.Equals("ledgerperf", StringComparison.OrdinalIgnoreCase)) return LedgerPerf.Run();
        // ══ حالتِ «با زیاد شدنِ جدول کند می‌شود» ══════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- bigtable
        // یک دفتر با شش اندازه (۵۰ تا ۲۰٬۰۰۰ ردیف) و چهار عدد برای هرکدام.
        // چرایی‌اش در ‎BigTable‎ نوشته شده.
        // ══ حالتِ «بخشِ پرینت دیر باز می‌شود» ══════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- printperf
        if (outDir.Equals("printperf", StringComparison.OrdinalIgnoreCase)) return PrintPerf.Run();
        // ══ حالتِ «رفتن داخلِ حساب و برگشتن، هر دو کند است» ═════════════════
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- enterperf
        if (outDir.Equals("enterperf", StringComparison.OrdinalIgnoreCase)) return EnterPerf.Run();
        // ══ حالتِ «حسابی که ردیف‌هایش زیاد است دیر باز می‌شود» ════════════
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- personperf
        // شش اندازه (۵۰۰ تا ۵۰٬۰۰۰ ردیف در یک حساب) و سه تکهٔ جدا: خواندن،
        // ویومدل، چیدمان. چرایی‌اش در ‎PersonPerf‎ نوشته شده — ‎perf‎ فقط یک
        // عددِ سربسته می‌داد و «کجا» را نمی‌گفت.
        if (outDir.Equals("personperf", StringComparison.OrdinalIgnoreCase))
        {
            PersonPerf.Trace = args.Any(a => a.Equals("trace", StringComparison.OrdinalIgnoreCase));
            return PersonPerf.Run();
        }

        // ⟦ ته اسکرول باید بایستد، نه پرپر بزند ⟧
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- scrollend
        if (outDir.Equals("scrollend", StringComparison.OrdinalIgnoreCase)) return ScrollEnd.Run();
        if (outDir.Equals("bigtable", StringComparison.OrdinalIgnoreCase))
        {
            BigTable.Trace = args.Length > 1 && args[1].Equals("trace", StringComparison.OrdinalIgnoreCase);
            if (args.Length > 2 && args[1].Equals("shot", StringComparison.OrdinalIgnoreCase)) BigTable.Shots = args[2];
            return BigTable.Run();
        }
        // ══ حالتِ «سرِ جدول و جملهٔ زیرش» ═══════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- chrome
        if (outDir.Equals("chrome", StringComparison.OrdinalIgnoreCase)) return TableChromeAudit.Run();
        // ══ حالتِ «کلیدِ چپ و راست هنگامِ تایپ» ═════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- keys
        if (outDir.Equals("keys", StringComparison.OrdinalIgnoreCase)) return KeyAudit.Run();
        if (outDir.Equals("arrows", StringComparison.OrdinalIgnoreCase)) return ArrowNavProbe.Run();
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- cellfix
        if (outDir.Equals("cellfix", StringComparison.OrdinalIgnoreCase)) return CellFixProbe.Run();
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- hawala [پوشهٔ عکس]
        if (outDir.Equals("hawala", StringComparison.OrdinalIgnoreCase)) return HawalaProbe.Run(args.Length > 1 ? args[1] : null);
        if (outDir.Equals("waraqadd", StringComparison.OrdinalIgnoreCase)) return WaraqAddProbe.Run(args.Length > 1 ? args[1] : null);
        if (outDir.Equals("tanks", StringComparison.OrdinalIgnoreCase)) return TanksProbe.Run(args.Length > 1 ? args[1] : null);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- bgwork [پوشهٔ عکس]
        if (outDir.Equals("bgwork", StringComparison.OrdinalIgnoreCase)) return BgWorkProbe.Run(args.Length > 1 ? args[1] : null);
        if (outDir.Equals("profit18", StringComparison.OrdinalIgnoreCase)) return Profit18Probe.Run(args.Length > 1 ? args[1] : null);
        if (outDir.Equals("staffshort", StringComparison.OrdinalIgnoreCase)) return StaffShortProbe.Run();
        if (outDir.Equals("backupview", StringComparison.OrdinalIgnoreCase)) return BackupViewProbe.Run();
        if (outDir.Equals("look", StringComparison.OrdinalIgnoreCase)) return LookAudit.Run();
        if (outDir.Equals("cells", StringComparison.OrdinalIgnoreCase)) return CellEditAudit.Run();
        if (outDir.Equals("undokeys", StringComparison.OrdinalIgnoreCase)) return UndoKeysProbe.Run();
        if (outDir.Equals("keys17", StringComparison.OrdinalIgnoreCase)) return Round17Probe.Run();
        // ══ عدد با کاما و تاریخ با «/» همان لحظهٔ تایپ (۱۴۰۵/۰۷/۱۹) ══
        if (outDir.Equals("liveformat", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length > 2 && args[1] == "shots") LiveFormatProbe.ShotDir = args[2];
            return LiveFormatProbe.Run();
        }
        if (outDir.Equals("owner17b", StringComparison.OrdinalIgnoreCase)) return Owner17bProbe.Run();
        if (outDir.Equals("waraqperf", StringComparison.OrdinalIgnoreCase)) return WaraqPerf.Run();
        // ══ «هر بخش رو باز می‌کنم جدول‌ها یک ثانیه بعد میان» ═══════════════
        //     dotnet run --project PumpYaqobi.UiTests -- sectionopen
        if (outDir.Equals("sectionopen", StringComparison.OrdinalIgnoreCase)) return SectionOpen.Run();
        // ══ «یک ردیف چقدر آب می‌خورد» — ریشهٔ کندیِ ورق ════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- rowcost
        if (outDir.Equals("rowcost", StringComparison.OrdinalIgnoreCase)) return RowCost.Run();
        if (outDir.Equals("vanish", StringComparison.OrdinalIgnoreCase)) return VanishProbe.Run();
        if (outDir.Equals("verify", StringComparison.OrdinalIgnoreCase)) return VerifyProbe.Run();
        //  «ورق‌ها را پر کردم، بستم، دوباره آمدم — هیچ ورقی نبود»
        if (outDir.Equals("persist", StringComparison.OrdinalIgnoreCase)) return PersistProbe.Run(args);
        //  «✕ زدم، بسته نشد، صدای ویندوز آمد» — پنجرهٔ واقعیِ ویندوز، نه بی‌پنجره
        if (outDir.Equals("closex", StringComparison.OrdinalIgnoreCase)) return CloseXProbe.Run(args);
        if (outDir.Equals("audit11", StringComparison.OrdinalIgnoreCase)) return AuditEleven.Run(args);
        //  «حساب‌های دیر رسیده» و «هیچ جدولی کاربر را به چپ و راست نبرد» (۱۴۰۵/۰۷/۱۶)
        if (outDir.Equals("latemonths", StringComparison.OrdinalIgnoreCase)) return LateMonthProbe.Run(args);
        if (outDir.Equals("oldmonths", StringComparison.OrdinalIgnoreCase)) return OldMonthProbe.Run(args);
        //  «چپ/راست رفتنِ خط‌ها و نوشته‌ها پس از عوض کردنِ ماه» (۱۴۰۵/۰۷/۲۱)
        if (outDir.Equals("monthshift", StringComparison.OrdinalIgnoreCase))
            return args.Skip(1).FirstOrDefault() == "all" ? MonthShiftAllProbe.Run(args) : MonthShiftProbe.Run(args);
        if (outDir.Equals("realshift", StringComparison.OrdinalIgnoreCase)) return RealShiftProbe.Run(args);
        if (outDir.Equals("waraqtype", StringComparison.OrdinalIgnoreCase)) return WaraqTypeProbe.Run();
        if (outDir.Equals("typeall", StringComparison.OrdinalIgnoreCase)) return TypeAllProbe.Run(args);
        if (outDir.Equals("reportedit", StringComparison.OrdinalIgnoreCase)) return ReportEditProbe.Run();
        if (outDir.Equals("centerlab", StringComparison.OrdinalIgnoreCase)) return CenterLabProbe.Run(args);
        if (outDir.Equals("oldpost", StringComparison.OrdinalIgnoreCase)) return OldPostProbe.Run(args);
        if (outDir.Equals("coldrag", StringComparison.OrdinalIgnoreCase)) return ColDragProbe.Run(args);
        if (outDir.Equals("buyform", StringComparison.OrdinalIgnoreCase)) return BuyFormProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- waraqfit [پوشه]
        //  ورق با عکسِ صاحب ریپو (۱۴۰۵/۰۷/۱۲): دیوارِ ستون‌ها، قرائتِ پمپ از پارچه،
        //  جملهٔ شیفت در PDF و کیفیتِ پیش‌نمایشِ چاپ
        if (outDir.Equals("waraqfit", StringComparison.OrdinalIgnoreCase)) return WaraqFit.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- historyfit [پوشه]
        //  تاریخچه‌ها با خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۲)
        if (outDir.Equals("historyfit", StringComparison.OrdinalIgnoreCase)) return HistoryFit.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- round13 [پوشه]
        //  فهرستِ نُه‌تاییِ صاحب ریپو (۱۴۰۵/۰۷/۱۳)
        if (outDir.Equals("round13", StringComparison.OrdinalIgnoreCase)) return Round13Probe.Run(args);
        //  «مفاد و ضرر: کادرهای برابر + کشوی ماه و سال · مخزن: عنوانِ وسط و کادرِ جمله‌ها» (۱۴۰۵/۰۷/۱۳)
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- plstore [پوشه]
        if (outDir.Equals("plstore", StringComparison.OrdinalIgnoreCase)) return ProfitStorageProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- round14 [پوشه]
        if (outDir.Equals("round14", StringComparison.OrdinalIgnoreCase)) return Round14Probe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- layoutcycle [پوشه]
        //  «در دارک مود نوشته‌ها می‌روند سمتِ چپ» (۱۴۰۵/۰۷/۱۵) — چرخهٔ چیدمان و نوشتهٔ چپ‌چینِ ناخواسته
        if (outDir.Equals("layoutcycle", StringComparison.OrdinalIgnoreCase)) return LayoutCycleProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- waraqscroll [پوشه]
        //  «داخلِ ورق اسکرول پرپر می‌شود و گیر می‌کند» (۱۴۰۵/۰۷/۱۵)
        if (outDir.Equals("waraqscroll", StringComparison.OrdinalIgnoreCase)) return WaraqScrollProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- round15 [پوشه]
        //  سربرگ (تمِ رادیویی، تاریخ، ساعتِ خودِ برنامه) · ترتیبِ بخش‌ها · رسیدِ پارچه (۱۴۰۵/۰۷/۱۵)
        if (outDir.Equals("round15", StringComparison.OrdinalIgnoreCase)) return Round15Probe.Run(args);
        if (outDir.Equals("round16", StringComparison.OrdinalIgnoreCase)) return Round16Probe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- moremenu
        //  کشوییِ «☰ کارها»ی هفت بخش — باز کردن و زدنِ واقعی (۱۴۰۵/۰۷/۱۶)
        if (outDir.Equals("moremenu", StringComparison.OrdinalIgnoreCase)) return MoreMenuProbe.Run();
        if (outDir.Equals("bindsweep", StringComparison.OrdinalIgnoreCase)) return BindSweep.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- chatroom [پوشه]
        if (outDir.Equals("chatroom", StringComparison.OrdinalIgnoreCase)) return ChatProbe.Run(args);
        if (outDir.Equals("groupchat", StringComparison.OrdinalIgnoreCase)) return GroupChatLive.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- livestack <live.json> [پوشه]
        //  برنامهٔ واقعی با پنلِ خانگیِ واقعی و سرورِ حسابِ واقعی — بی هیچ نشانی
        if (outDir.Equals("livestack", StringComparison.OrdinalIgnoreCase)) return LiveStackProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- signuptrial <live.json> [پوشه]
        //  «حساب ساختم و کد را زدم، ولی ۳۰ روزِ آزمایشی را ندادند» — همان راه، از خودِ صفحهٔ ورود
        if (outDir.Equals("signuptrial", StringComparison.OrdinalIgnoreCase)) return SignUpTrialProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- linkstates <live.json> [پوشه]
        if (outDir.Equals("linkstates", StringComparison.OrdinalIgnoreCase)) return LinkStatesProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- plantiers <live.json>   (سه پلن روی پشتهٔ واقعی)
        if (outDir.Equals("plantiers", StringComparison.OrdinalIgnoreCase)) return PlanTiersLiveProbe.Run(args);
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- oldacct <live.json> [پوشه]
        if (outDir.Equals("oldacct", StringComparison.OrdinalIgnoreCase)) return OldAccountProbe.Run(args);
        if (outDir.Equals("pumpmirror", StringComparison.OrdinalIgnoreCase)) return PumpMirrorProbe.Run(args);
        //  «تست بزن ببین لاگین می‌شود، کد بزنی چه می‌شود، حساب ساخته می‌شود یا نه»
        if (outDir.Equals("cloudlogin", StringComparison.OrdinalIgnoreCase)) return CloudLoginProbe.Run();
        //  «تو کادرها + @ # ﷼ ( ) ؟ ؛ : , . نوشته نمی‌شوند»
        if (outDir.Equals("inputchars", StringComparison.OrdinalIgnoreCase)) return InputCharsProbe.Run();

        //  «آن عکسِ آدم‌ها را فوری کن و برنامه را با یک عکس سنگین نکن»
        if (outDir.Equals("loginart", StringComparison.OrdinalIgnoreCase)) return LoginArtProbe.Run();
        //  «سرور روشن است اما برنامه می‌گوید خاموش»
        if (outDir.Equals("serverdot", StringComparison.OrdinalIgnoreCase)) return ServerDotProbe.Run();
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- lanreach <homelab-panel/server> [پوشه]
        if (outDir.Equals("lanreach", StringComparison.OrdinalIgnoreCase)) return LanReachProbe.Run(args);
        //  شش خانهٔ کدِ ایمیلی و چراغِ همگام‌سازی در نوارِ پایین (بندهای ۴ و ۱۳)
        if (outDir.Equals("syncui", StringComparison.OrdinalIgnoreCase)) return SyncProbe.Run();
        // ══ «عوض کردنِ تم خط‌ها را کج می‌کند؟» ══════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- themeflip
        if (outDir.Equals("themeflip", StringComparison.OrdinalIgnoreCase)) return ThemeFlipAudit.Run();
        // ══ «موقعِ اسکرول لگ می‌زند؟» ═════════════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- scrollperf
        // ══ «بخشی که تویش نیستم هیچ مصرفی نداشته باشد» ═══════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- idle
        if (outDir.Equals("idle", StringComparison.OrdinalIgnoreCase)) return IdleAudit.Run();
        if (outDir.Equals("scrollperf", StringComparison.OrdinalIgnoreCase))
        {
            ScrollPerf.Why = args.Length > 1 && args[1].Equals("why", StringComparison.OrdinalIgnoreCase);
            ScrollPerf.Trace = args.Length > 1 && args[1].Equals("trace", StringComparison.OrdinalIgnoreCase);
            ScrollPerf.Cards = args.Length > 1 && args[1].Equals("cards", StringComparison.OrdinalIgnoreCase);
            ScrollPerf.Vip = args.Length > 1 && args[1].Equals("vip", StringComparison.OrdinalIgnoreCase);
            return ScrollPerf.Run();
        }
        if (args.Length > 1 && args[0].Equals("themediff", StringComparison.OrdinalIgnoreCase))
            return ThemeFlipAudit.RunDiff(args[1], args.Length > 2 ? args[2] : null);
        // ══ «پنج سال استفاده از اپ» — کندی و باگ با دفترِ پنج‌ساله ═══════════
        //     dotnet run --project PumpYaqobi.UiTests -- years
        if (outDir.Equals("tensync", StringComparison.OrdinalIgnoreCase)) return TenSyncProbe.Run(args);
        //     dotnet run … -- livesync <live.json> a|b <پوشهٔ مشترک>   (دو کامپیوتر، حلقهٔ واقعی)
        if (outDir.Equals("livesync", StringComparison.OrdinalIgnoreCase)) return LiveSyncProbe.Run(args);
        if (outDir.Equals("years", StringComparison.OrdinalIgnoreCase)) return YearsAudit.Run();
        // ══ «برنامه چرا دیر باز می‌شود؟» — اجرای سرد، مرحله به مرحله ═════════
        //     dotnet run --project PumpYaqobi.UiTests -- startup
        if (outDir.Equals("startup", StringComparison.OrdinalIgnoreCase)) return StartupAudit.Run();
        // ══ «پردهٔ لودینگ کارش را می‌کند؟» ═════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- warm
        if (outDir.Equals("warm", StringComparison.OrdinalIgnoreCase)) return WarmAudit.Run();
        // ══ «بازگشت به صفحهٔ اصلی کند است» — با دفترِ چندساله ═══════════════
        //     dotnet run --project PumpYaqobi.UiTests -- dashperf
        if (outDir.Equals("dashperf", StringComparison.OrdinalIgnoreCase)) return DashPerf.Run();
        // ══ عکسِ صفحهٔ چاپ و «تنظیمِ ورق» با گزارشِ واقعی ══════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- printshot <پوشه>
        if (args.Length > 1 && args[0].Equals("printshot", StringComparison.OrdinalIgnoreCase)) return PrintShot.Run(args[1]);
        if (args.Length > 1 && args[0].Equals("printpages", StringComparison.OrdinalIgnoreCase)) return PrintPages.Run(args[1]);
        if (args.Length > 1 && args[0].Equals("cellshot", StringComparison.OrdinalIgnoreCase)) return CellShot.Run(args[1]);
        // ══ سه صفحهٔ بخشِ فاکتور، بلند و کامل ═══════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- invshot <پوشه>
        if (args.Length > 1 && args[0].Equals("invshot", StringComparison.OrdinalIgnoreCase)) return InvoiceShot.Run(args[1]);
        // ══ عکسِ سه حالتِ آغاز: لودینگ، قفل، صفحهٔ اصلی ═════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -- startshot <پوشه>
        if (args.Length > 1 && args[0].Equals("startshot", StringComparison.OrdinalIgnoreCase)) return InvoiceShot.Startup(args[1]);
        if (outDir.Equals("gridperf", StringComparison.OrdinalIgnoreCase)) return GridPerf.Run();
        if (outDir.Equals("cardperf", StringComparison.OrdinalIgnoreCase)) return GridPerf.Cards();

        // ══ حالتِ «اسکنِ کاملِ برنامه» ═════════════════════════════════════
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- fullscan
        //     dotnet run --project PumpYaqobi.UiTests -c Release -- fullscan quick
        // خواستهٔ صاحب ریپو: «بعد هر اپدیت همه برنامه از اول تا اخر اسکن بشه».
        // چرایی و فهرستِ سنجه‌ها در ‎FullScan‎ نوشته شده.
        if (outDir.Equals("fullscan", StringComparison.OrdinalIgnoreCase))
            return FullScan.Run(args.Length > 1 && args[1].Equals("quick", StringComparison.OrdinalIgnoreCase));

        Directory.CreateDirectory(outDir);

        // دیتابیسِ موقت — عکس‌گیری هرگز به دادهٔ واقعیِ کاربر دست نمی‌زند
        var tmpDb = Path.Combine(Path.GetTempPath(), "pump-shots-" + Guid.NewGuid().ToString("N"), "pump.db");
        PumpYaqobi.App.Services.AppHost.Start(tmpDb);
        //  ⛔ نصبِ تازه از ۱۴۰۵/۰۷/۰۷ **بی‌رمز** باز می‌شود و صفحهٔ قفل ندارد.
        //  این سنجه همان مسیرِ رمزدار را می‌سنجد، پس رمز را خودش می‌گذارد.
        if (PumpYaqobi.App.Services.AppHost.Current.Auth.NeedsFirstRun()) PumpYaqobi.App.Services.AppHost.Current.Auth.CreateFirstAdmin("1234");

        //  سنجه با نصبِ **پلن‌دار** می‌دود — وگرنه داشبورد و مفاد/ضرر و
        //  تاریخچه‌ها قفل‌اند و باز نمی‌شوند. شرحش در `FakeLicense`؛ خودِ
        //  قفل در بندِ ۱۷ی `verify` و در `EntitlementsTests` سنجیده می‌شود.
        FakeLicense.Grant();


        AppBuilder.Configure<PumpYaqobi.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var win = new MainWindow { Width = 1440, Height = 900 };
        win.Show();
        Pump(win);

        // ۱) صفحهٔ قفل — همان چیزی که کاربر اول می‌بیند
        Shot(win, Path.Combine(outDir, "00-lock.png"));

        // ۲) ورود با رمزِ نخستین اجرا، سپس هر تم یک عکس
        var vm = (MainViewModel)win.DataContext!;
        vm.Lock.Password = "1234";
        LockIn.Wait(vm.Lock);
        Wait(win, Task.CompletedTask);
        Pump(win);

        Seed.Fill(PumpYaqobi.App.Services.AppHost.Current);

        // داشبورد پیش از پر شدنِ دیتابیس ساخته شده بود — یک‌بار از نو بخواند
        if (vm.Sections.FirstOrDefault(s => s.Id == "dashboard")
            is PumpYaqobi.App.ViewModels.Sections.DashboardSectionViewModel dash)
            Wait(win, dash.RefreshAsync());

        // ۳) هر تم یک عکس از داشبورد — و یک عکسِ چهارتایی (داشبورد، مخزن، شرکت‌ها،
        //    تنظیمات) تا صاحب ریپو تم‌ها را کنارِ هم ببیند و یکی را برگزیند
        foreach (var theme in PumpTheme.All)
        {
            ThemeManager.Apply(theme);
            Pump(win);
            Shot(win, Path.Combine(outDir, "theme-" + theme.Id + ".png"));

            var parts = new List<string>();
            foreach (var id in new[] { "dashboard", "storage", "noinv", "settings" })
            {
                if (vm.Sections.FirstOrDefault(s => s.Id == id) is not { } sec) continue;
                Wait(win, vm.GoAsync(sec));
                Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
                var f = Path.Combine(outDir, "theme-" + theme.Id + "-" + id + ".png");
                Shot(win, f);
                parts.Add(f);
            }
            ThemeShot.Compose(parts, Path.Combine(outDir, "theme-" + theme.Id + "-4up.png"));
            foreach (var f in parts) File.Delete(f);
        }
        // ‎PUMP_SHOT_THEME=gold‎ ⇒ همهٔ عکس‌های بخش‌ها با تمِ تیره — برای دیدنِ باگ‌های دارک
        ThemeManager.Apply(string.Equals(Environment.GetEnvironmentVariable("PUMP_SHOT_THEME"), "gold", StringComparison.OrdinalIgnoreCase)
            ? PumpTheme.Gold : PumpTheme.Blue);
        if (vm.Sections.FirstOrDefault(s => s.Id == "dashboard") is { } home) Wait(win, vm.GoAsync(home));

        // ۴) هر بخش یک عکس — چیزی تحویل نمی‌دهیم که ندیده باشیم
        var n = 0;
        foreach (var sec in vm.Sections)
        {
            Wait(win, vm.GoAsync(sec));
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, $"{++n:00}-{sec.Id}.png"));
        }

        // ۴٫۵) زیربخش‌ها — «قرض‌های کهنه»، «تخلیهٔ تانکر»، «مدیریت داده‌ها» و
        //      مانندِ آن‌ها دکمهٔ نوار ندارند و از دلِ بخشِ خودشان باز می‌شوند.
        //      بی این حلقه، هیچ عکسی از آن‌ها گرفته نمی‌شد.
        foreach (var parent in vm.Sections)
        {
            foreach (var sub in parent.SubSections)
            {
                Wait(win, vm.GoAsync(parent));
                parent.ShowSub(sub); Wait(win, vm.LastSubOpen ?? Task.CompletedTask);
                Pump(win);
                Dispatcher.UIThread.RunJobs();
                Pump(win);
                Shot(win, Path.Combine(outDir, $"{++n:00}-sub-{sub.Id}.png"));
                parent.OpenSub = null;
            }
        }

        // ۴٫۵ب) خودِ پروفایل — نه صفحهٔ ورود
        //
        // ⚠️ عکسِ ۲۰ عمداً صفحهٔ **ورود** است، چون دیتابیسِ آزمون حسابی ندارد
        // و همان چیزی است که کاربرِ تازه می‌بیند. ولی صفحهٔ پروفایل هم باید
        // دیده شود، پس همان‌جا «بعداً» را می‌زنیم و دوباره عکس می‌گیریم.
        if (vm.Sections.FirstOrDefault(s => s.Id == "account")
            is PumpYaqobi.App.ViewModels.Sections.AccountSectionViewModel acc)
        {
            Wait(win, vm.GoAsync(acc));
            acc.SkipPumpCommand.Execute(null);
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "20b-account-profile.png"));
            acc.OpenAccountPageCommand.Execute(null);
        }

        // ۴٫۶) «زیان ناشی از افزایش قیمت» — کادرِ خالی، منتظرِ فرمولِ تازهٔ صاحب ریپو
        if (vm.Sections.FirstOrDefault(s => s.Id == "debt") is { } debtSec
            && debtSec.SubSections.OfType<PumpYaqobi.App.ViewModels.Sections.PriceLossSectionViewModel>().FirstOrDefault() is { } pl)
        {
            Wait(win, vm.GoAsync(debtSec));
            debtSec.OpenSub = pl;
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, $"{++n:00}-priceloss-empty.png"));
            debtSec.OpenSub = null;
        }

        // ۵) صفحهٔ حسابِ یک قرض‌دار — مهم‌ترین صفحهٔ برنامه
        if (vm.Sections.FirstOrDefault(s => s.Id == "debt") is PumpYaqobi.App.ViewModels.Sections.DebtSectionViewModel debt)
        {
            Wait(win, vm.GoAsync(debt));
            Pump(win);
            Wait(win, debt.RefreshAsync());
            Round14Probe.WaitForCommand(win, debt.OpenCommand.ExecuteAsync(debt.Cards.FirstOrDefault()));
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "20-debt-person.png"));

            // «جدول جدید» → صفحهٔ جدول‌های آرشیو، با سربرگِ حسابِ زنده و ردیف‌های ویرایش‌شدنی
            if (debt.Person?.Current is { } cur)
            {
                PumpYaqobi.App.Services.Dialogs.ConfirmHook = (_, _) => true;
                Wait(win, cur.NewTableCommand.ExecuteAsync(null));
                PumpYaqobi.App.Services.Dialogs.ConfirmHook = null;
                Wait(win, cur.ToggleArchivesCommand.ExecuteAsync(null));
                Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
                Shot(win, Path.Combine(outDir,"20b-debt-archive.png"));
                if (debt.Overlay is PumpYaqobi.App.ViewModels.Sections.DebtArchivePageViewModel arch) {
                    arch.Archives.First().IsOpen = true;
                    Shot(win, Path.Combine(outDir, "archive-open.png"));
                }
                Wait(win,debt.CloseOverlayAsync());
                Wait(win,cur.OpenHawalasCommand.ExecuteAsync(null));
                Shot(win,Path.Combine(outDir,"hawala.png"));
                Wait(win, debt.CloseOverlayAsync());
                Pump(win);
            }
        }

        if (vm.Sections.FirstOrDefault(s => s.Id == "noinv") is PumpYaqobi.App.ViewModels.Sections.CompanySectionViewModel comp)
        {
            Wait(win, vm.GoAsync(comp));
            Pump(win);
            Wait(win, comp.RefreshAsync());
            comp.OpenCommand.Execute(comp.Cards.FirstOrDefault());
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "21-company-page.png"));

            // صفحه‌های روییِ حساب: خریدها، جدول‌های آرشیو (بعد از «جدول جدید»)، جستجوی خرید
            if (comp.Page is { } cp)
            {
                Wait(win, comp.OpenPurchasesAsync(cp.Entity, null, null));
                Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
                Shot(win, Path.Combine(outDir, "21b-company-purchases.png"));
                comp.CloseOverlay(); Pump(win);

                PumpYaqobi.App.Services.Dialogs.ConfirmHook = (_, _) => true;
                Wait(win, cp.NewTableCommand.ExecuteAsync(null));
                PumpYaqobi.App.Services.Dialogs.ConfirmHook = null;
                Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
                Shot(win, Path.Combine(outDir, "21c-company-after-newtable.png"));
                Wait(win, comp.OpenArchiveAsync(cp.Entity, cp.Fuel));
                Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
                Shot(win, Path.Combine(outDir, "21d-company-archive.png"));
                comp.CloseOverlay(); Pump(win);

                Wait(win, comp.OpenSearchAsync(cp.Entity.Id));
                if (comp.Overlay is PumpYaqobi.App.ViewModels.Sections.CompanySearchPageViewModel sp)
                {
                    sp.QtyText = "20";
                    Wait(win, sp.RunCommand.ExecuteAsync(null));
                }
                Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
                Shot(win, Path.Combine(outDir, "21e-company-search.png"));
                comp.CloseOverlay(); Pump(win);
            }
        }

        if (vm.Sections.FirstOrDefault(s => s.Id == "waraq") is PumpYaqobi.App.ViewModels.Sections.WaraqSectionViewModel wq)
        {
            Wait(win, vm.GoAsync(wq));
            Pump(win);
            Wait(win, wq.ReloadAsync());
            wq.OpenCommand.Execute(wq.Sheets.FirstOrDefault());
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "22-waraq-page.png"));
        }

        if (vm.Sections.FirstOrDefault(s => s.Id == "shifts") is PumpYaqobi.App.ViewModels.Sections.ParchaSectionViewModel pr)
        {
            Wait(win, vm.GoAsync(pr));
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "23-parcha.png"));
        }

        if (vm.Sections.FirstOrDefault(s => s.Id == "amanat")
            is PumpYaqobi.App.ViewModels.Sections.AmanatSectionViewModel am)
        {
            Wait(win, vm.GoAsync(am));
            Pump(win);
            // «📊 خلاصه و ابزارها» ⇐ «⚙️ تنظیمات مدیر» — کادرِ ضریب‌ها باز، عکس، بسته
            am.OpenToolsCommand.Execute(null);
            am.ToggleFeeCommand.Execute(null);
            am.ToggleSettingsCommand.Execute(null);
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "24-amanat-settings.png"));
            am.ToggleSettingsCommand.Execute(null);
            am.CloseToolsCommand.Execute(null);
            Pump(win);
            am.OpenCommand.Execute(am.Cards.FirstOrDefault());
            am.Page?.ToggleWhatIfCommand.Execute(null);
            if (am.Page is { } amp) amp.WiLiters = "100000";
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);
            Shot(win, Path.Combine(outDir, "24-amanat-account.png"));
        }

        if(vm.Sections.OfType<PumpYaqobi.App.ViewModels.Sections.StorageSectionViewModel>().FirstOrDefault() is {} tank) {
            Wait(win, vm.GoAsync(tank)); Pump(win);
            tank.OpenBuyCommand.Execute(null); Pump(win);
            Shot(win,Path.Combine(outDir,"tank-buy.png"));tank.CancelBuyCommand.Execute(null);
            tank.OpenDipCommand.Execute(null); Pump(win);
            Shot(win,Path.Combine(outDir,"tank-dip.png"));tank.CloseDipCommand.Execute(null);
        }
        if(vm.Sections.OfType<PumpYaqobi.App.ViewModels.Sections.HistorySectionViewModel>().FirstOrDefault() is {} h) {
            Wait(win, vm.GoAsync(h)); Pump(win);
            foreach(var (key,title) in PumpYaqobi.Services.Data.HistoryService.Kinds) {
                Wait(win,h.OpenAsync(key));Pump(win);
                Shot(win,Path.Combine(outDir,"history-"+key+".png"));Wait(win,h.BackCommand.ExecuteAsync(null));
            }
        }
        if (Environment.GetEnvironmentVariable("FUELBASE_GALLERY_ONLY") == "1") return 0;
        var failures = CheckShortcuts(win, vm);

        if (Environment.GetEnvironmentVariable("PUMP_PROBE") == "1"
            && vm.Sections.FirstOrDefault(s => s.Id == "chakana") is { } ck)
        { Wait(win, vm.GoAsync(ck)); Pump(win); }

        // ابزارِ عیب‌یابی: پهنای واقعیِ ستون‌های جدولِ چکنه
        if (Environment.GetEnvironmentVariable("PUMP_PROBE") == "1")
        {
            foreach (var g in win.GetVisualDescendants().OfType<Avalonia.Controls.DataGrid>())
            {
                Console.WriteLine("— جدول —");
                foreach (var c in g.Columns)
                    Console.WriteLine($"   [{c.Header}] w={c.ActualWidth:0} type={c.GetType().Name}");
                break;
            }
        }

        Console.WriteLine("عکس‌ها در: " + Path.GetFullPath(outDir));
        return failures;
    }



    /// <summary>
    /// ══ آزمونِ میانبرها روی پنجرهٔ واقعی ═══════════════════════════════════
    /// آزمون‌های ‎PumpYaqobi.Tests‎ قرارداد را می‌سنجند (‎IRowBatchHost‎ و…)، ولی
    /// نه سیم‌کشی‌اش را: این‌که رویدادِ کلید اصلاً به ‎ShortcutService‎ می‌رسد،
    /// که بافرِ چندرقمی درست جمع می‌شود، و که کار دقیقاً هنگامِ <b>رها شدنِ</b>
    /// کلید انجام می‌گیرد. آن‌ها فقط با کلیدِ واقعی روی پنجرهٔ واقعی ثابت
    /// می‌شوند — و همین‌جا می‌شود.
    /// </summary>
    private static int CheckShortcuts(Window win, MainViewModel vm)
    {
        var bad = 0;
        void Check(string what, bool ok)
        {
            Console.WriteLine((ok ? "  ✔ " : "  ✖ ") + what);
            if (!ok) bad++;
        }

        Console.WriteLine("── میانبرهای صفحه‌کلید ──");

        // ⚠️ از ۳.۱.۱۴۵ ‎Alt+عدد‎ بخش است و ‎Ctrl+Shift+عدد‎ کارت (Shortcuts.cs) —
        //    این سنجه تا ۱۴۰۵/۰۷/۱۳ هنوز کلیدهای وارونهٔ قدیم را می‌زد و سه بار سرخ بود.
        void AltDigits(params PhysicalKey[] keys)
        {
            foreach (var k in keys)
            {
                win.KeyPressQwerty(k, RawInputModifiers.Alt);
                win.KeyReleaseQwerty(k, RawInputModifiers.Alt);
            }
            win.KeyReleaseQwerty(PhysicalKey.AltLeft, RawInputModifiers.None);
            Pump(win);
        }

        // ── Alt+3 → بخشِ سوم ──
        AltDigits(PhysicalKey.Digit3);
        Check("Alt+3 → " + vm.Current?.Id, vm.Current?.Id == vm.Sections[2].Id);

        // ── عددِ دو رقمی: Alt+1 سپس 2 → بخشِ دوازدهم ──
        AltDigits(PhysicalKey.Digit1, PhysicalKey.Digit2);
        Check("Alt+1,2 → بخشِ ۱۲ (" + vm.Current?.Id + ")", vm.Current?.Id == vm.Sections[11].Id);

        // ── «۰» یعنی دهمین بخش، نه صفرم ──
        AltDigits(PhysicalKey.Digit0);
        Check("Alt+0 → بخشِ ۱۰ (" + vm.Current?.Id + ")", vm.Current?.Id == vm.Sections[9].Id);

        // ── Ctrl+عدد روی یک بخشِ دفتری: ردیف افزوده شود ──
        var exp = vm.Sections.First(x => x.Id == "expenses");
        Wait(win, vm.GoAsync(exp));
        var table = vm.RowHost;
        if (table is null) { Check("جدولِ «مصارف» شناخته نشد", false); return bad; }

        var before = table.RowCount;
        win.KeyPressQwerty(PhysicalKey.Digit4, RawInputModifiers.Control);
        win.KeyReleaseQwerty(PhysicalKey.Digit4, RawInputModifiers.Control);
        win.KeyReleaseQwerty(PhysicalKey.ControlLeft, RawInputModifiers.None);
        Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
        Check($"Ctrl+4 → ۴ ردیف افزوده شد ({before} → {table.RowCount})", table.RowCount == before + 4);

        // ── Shift+عدد: همان‌قدر برداشته شود ──
        var mid = table.RowCount;
        win.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.Digit3, RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
        Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
        Check($"Shift+3 → ۳ ردیف حذف شد ({mid} → {table.RowCount})", table.RowCount == mid - 3);

        // ── ردیفِ کافی نیست → هیچ کاری نکند ──
        var keep = table.RowCount;
        win.KeyPressQwerty(PhysicalKey.Digit9, RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.Digit9, RawInputModifiers.Shift);
        win.KeyPressQwerty(PhysicalKey.Digit9, RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.Digit9, RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
        Pump(win); Dispatcher.UIThread.RunJobs(); Pump(win);
        Check($"Shift+99 با ردیفِ ناکافی → دست‌نخورده ({keep})", table.RowCount == keep);

        // ── Ctrl+Shift+عدد: حسابِ شمارهٔ ۱ در قرض‌داران باز شود ──
        var debt = vm.Sections.First(x => x.Id == "debt");
        Wait(win, vm.GoAsync(debt));
        debt.CloseOpenPage();
        Pump(win);
        var openBefore = debt.ActivePage is not null;
        var openTime = System.Diagnostics.Stopwatch.StartNew();
        win.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.Control | RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.Digit1, RawInputModifiers.Control | RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.ControlLeft, RawInputModifiers.Shift);
        win.KeyReleaseQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
        // Account reads complete off the UI thread. Measure the actual keyboard-to-open path.
        while (debt.ActivePage is null && openTime.Elapsed < TimeSpan.FromSeconds(5))
        {
            Pump(win);
            Thread.Sleep(1);
        }
        Check($"Ctrl+Shift+1 → حسابِ کارتِ ۱ ({openTime.ElapsedMilliseconds} ms)",
              !openBefore && debt.ActivePage is not null);

        return bad;
    }

    /// <summary>
    /// انتظارِ «پمپ‌شونده». نخِ رابط کاربری همین نخ است، پس
    /// <c>GetAwaiter().GetResult()</c> رویِ کاری که ادامه‌اش را به همین نخ
    /// برمی‌گرداند قفل می‌کرد و عکس‌گیری وسطِ کار می‌خوابید. این‌جا به‌جای
    /// مسدود کردن، حلقهٔ رویداد چرخانده می‌شود تا کار واقعاً تمام شود.
    /// </summary>
    private static void Wait(Window w, Task t)
    {
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!t.IsCompleted && DateTime.UtcNow < end)
        {
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            Thread.Sleep(5);
        }
        if (!t.IsCompleted) { Console.WriteLine("  ⚠ کار در ۳۰ ثانیه تمام نشد"); return; }
        t.GetAwaiter().GetResult();          // خطا اگر بود، همین‌جا بالا بیاید
        Pump(w);
    }

    /// <summary>چند دورِ چیدمان/رسم تا صفحه واقعاً ساخته شود.</summary>
    private static void Pump(Window w)
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
        }
    }

    private static void Shot(Window w, string path)
    {
        for (int l=0;l<5;l++){ Pump(w); Thread.Sleep(42); }
        PumpYaqobi.App.Services.AppHost.Current.Toasts.Visible=false; Pump(w);
        using(var advance=w.CaptureRenderedFrame()){}
        Pump(w);Thread.Sleep(35);Pump(w);
        var page=w.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(v=>v.Name=="PageScroll" && v.IsEffectivelyVisible);
        if(page!=null){page.Offset=new Vector(0,0);Pump(w);}
        using(var repaint=w.CaptureRenderedFrame()){} Pump(w);using var frame = w.CaptureRenderedFrame();
        if (frame is null) { Console.WriteLine("  ✖ عکس گرفته نشد: " + path); return; }
        frame.Save(path);
        if(page!=null && page.Viewport.Height > 100 && !path.Contains("theme-") && !path.Contains("history-")){
            var more=page.Extent.Height-page.Viewport.Height;
            var count=Math.Min(6,(int)Math.Ceiling(more/(page.Viewport.Height*0.9)));
            if(more>8 && count>0){
                for(int ix=1;ix<=count;ix++){
                    page.Offset=new Vector(0,more*ix/count);Pump(w);
                    using(var repaint=w.CaptureRenderedFrame()){} Pump(w);using var pic=w.CaptureRenderedFrame();
                    pic?.Save(path.Replace(".png","-p"+(ix+1)+".png"));
                }
                page.Offset=new Vector(0,0);Pump(w);
            }
        }
        Console.WriteLine("  ✔ " + Path.GetFileName(path));
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  سنجشِ اسکرول
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// برای هر بخش می‌گوید: محتوا چقدر بلند است، پنجره چقدر جا دارد، و اگر
    /// بلندتر است آیا ‎ScrollViewer‎ی هست که واقعاً بتواند به تهش برساند.
    ///
    /// پنجره عمداً در کوچک‌ترین اندازهٔ مجاز (‎MinWidth×MinHeight‎) باز می‌شود:
    /// در ۱۴۴۰×۹۰۰ بیشترِ بخش‌ها اصلاً سرریز نمی‌کنند و سنجش بی‌نتیجه می‌ماند.
    /// </summary>
    /// <summary>
    /// کوتاه‌ترین بلندیِ پذیرفتنی برای جدولِ یک بخش. کمتر از این یعنی فیلتر و
    /// جمع‌ها جای جدول را خورده‌اند و کاربر فقط سرِ ستون‌ها را می‌بیند.
    /// </summary>
    private const double MinGridHeight = 120;

    private static int ScrollAudit()
    {
        var tmpDb = Path.Combine(Path.GetTempPath(), "pump-scroll-" + Guid.NewGuid().ToString("N"), "pump.db");
        PumpYaqobi.App.Services.AppHost.Start(tmpDb);
        //  ⛔ نصبِ تازه از ۱۴۰۵/۰۷/۰۷ **بی‌رمز** باز می‌شود و صفحهٔ قفل ندارد.
        //  این سنجه همان مسیرِ رمزدار را می‌سنجد، پس رمز را خودش می‌گذارد.
        if (PumpYaqobi.App.Services.AppHost.Current.Auth.NeedsFirstRun()) PumpYaqobi.App.Services.AppHost.Current.Auth.CreateFirstAdmin("1234");

        //  سنجه با نصبِ **پلن‌دار** می‌دود — وگرنه داشبورد و مفاد/ضرر و
        //  تاریخچه‌ها قفل‌اند و باز نمی‌شوند. شرحش در `FakeLicense`؛ خودِ
        //  قفل در بندِ ۱۷ی `verify` و در `EntitlementsTests` سنجیده می‌شود.
        FakeLicense.Grant();


        AppBuilder.Configure<PumpYaqobi.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var win = new MainWindow { Width = 1000, Height = 640 };
        win.Show();
        Pump(win);

        var vm = (MainViewModel)win.DataContext!;
        vm.Lock.Password = "1234";
        LockIn.Wait(vm.Lock);
        Wait(win, Task.CompletedTask);
        Pump(win);
        Seed.Fill(PumpYaqobi.App.Services.AppHost.Current);

        Console.WriteLine();
        Console.WriteLine("بخش                  سرریز؟   بلندیِ صفحه / جا    اسکرول  درونی     جدول      درست؟");
        Console.WriteLine(new string('-', 74));

        var broken = new List<string>();

        foreach (var sec in vm.Sections)
        {
            Wait(win, vm.GoAsync(sec));
            Pump(win);
            Dispatcher.UIThread.RunJobs();
            Pump(win);

            // ریشهٔ محتوای همین بخش — همان ‎ContentControl‎ی که بخش داخلش است
            var host = win.GetVisualDescendants().OfType<ContentControl>()
                          .FirstOrDefault(c => ReferenceEquals(c.Content, sec));
            if (host is null) { Console.WriteLine($"{sec.Id,-20} — میزبان پیدا نشد"); continue; }

            // ══ اسکرولِ صفحه ══════════════════════════════════════════════
            // از این نسخه، اسکرول یکی است و مالِ کلِ پنجره (‎PageScroll‎) —
            // مثلِ سایت. پس بلندیِ محتوا را از همان می‌پرسیم، نه از
            // اسکرول‌ویورِ درونِ بخش (که دیگر وجود ندارد).
            var page = win.GetVisualDescendants().OfType<ScrollViewer>()
                          .FirstOrDefault(v => v.Name == "PageScroll");

            var avail = page?.Viewport.Height ?? host.Bounds.Height;
            var wanted = page?.Extent.Height ?? host.Bounds.Height;
            var overflows = wanted > avail + 1;

            // ══ جدول ══════════════════════════════════════════════════════
            // ⚠️ با **نوعِ** واقعی می‌سنجیم، نه با نامِ کلاس: بدنهٔ بیشترِ
            // بخش‌ها ‎c:ExcelGrid‎ است که فرزندِ ‎DataGrid‎ است.
            var grid = host.GetVisualDescendants().OfType<DataGrid>()
                           .FirstOrDefault(g => g.IsEffectivelyVisible);
            var gridH = grid?.Bounds.Height ?? 0;

            // جدولِ خالی حقِ کوتاه بودن دارد — سرِ ستون‌ها تنها همین‌قدر است.
            // «له‌شده» یعنی از چیزی که خودش می‌خواهد کوتاه‌تر شده، آن هم تا
            // زیرِ حدِ خواندنی.
            var gridWants = grid?.DesiredSize.Height ?? 0;
            var squashed = grid is not null
                        && gridH + 1 < Math.Min(MinGridHeight, gridWants);

            // ══ هیچ اسکرولِ درونی نباید بلغزد ══════════════════════════════
            // قاعدهٔ صریحِ صاحب ریپو: «تا وقتی نوارِ بخش‌ها به سقف نچسبیده،
            // محتوای بخش نباید تکان بخورد.» هر اسکرول‌ویورِ درونِ بخش این را
            // می‌شکند، چون چرخِ ماوس اولْ آن را می‌لغزاند نه صفحه را. پس
            // اسکرول‌ویورهایی را می‌شماریم که واقعاً چیزی برای لغزاندن دارند.
            var inner = host.GetVisualDescendants().OfType<ScrollViewer>()
                            .Count(v => v.Extent.Height > v.Viewport.Height + 1);

            // ══ و اسکرولِ خودِ جدول ════════════════════════════════════════
            //
            // ⚠️ این شمارشِ بالا جدول را نمی‌گرفت: ‎DataGrid‎ی آوالونیا برای
            // ردیف‌هایش ‎ScrollViewer‎ ندارد؛ خودش می‌لغزاند و فقط یک
            // ‎ScrollBar‎ دارد. برای همین «کادرِ محدودی که ردیفِ ۴۰ و ۵۰ تویش
            // گیر می‌کرد» از چشمِ این سنجش افتاده بود و صاحب ریپو باید
            // خودش گزارشش می‌کرد.
            //
            // قاعده روشن است: جدول باید هم‌قدِ ردیف‌هایش بلند شود و صفحه
            // بلندتر گردد — پس نوارِ لغزشِ عمودیِ جدول نباید چیزی برای
            // لغزاندن داشته باشد.
            var vbar = grid?.GetVisualDescendants().OfType<ScrollBar>()
                            .FirstOrDefault(b => b.Orientation == Orientation.Vertical);

            // ⚠️ یک استثناء که **اندازه‌گیری** ساختش، نه سلیقه: جدولی که
            // ردیف‌هایش از یک صفحه بیشتر شده، سرِ همان یک صفحه می‌ایستد و
            // نوارِ لغزشِ خودش را به‌عمد دارد. بی این تنگنا، ‎DataGrid‎ هر
            // ردیف را واقعاً می‌سازد و گاوصندوقِ ۲۰۰ ردیفی ۴٫۶ ثانیه طول
            // می‌کشد (‎ledgerperf‎). آن‌چه ممنوع است کادرِ **کوچک** است —
            // همان که ردیفِ ۴۰ و ۵۰ را قایم می‌کرد — نه ایستادن سرِ یک صفحه.
            var atScreenCap = grid is not null && avail > 0 && gridH >= avail - 1;
            var caged = vbar is not null && vbar.Maximum > 1 && !atScreenCap;

            var ok = page is not null && !squashed && inner == 0 && !caged;

            var mark = ok ? (overflows ? "✔" : "—") : "✖";
            if (caged) Console.WriteLine($"        ⚠️ {sec.Id}: جدول داخلِ کادر گیر کرده "
                                       + $"(لغزشِ درونی تا {vbar!.Maximum:0} پیکسل)");
            Console.WriteLine($"{sec.Id,-20} {(overflows ? "بله" : "نه"),-8} "
                            + $"{wanted,6:0} / {avail,-6:0}      {(page is not null ? "صفحه" : "—"),-6} "
                            + $"{(inner > 0 ? $"درونی {inner}" : "        "),-9} "
                            + $"{(grid is not null ? $"جدول {gridH,4:0}" : "         ")}  {mark}");

            if (!ok) broken.Add(sec.Id);
        }

        Console.WriteLine();
        if (broken.Count == 0)
        {
            Console.WriteLine("✅ همهٔ بخش‌ها با اسکرولِ صفحه می‌لغزند و هیچ‌کدام اسکرولِ درونی ندارند");
            return 0;
        }

        Console.WriteLine("❌ این بخش‌ها با مدلِ سایت نمی‌خوانند — یا اسکرولِ صفحه پیدا"
                        + $" نشد، یا اسکرولِ درونی دارند، یا جدولشان از {MinGridHeight:0}"
                        + " پیکسل کوتاه‌تر شده:");
        foreach (var b in broken) Console.WriteLine("   • " + b);
        return 1;
    }
}
