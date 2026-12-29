using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Printing;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Reporting.Pdf;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>
/// ══ گزارش پایان ماه ════════════════════════════════════════════════════════
/// رونوشتِ ‎renderMonthReport‎ · ‎_mrCompute‎ · ‎_mrAllKeys‎.
///
/// فقط نمایش است: از پارچه‌ها، مصارف، خریدها، رسیدها، گاوصندوق و تخلیهٔ تانکر
/// جمع می‌شود و روی هیچ حسابی اثر نمی‌گذارد.
///
/// ⚠️ «مفاد» و «نتیجهٔ خالص» پشتِ همان اجازه‌ای هستند که بخشِ مفاد/ضرر دارد
/// (‎ViewProfit‎ — در نسخهٔ وب رمزِ جداگانه بود). بدونِ آن اجازه، به‌جای عدد
/// قفل نشان داده می‌شود، نه صفر — صفرِ دروغ بدتر از قفل است.
/// </summary>
public sealed partial class MonthReportSectionViewModel : SectionViewModel
{
    private readonly AppHost _host;
    private MonthReportSource? _src;
    private CancellationTokenSource? _reading;

    public MonthReportSectionViewModel(AppHost host)
        : base("monthreport", "profit", "گزارش ماهانه")
    {
        _host = host;
        ProfitVeil.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(Recalc);
        Picker = new YearMonthPicker(k => { if (k.Length > 0 && k != Month) Month = k; });
    }

    /// <summary>کشوی سال و ماه (۱۴۰۵/۰۷/۱۴). ⛔ ماه همان <see cref="Month"/> است؛ این فقط نما است.</summary>
    public YearMonthPicker Picker { get; }

    public ObservableCollection<string> Months { get; } = new();

    [ObservableProperty] private string? _month;

    [ObservableProperty] private string _netText = "—";
    [ObservableProperty] private string _netBrushKey = "Pump.Text";
    [ObservableProperty] private string _netGrowthText = "—";
    [ObservableProperty] private string _salesText = "—";
    [ObservableProperty] private string _salesSubText = "";
    [ObservableProperty] private string _petrolText = "—";
    [ObservableProperty] private string _petrolSubText = "";
    [ObservableProperty] private string _dieselText = "—";
    [ObservableProperty] private string _dieselSubText = "";
    [ObservableProperty] private string _profitText = "🔒";
    [ObservableProperty] private string _profitSubText = "";
    [ObservableProperty] private string _extraText = "—";
    [ObservableProperty] private string _expenseText = "—";
    [ObservableProperty] private string _expenseSubText = "";
    [ObservableProperty] private string _rasidText = "—";
    [ObservableProperty] private string _rasidSubText = "";
    [ObservableProperty] private string _buyText = "—";
    [ObservableProperty] private string _buySubText = "";
    [ObservableProperty] private string _safeText = "—";
    [ObservableProperty] private string _safeSubText = "";
    [ObservableProperty] private string _tankerText = "—";
    [ObservableProperty] private string _tankerSubText = "";

    /// <summary>بی اجازهٔ «مفاد/ضرر»، مفاد و نتیجهٔ خالص قفل می‌مانند.</summary>
    /// <summary>
    /// نقشِ بی اجازه، **یا** رمزِ «مفاد/ضرر» هنوز زده نشده (‎ProfitVeil‎) —
    /// همان پرده‌ای که داشبورد، نوارِ بالا و پارچه دارند؛ PDFِ همین گزارش هم.
    /// </summary>
    public bool ProfitLocked => !_host.Permissions.Can(Permission.ViewProfit) || ProfitVeil.Hidden;

    public string MonthLabel => Label(Month);

    partial void OnMonthChanged(string? v)
    {
        OnPropertyChanged(nameof(MonthLabel));
        Recalc();
    }

    protected override Task LoadAsync() => ReloadSourceAsync();

    /// <summary>
    /// ⛔ فعال‌سازیِ این بخش فقط دفترِ دیتابیس را دوباره می‌خواند، پس با
    /// <c>PumpDbContext.Version</c>ِ دست‌نخورده اصلاً صدا زده نمی‌شود —
    /// ریشهٔ «هر بخش رو باز می‌کنم جدول‌ها یک ثانیه بعد میان» (۱۴۰۵/۰۷/۰۵).
    /// شرحش بالای <see cref="SectionViewModel.ActivationOnlyReadsDb"/>.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;

    public override Task OnActivatedAsync() => ReloadSourceAsync();
    public override bool ActivationRepeatsLoad => true;

    private async Task ReloadSourceAsync()
    {
        var ledger = _host.DbPath;
        _reading?.Cancel();
        using var read = _reading = new CancellationTokenSource();
        MonthReportSource source;
        try { source = await _host.Tools.MonthlyStatementAsync(read.Token); }
        catch (OperationCanceledException) when (read.IsCancellationRequested) { return; }
        finally { if (_reading == read) _reading = null; }
        if (read.IsCancellationRequested || ledger != _host.DbPath) return;
        _src = source;
        var keys = _host.Tools.MonthKeys(_src);

        var keep = Month;
        Months.Clear();
        foreach (var k in keys) Months.Add(k);

        Month = keep is not null && keys.Contains(keep) ? keep : keys.FirstOrDefault();
        Picker.Load(Months, Month);
        Recalc();
    }

    /// <summary>«اسد 1405» — همان ‎_monthLabel‎ی نسخهٔ وب.</summary>
    private static string Label(string? key) => Shamsi.MonthLabel(key);

    private static string Round(decimal v) =>
        Shamsi.Money(Math.Round(v, 0, MidpointRounding.AwayFromZero));

    private static string GrowthText(int? pct) =>
        pct is null ? "—" : (pct > 0 ? "+" : "") + Shamsi.Money(pct.Value) + "٪";

    /// <summary>
    /// ‎pdfMonthReport()‎ — ورقِ همین ماه.
    ///
    /// ⚠️ برخلافِ نسخهٔ وب که بی اجازهٔ «مفاد/ضرر» اصلاً سند نمی‌ساخت، این‌جا
    /// ورق ساخته می‌شود و فقط همان دو خانهٔ قفلی «🔒» می‌مانند — بقیهٔ گزارش
    /// قفلی ندارد و نگه داشتنش هیچ چیزی را محافظت نمی‌کرد.
    /// </summary>
    [RelayCommand]
    private Task PdfAsync()
    {
        if (_src is null || Month is null) return Task.CompletedTask;

        var src = _src;
        var key = Month;
        var cur = _host.Tools.Month(src, key);
        var prev = _host.Tools.Month(src, MonthReportService.PrevKey(key));
        var input = new MonthEndReportInput(Label(key), cur, prev, ProfitLocked, DocDates.Line());

        return Documents.ShowAsync(() => new MonthEndReport(input), "گزارش ماه " + Label(key));
    }

    /// <summary>
    /// شورا چ۵ — «گزارشِ ماهانهٔ پمپ» برای بانک و اتحادیه: فروش، خرید، مخزنِ هر
    /// تیل (اولِ ماه ⇐ آخرِ ماه) و خلاصه. فقط‌خواندنی؛ مفاد پشتِ همان پرده.
    /// </summary>
    [RelayCommand]
    private async Task MonthlyPdfAsync()
    {
        if (_src is null || Month is null) return;
        var src = _src;
        var key = Month;
        var dips = await _host.Tools.AllDipsAsync();
        var pm = new PumpMonthlyService();
        var input = new PumpMonthlyInput(
            Label(key), _host.Tools.Month(src, key),
            pm.Tank(Domain.Enums.FuelType.Petrol, key, src.Purchases, src.Reports, dips),
            pm.Tank(Domain.Enums.FuelType.Diesel, key, src.Purchases, src.Reports, dips),
            ProfitLocked, DocDates.Line());
        await Documents.ShowAsync(() => new PumpMonthlyReport(input), "گزارشِ ماهانهٔ پمپ " + Label(key));
    }

    private void Recalc()
    {
        if (_src is null || Month is null) return;

        var cur = _host.Tools.Month(_src, Month);
        var prev = _host.Tools.Month(_src, MonthReportService.PrevKey(Month));
        var locked = ProfitLocked;

        NetText = locked ? "🔒" : Round(cur.Net) + " افغانی";
        NetBrushKey = locked ? "Pump.Muted" : cur.Net >= 0m ? "Pump.Ok" : "Pump.Danger";
        NetGrowthText = locked
            ? "با اجازهٔ «مفاد / ضرر» باز می‌شود"
            : (cur.Net >= 0m ? "✅ مفاد خالص" : "❌ ضرر خالص")
              + " · نسبت به ماه قبل: " + GrowthText(MonthReportService.Growth(cur.Net, prev.Net));

        SalesText = Round(cur.Sales) + " افغانی";
        SalesSubText = "🛢️ " + Round(cur.Liters) + " لیتر · نسبت به ماه قبل: "
                     + GrowthText(MonthReportService.Growth(cur.Sales, prev.Sales));

        PetrolText = Round(cur.Petrol.Amount) + " افغانی";
        PetrolSubText = Round(cur.Petrol.Liters) + " لیتر · "
                      + Shamsi.Money(cur.Petrol.Parcha) + " پارچه";

        DieselText = Round(cur.Diesel.Amount) + " افغانی";
        DieselSubText = Round(cur.Diesel.Liters) + " لیتر · "
                      + Shamsi.Money(cur.Diesel.Parcha) + " پارچه";

        ProfitText = locked ? "🔒" : Round(cur.Profit) + " افغانی";
        ProfitSubText = locked ? "با اجازهٔ مفاد/ضرر باز می‌شود"
            : "نسبت به ماه قبل: " + GrowthText(MonthReportService.Growth(cur.Profit, prev.Profit));

        ExtraText = Round(cur.Extra) + " افغانی";

        ExpenseText = Round(cur.Expenses) + " افغانی";
        ExpenseSubText = "نسبت به ماه قبل: "
                       + GrowthText(MonthReportService.Growth(cur.Expenses, prev.Expenses));

        RasidText = Round(cur.Rasid) + " افغانی";
        RasidSubText = Shamsi.Money(cur.RasidCount) + " رسید در این ماه";

        BuyText = Round(cur.BuyPetrol.Liters + cur.BuyDiesel.Liters) + " لیتر";
        BuySubText = "⛽ " + Round(cur.BuyPetrol.Liters) + " لیتر · 🟤 "
                   + Round(cur.BuyDiesel.Liters) + " لیتر — جمله "
                   + Round(cur.BuyPetrol.Amount + cur.BuyDiesel.Amount) + " افغانی";

        SafeText = "بردگی " + Round(cur.SafeBardagi);
        SafeSubText = "ماندگی " + Round(cur.SafeMandagi);

        TankerText = Shamsi.Money(cur.TankerCount) + " تخلیه";
        TankerSubText = cur.TankerShort > 0m
            ? "⚠️ جمله کم‌آمد: " + Round(cur.TankerShort) + " لیتر"
            : "کم‌آمدی ثبت نشده";
    }
}
