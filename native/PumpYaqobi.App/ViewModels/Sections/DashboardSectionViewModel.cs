using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Domain;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یکی از پنج کارتِ بالای داشبورد (‎.dash-card‎).</summary>
public sealed partial class DashCardViewModel : ObservableObject
{
    public DashCardViewModel(string title, string colorKey, string? goSection)
    { _title = title; ColorKey = colorKey; GoSection = goSection; }

    public string ColorKey { get; }
    public string? GoSection { get; }

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _value = "0";
    /// <summary>خطِ رشد: «↑ ۲۴٪ نسبت به دیروز» یا متنِ ثابتِ کارت‌های بی‌رشد.</summary>
    [ObservableProperty] private string _delta = "";
    [ObservableProperty] private string _deltaColorKey = "Pump.Muted";
    [ObservableProperty] private string _sub = "";

    /// <summary>‎_dashDelta‎ — پیکان، درصد و «نسبت به …».</summary>
    public void SetDelta(int? pct, string word)
    {
        if (pct is null)
        {
            Delta = "داده کافی برای مقایسه نیست";
            DeltaColorKey = "Pump.Muted";
            return;
        }
        var v = Math.Max(-999, Math.Min(999, pct.Value));
        var arrow = v > 0 ? "↑" : v < 0 ? "↓" : "•";
        Delta = $"{arrow} {Math.Abs(v)}٪ نسبت به {word}";
        DeltaColorKey = v > 0 ? "Pump.Ok" : v < 0 ? "Pump.Danger" : "Pump.Muted";
    }

    /// <summary>‎_dashDeltaTxt‎ — همان خط، ولی بدونِ درصد (مثلِ کارتِ قرض‌داران).</summary>
    public void SetDeltaText(string t) { Delta = t; DeltaColorKey = "Pump.Muted"; }
}

/// <summary>یک ردیفِ «وضعیت سوخت‌ها» (‎.fs-row‎).</summary>
public sealed class FuelStatusViewModel
{
    public required string Icon { get; init; }
    public required string Name { get; init; }
    public required string State { get; init; }
    public required string ColorKey { get; init; }
    public required double Percent { get; init; }
    public required string PercentText { get; init; }
    public required string CurrentText { get; init; }
    public required string CapacityText { get; init; }
    public required string GoSection { get; init; }
}

/// <summary>یک قلمِ فهرستِ «آخرین هشدارها» (‎_dashAlertItems‎).</summary>
public sealed class DashAlertViewModel
{
    public required string Icon { get; init; }
    public required string Text { get; init; }
    public required string Sub { get; init; }
    /// <summary>دستورِ کارِ همان هشدار (‎AlertItem.Action‎) — «به او دیگر پطرول ندهید».</summary>
    public string Action { get; init; } = "";
    public bool HasAction => Action.Length > 0;
    public required string ColorKey { get; init; }
    public string? GoSection { get; init; }
    /// <summary>هشدارِ واقعی است (‎cls !== 'ok'‎) و در شمارشِ زنگ می‌آید.</summary>
    public required bool IsReal { get; init; }
}

/// <summary>یک ستونِ نمودارِ فروش (‎.db-col‎).</summary>
public sealed partial class DashBarViewModel : ObservableObject
{
    public required int Index { get; init; }
    public required string Label { get; init; }
    /// <summary>بلندیِ ستون به درصد — همان ‎data-h‎، دستِ‌کم ۲.</summary>
    public required double Height { get; init; }
    public required string Tip { get; init; }
    [ObservableProperty] private bool _isSelected;
}

/// <summary>یک ردیفِ «آخرین فروش‌ها».</summary>
public sealed class DashRecentViewModel
{
    public required string Date { get; init; }
    public required string When { get; init; }
    public required string Fuel { get; init; }
    public required string Money { get; init; }
    public required string Liters { get; init; }
    public required string GoSection { get; init; }
}

/// <summary>یک سوخت روی «موجودی مخازن».</summary>
public sealed class DashTankLegendViewModel
{
    public required string Name { get; init; }
    public required string ColorKey { get; init; }
    public required string Line { get; init; }
    public required double Share { get; init; }
}

/// <summary>
/// ══ داشبورد ═════════════════════════════════════════════════════════════════
/// همان صفحه‌ای که ‎#sec-dashboard‎ نشان می‌دهد: نوارِ بالا، پنج کارتِ آماری،
/// «وضعیت سوخت‌ها / روند فروش / موجودی مخازن»، و «آخرین هشدارها / نمودار فروش /
/// آخرین فروش‌ها».
///
/// ⚠️ داشبورد فقط می‌خواند. هیچ‌کدام از این محاسبه‌ها چیزی در پایگاه داده
/// نمی‌نویسند — درست مثلِ نسخهٔ وب.
/// </summary>
public sealed partial class DashboardSectionViewModel : SectionViewModel
{
    private readonly AppHost _host;
    private readonly DashboardService _calc = new();
    private readonly MainViewModel _main;

    private DashInput _db = new();
    private List<DashBucket> _disp = new();
    private int _slot;
    private decimal _petrolStock, _dieselStock, _petrolCap, _dieselCap, _threshold;

    public DashboardSectionViewModel(AppHost host, MainViewModel main)
        : base("dashboard", "dashboard", "داشبورد")
    {
        _host = host; _main = main;
        //  ⛔ رمزِ «مفاد/ضرر» خطِ مفادِ نمودار و «مفاد»ِ هر ستون را هم می‌پوشاند
        ProfitVeil.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(TrendProfitShown));
            OnPropertyChanged(nameof(ProfitVeiled));
            if (_disp.Count > 0) BuildBars(_barSel);
        });
    }

    /// <summary>خطِ «مفاد» — تا رمزِ مفاد زده نشده خالی (‎ProfitVeil‎).</summary>
    public IReadOnlyList<double> TrendProfitShown => ProfitVeil.Hidden ? Array.Empty<double>() : TrendProfit;
    public bool ProfitVeiled => ProfitVeil.Hidden;
    partial void OnTrendProfitChanged(IReadOnlyList<double> value) => OnPropertyChanged(nameof(TrendProfitShown));
    private int _barSel;

    // ── کارت‌های بالا ────────────────────────────────────────────────────────
    public DashCardViewModel AlertsCard { get; } = new("هشدارها", "Pump.Danger", null);
    public DashCardViewModel SalesCard { get; } = new("فروش تیل امروز", "Pump.Ok", "shifts");
    public DashCardViewModel DebtCard { get; } = new("الباقی قرض‌داران", "Pump.Info", "debt");
    public DashCardViewModel ExpenseCard { get; } = new("مصارف امروز", "Pump.Accent", "expenses");
    public DashCardViewModel SafeCard { get; } = new("موجودی گاوصندوق", "Pump.Ok", "safe");

    public IReadOnlyList<DashCardViewModel> Cards => new[]
        { AlertsCard, SalesCard, DebtCard, ExpenseCard, SafeCard };

    public ObservableCollection<FuelStatusViewModel> FuelStatus { get; } = new();
    public ObservableCollection<DashAlertViewModel> Alerts { get; } = new();
    public ObservableCollection<DashBarViewModel> Bars { get; } = new();
    public ObservableCollection<DashRecentViewModel> Recent { get; } = new();
    public ObservableCollection<DashTankLegendViewModel> TankLegend { get; } = new();

    // ── وضعیتِ نوارِ بالا و پایین ─────────────────────────────────────────────
    [ObservableProperty] private string _greeting = "سلام 👋";
    [ObservableProperty] private string _userName = "مدیر سیستم";
    [ObservableProperty] private string _clock = "00:00:00";
    [ObservableProperty] private string _dateLine = "";
    [ObservableProperty] private int _bellCount;
    [ObservableProperty] private string _footNote = "";
    [ObservableProperty] private string _searchText = "";

    // ── انتخاب‌ها ────────────────────────────────────────────────────────────
    [ObservableProperty] private DashRange _range = DashRange.Day;
    [ObservableProperty] private DashFuel _fuel = DashFuel.All;
    [ObservableProperty] private int? _selectedIndex;

    public bool IsRangeDay => Range == DashRange.Day;
    public bool IsRangeWeek => Range == DashRange.Week;
    public bool IsRangeMonth => Range == DashRange.Month;
    public bool IsRangeYear => Range == DashRange.Year;
    public bool IsFuelAll => Fuel == DashFuel.All;
    public bool IsFuelPetrol => Fuel == DashFuel.Petrol;
    public bool IsFuelDiesel => Fuel == DashFuel.Diesel;

    // ── متن‌های ساختهٔ رندر ──────────────────────────────────────────────────
    [ObservableProperty] private string _chartSub = "";
    [ObservableProperty] private string _areaSub = "";
    [ObservableProperty] private string _detailDate = "";
    [ObservableProperty] private string _detailMoney = "";
    [ObservableProperty] private string _detailLiters = "";
    [ObservableProperty] private string _detailCount = "";
    [ObservableProperty] private string _detailFuel = "";
    [ObservableProperty] private string _detailGrowth = "";
    [ObservableProperty] private string _detailGrowthColorKey = "Pump.Muted";
    [ObservableProperty] private double _donutPercent;
    [ObservableProperty] private string _donutPercentText = "0٪";
    [ObservableProperty] private string _donutNote = "";
    /// <summary>سهمِ پطرول از کلِ ظرفیت — کمانِ اولِ دایره.</summary>
    [ObservableProperty] private double _donutPetrolShare;
    [ObservableProperty] private double _donutDieselShare;

    /// <summary>نقاطِ «روند فروش» (لیتر) برای رسمِ سطحی، از چپ به راست.</summary>
    [ObservableProperty] private IReadOnlyList<double> _areaValues = Array.Empty<double>();
    [ObservableProperty] private IReadOnlyList<string> _areaLabels = Array.Empty<string>();
    /// <summary>روندِ «مفاد» و «مصارف» — همان دو خطِ زیرِ نمودارِ ستونی.</summary>
    [ObservableProperty] private IReadOnlyList<double> _trendProfit = Array.Empty<double>();
    [ObservableProperty] private IReadOnlyList<double> _trendExpense = Array.Empty<double>();

    partial void OnRangeChanged(DashRange v)
    {
        SelectedIndex = null;
        foreach (var n in new[] { nameof(IsRangeDay), nameof(IsRangeWeek), nameof(IsRangeMonth), nameof(IsRangeYear) })
            OnPropertyChanged(n);
        Render();
    }

    partial void OnFuelChanged(DashFuel v)
    {
        foreach (var n in new[] { nameof(IsFuelAll), nameof(IsFuelPetrol), nameof(IsFuelDiesel), nameof(TrendSub) })
            OnPropertyChanged(n);
        Render();
    }

    [RelayCommand] private void SetRange(string r) => Range = r switch
    {
        "week" => DashRange.Week, "month" => DashRange.Month, "year" => DashRange.Year, _ => DashRange.Day,
    };

    [RelayCommand] private void SetFuel(string f) => Fuel = f switch
    {
        "petrol" => DashFuel.Petrol, "diesel" => DashFuel.Diesel, _ => DashFuel.All,
    };

    // ══ دو تبِ کارتِ روند (۱۴۰۵/۰۷/۱۹) ══════════════════════════════════════
    //  خواستهٔ صاحب ریپو: «روندِ مفاد و مصارف را از زیرِ نمودارِ فروش جدا کن… یک
    //  کادر/تبِ جداگانه که با انتخابش روندِ مفاد و مصارف نمایش داده شود و با
    //  انتخابِ روندِ فروشِ تیل، نمودارِ فروشِ تیل دوباره.» ⛔ فقط کدام نمودار
    //  دیده شود؛ هر دو از همان ‎_disp‎ ساخته می‌شوند و هیچ عددی عوض نمی‌شود.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrendSale), nameof(IsTrendProfit), nameof(TrendTitle), nameof(TrendSub))]
    private bool _showProfitTrend;

    public bool IsTrendSale => !ShowProfitTrend;
    public bool IsTrendProfit => ShowProfitTrend;
    public string TrendTitle => ShowProfitTrend ? "روندِ مفاد و مصارف" : "روندِ فروشِ تیل";
    public string TrendSub => ShowProfitTrend
        ? "مفاد (" + DashboardService.FuelWord(Fuel) + ") و مصارف، در همان بازه‌های نمودارِ فروش"
        : AreaSub;

    partial void OnAreaSubChanged(string value) => OnPropertyChanged(nameof(TrendSub));

    [RelayCommand] private void SetTrendTab(string t) => ShowProfitTrend = t == "profit";

    [RelayCommand] private void SelectBar(DashBarViewModel? b)
    {
        if (b is null) return;
        SelectedIndex = b.Index;
        Render();
    }

    /// <summary>
    /// لینک‌های داشبورد. شناسه می‌تواند زیربخش هم باشد (مثلاً ‎oldloans‎)، پس
    /// از ‎GoByIdAsync‎ می‌رود که هر دو را می‌شناسد — نه از جست‌وجوی دستی در
    /// ‎Sections‎ که فقط هجده بخشِ نوار را دارد.
    /// </summary>
    [RelayCommand] private void Go(string? section)
    {
        //  کاشیِ «هشدارها» بخشِ خودش را ندارد ⇒ همان فهرستِ هشدارها
        if (string.IsNullOrEmpty(section)) { OpenAlerts(); return; }
        AlertsOpen = false;
        _ = _main.GoByIdAsync(section);
    }

    /// <summary>
    /// فهرستِ هشدارها باز است (۱۴۰۵/۰۷/۱۴). ⛔ پیش از این زنگ همهٔ هشدارها را
    /// با «·» پشتِ سرِ هم در **یک** توست می‌ریخت — «یک خطِ طولانی که نه خوانده
    /// می‌شود نه جدا جداست». حالا هر هشدار کارتِ خودش را دارد، با دستورِ کارش.
    /// </summary>
    [ObservableProperty] private bool _alertsOpen;

    public string AlertsTitle => $"🔔 هشدارها — {BellCount} مورد";

    /// <summary>زنگِ بالا — همان ‎dashBellClick‎، ولی فهرست، نه یک پیامِ یک‌خطی.</summary>
    [RelayCommand]
    private void Bell()
    {
        if (AlertsOpen) { AlertsOpen = false; return; }
        OpenAlerts();
    }

    private void OpenAlerts()
    {
        if (!Alerts.Any(a => a.IsReal)) { _host.Toast("🔔 اعلان تازه‌ای نیست — همه‌چیز مرتب است", ToastKind.Ok); return; }
        OnPropertyChanged(nameof(AlertsTitle));
        AlertsOpen = true;
    }

    [RelayCommand] private void CloseAlerts() => AlertsOpen = false;

    // ══ شروعِ سریع (شورا، ث۱) ═══════════════════════════════════════════════
    //  پنج گام برای پمپ‌دارِ تازه. ⛔ هر «شد» از حقیقتِ همان لحظه است و این‌جا
    //  هیچ چیزی نوشته نمی‌شود. پارچه و ورق فقط تا «هنوز نیست» پرسیده می‌شوند —
    //  همین که یک بار «هست» شد، دیگر هیچ دستورِ دیتابیسی برایش زده نمی‌شود.
    public ObservableCollection<QuickStep> QuickSteps { get; } = new();
    [ObservableProperty] private bool _showQuickStart;
    [ObservableProperty] private string _quickStartTitle = "";
    private bool _qsParcha, _qsWaraq, _qsForced;
    private const string QsHiddenKey = "quickstart:hidden";

    /// <summary>دوباره بسنج و چک‌لیست را بچین.</summary>
    public async Task RefreshQuickStartAsync()
    {
        try
        {
            if (!_qsParcha || !_qsWaraq)
            {
                if (!_qsParcha) _qsParcha = await _host.ParchaData.AnyShiftAsync();
                if (!_qsWaraq) _qsWaraq = await _host.WaraqData.AnyNamedTxnAsync();
            }
            var cap = _host.Settings.GetString("tankCapacity_petrol").Length > 0
                   || _host.Settings.GetString("tankCapacity_diesel").Length > 0;
            var steps = QuickStart.Steps(
                account: !string.IsNullOrWhiteSpace(AppSettings.Load().CloudAccountToken),
                pumpName: QuickStart.HasPumpName(_host.Settings.GetString(PumpYaqobi.Services.Data.SettingsService.StationName)),
                capacity: cap, parcha: _qsParcha, waraq: _qsWaraq);
            QuickSteps.Clear();
            foreach (var st in steps) QuickSteps.Add(st);
            var done = steps.Count(x => x.Done);
            QuickStartTitle = $"🚀 شروعِ سریع — {done} از {steps.Count}";
            ShowQuickStart = _qsForced || (!QuickStart.AllDone(steps) && !Hints.IsSeen(QsHiddenKey));
        }
        catch { /* چک‌لیست رفاه است؛ داشبورد نباید به‌خاطرش بشکند */ }
    }

    /// <summary>«نشانم بده» — همان بخش، و کادرِ درست برجسته.</summary>
    [RelayCommand]
    private async Task ShowStepAsync(QuickStep? step)
    {
        if (step is null) return;
        await _main.GoByIdAsync(step.Section);
        //  نامِ پمپ کادرش در گامِ «پمپ»ِ صفحهٔ حساب است — همان دکمهٔ «‹ برگشت به گامِ پمپ»
        if (step.Id == QuickStart.PumpName && _main.Account.SignedIn) _main.Account.BackToPumpCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var root = PumpYaqobi.App.Controls.Spot.Root;
            if (root is null || PumpYaqobi.App.Controls.Spot.Show(root, step.Spot) is null)
                _host.Toast("👉 " + step.Title + " — " + step.Hint, ToastKind.Info);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>«بستن» — تا همیشه روی همین کامپیوتر؛ از «🚀 راهنمای شروع» برمی‌گردد.</summary>
    [RelayCommand]
    private void HideQuickStart() { Hints.Mark(QsHiddenKey); _qsForced = false; ShowQuickStart = false; }

    /// <summary>«🚀 راهنمای شروع» — حتی اگر همه شده باشد.</summary>
    [RelayCommand]
    private async Task OpenQuickStartAsync() { _qsForced = true; await RefreshQuickStartAsync(); }

    /// <summary>برگهٔ یک‌صفحه‌ایِ «یک شیفت در ۵ دقیقه».</summary>
    [RelayCommand]
    private Task QuickStartPdfAsync() =>
        PumpYaqobi.App.Printing.Documents.ShowAsync(() => new PumpYaqobi.Reporting.Pdf.QuickStartReport(), "یک شیفت در ۵ دقیقه");

    protected override async Task LoadAsync() { await RefreshQuickStartAsync(); await RefreshAsync(); }

    /// <summary>داشبورد خلاصهٔ بقیهٔ بخش‌هاست، پس هر بارِ ورود از نو خوانده می‌شود.</summary>
    public override async Task OnActivatedAsync() { await RefreshQuickStartAsync(); await RefreshAsync(); }
    public override bool ActivationRepeatsLoad => true;

    /// <summary>خواندنِ دوبارهٔ همهٔ منبع‌ها و رسمِ صفحه.</summary>
    /// <summary>نسخهٔ داده و روزی که این عددها برایش حساب شده‌اند.</summary>
    private (long Version, string Day) _shownFor = (-1, "");

    private IReadOnlyList<ParchaReport>? _latest;
    private CancellationTokenSource? _dashboardRead;
    private Task? _activeRead;
    private string? _activeLedger;

    protected override void OnVisibilityChanged(bool shown)
    {
        if (!shown) _dashboardRead?.Cancel();
    }

    public async Task RefreshAsync()
    {
        var ledger = _host.DbPath;
        if (new FileInfo(ledger).Length < 256L * 1024 * 1024)
        {
            _latest = null;
            await RefreshInlineAsync();
            return;
        }
        if (_activeRead != null && ledger == _activeLedger && _dashboardRead?.IsCancellationRequested == false)
        {
            var pending = _dashboardRead;
            try { await _activeRead; }
            catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
            return;
        }
        var stamp = (PumpYaqobi.Services.Data.DataVersion.Current, Shamsi.Today());
        if (_shownFor == stamp && ledger == _activeLedger) return;
        _dashboardRead?.Cancel();
        using var cancel = _dashboardRead = new CancellationTokenSource();
        _activeLedger = ledger;
        try { await (_activeRead = ReadLargeAsync(ledger, stamp, cancel.Token)); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally
        {
            if (_dashboardRead == cancel) { _dashboardRead = null; _activeRead = null; }
        }
    }

    private async Task ReadLargeAsync(string ledger, (long Version, string Day) stamp, CancellationToken ct)
    {
        var year = int.Parse(Shamsi.Of(AppClock.Now)[..4]);
        var (storage, companies, company, debtors, invoices) =
            (_host.StorageData, _host.Companies, _host.Company, _host.Debtors, _host.Invoices);
        var threshold = _host.Settings.GetDecimal(PumpYaqobi.Services.Data.SettingsService.LowStockThreshold, 1000m);
        var result = await Task.Run(async () =>
        {
            var data = storage.ReadDashboard(year, threshold, ct);
            var pt = await storage.TankLevelsAsync(FuelType.Petrol, ct);
            var dt = await storage.TankLevelsAsync(FuelType.Diesel, ct);
            var active = await debtors.ActiveTotalsAsync(ct);
            var total = active.All.Albaqi;
            var summary = companies.DashboardBalances(company, ct);
            var info = new DashDebtInfo(total, await debtors.CountAsync(ct: ct), await invoices.CountAsync(ct), summary.Positive);
            return (data, pt, dt, active, info);
        }, ct);
        if (ct.IsCancellationRequested || ledger != _host.DbPath) return;
        _db = result.data.Charts;
        _latest = result.data.Recent;
        _threshold = threshold;
        (_petrolStock, _dieselStock) = (result.data.Petrol, result.data.Diesel);
        (_petrolTanks, _dieselTanks) = (result.pt, result.dt);
        _petrolCap = _host.Settings.GetDecimal("tankCapacity_petrol", 0m);
        _dieselCap = _host.Settings.GetDecimal("tankCapacity_diesel", 0m);
        _debtByFuel = (result.active.All.Albaqi, result.active.Petrol.Albaqi, result.active.Diesel.Albaqi);
        _debt = result.info;
        FootNote = (_host.Settings.GetString(PumpYaqobi.Services.Data.SettingsService.StationName)
                    is { Length: > 0 } sn ? sn : "سامانهٔ مدیریتِ پمپ بنزین")
                   + " — نسخهٔ " + Update.AppVersion.Current;
        Render();
        _shownFor = stamp;
    }

    private async Task RefreshInlineAsync()
    {
        // «بازگشت به صفحهٔ اصلی» با پنج سال داده ۱٫۴ ثانیه بود — هر بار همهٔ
        // گزارش‌ها و دو سال مصرف از نو. تا چیزی ذخیره نشده و روز عوض نشده،
        // همان عددهای قبلی درست‌اند.
        var stamp = (PumpYaqobi.Services.Data.DataVersion.Current, Shamsi.Today());
        if (stamp == _shownFor) return;
        _shownFor = stamp;

        var petrolReports = await _host.StorageData.ReportsAsync(FuelType.Petrol);
        var dieselReports = await _host.StorageData.ReportsAsync(FuelType.Diesel);

        // ══ فقط آن‌قدر که لازم است، نه کلِ دفتر ══════════════════════════════
        //
        // گزارشِ صاحب ریپو: «بازگشت به صفحهٔ اصلی هم همان‌جور کند است.»
        //
        // ⚠️ و سنجش گفت چرا: این‌جا ‎ListAsync(null)‎ بود — یعنی **همهٔ
        // مصارف و همهٔ ردیف‌های گاوصندوقِ همهٔ سال‌ها** با هر بار برگشتن به
        // داشبورد به شیءِ کامل درمی‌آمدند. با دانهٔ کوچکِ آزمون دیده نمی‌شد؛
        // ‎dashperf‎ با شش هزار ردیف گرفتش: ۲۲۲ میلی‌ثانیه فقط خواندنِ داده،
        // و خطی با شمارِ ردیف بالا می‌رفت.
        //
        // ۱) مصارف: ‎ExpQuick‎ بیش از «امروز / هفته / ماه / سال» نمی‌خواهد.
        //    ⚠️ ولی «هفته» می‌تواند از سرِ سال به سالِ پیش برگردد، پس سالِ
        //    پیش هم خوانده می‌شود — دو سال، نه همهٔ سال‌ها.
        var year = Shamsi.Of(AppClock.Now)[..4];
        var prev = (int.Parse(year) - 1).ToString();
        var expenses = await _host.ExpenseLedger.ListAsync(year + "/");
        expenses = (await _host.ExpenseLedger.ListAsync(prev + "/")).Concat(expenses).ToList();
        //    ⛔ ولی نوارِ «سال» شش ستون و یک سالِ پایه دارد (‎MakeBuckets‎) — تا
        //    شش سال پیش. آن سال‌ها فقط تاریخ و مبلغ، نه کلِ شیء؛ وگرنه ستونِ سالِ
        //    پیش‌تر «۰» و رشدش «داده کافی نیست» بود (۱۴۰۵/۰۷/۲۸).
        for (var y = int.Parse(year) - 6; y < int.Parse(prev); y++)
            expenses.AddRange(await _host.ExpenseLedger.SelectAsync(
                e => new Expense { DateShamsi = e.DateShamsi, Amount = e.Amount }, y + "/"));

        // ۲) گاوصندوق: ‎SafeBalance‎ ماندهٔ **همهٔ تاریخ** را می‌خواهد، پس
        //    ردیف‌ها را نمی‌شود کم کرد — ولی چهار ستون بس است، نه کلِ شیء.
        //    ⛔ تاریخ هم: «ورود/خروج»ِ کارت (‎Series‎) ردیفِ بی‌تاریخ را رد می‌کند
        //    و تا ۱۴۰۵/۰۷/۲۸ همیشه «ورود ۰ · خروج ۰» بود.
        var safe = await _host.SafeLedger.SelectAsync(e => new SafeEntry
        {
            DateShamsi = e.DateShamsi,
            Kind = e.Kind,
            Amount = e.Amount,
            Currency = e.Currency,
        });

        _db = new DashInput
        {
            Reports = petrolReports.Concat(dieselReports).ToList(),
            Expenses = expenses,
            SafeEntries = safe,
        };

        _threshold = _host.Settings.GetDecimal(
            PumpYaqobi.Services.Data.SettingsService.LowStockThreshold, 1000m);

        var pPur = await _host.StorageData.PurchasesAsync(FuelType.Petrol);
        var dPur = await _host.StorageData.PurchasesAsync(FuelType.Diesel);
        // اصلاحِ میله‌زنی این‌جا هم شمرده می‌شود، وگرنه داشبورد و صفحهٔ مخزن
        // دو عددِ مختلف نشان می‌دادند
        var pDip = await _host.StorageData.DipsAsync(FuelType.Petrol);
        var dDip = await _host.StorageData.DipsAsync(FuelType.Diesel);
        _petrolStock = _host.Storage.Tank(pPur, petrolReports, _threshold, pDip).Current;
        _dieselStock = _host.Storage.Tank(dPur, dieselReports, _threshold, dDip).Current;
        //  مخزن‌های شماره‌دار (۱۴۰۵/۰۷/۲۲): هر مخزن ردیفِ خودش در «وضعیت سوخت‌ها»
        _petrolTanks = await _host.StorageData.TankLevelsAsync(FuelType.Petrol);
        _dieselTanks = await _host.StorageData.TankLevelsAsync(FuelType.Diesel);
        _petrolCap = _host.Settings.GetDecimal("tankCapacity_petrol", 0m);
        _dieselCap = _host.Settings.GetDecimal("tankCapacity_diesel", 0m);

        _debt = await BuildDebtInfoAsync();
        FootNote = (_host.Settings.GetString(PumpYaqobi.Services.Data.SettingsService.StationName)
                    is { Length: > 0 } sn ? sn : "سامانهٔ مدیریتِ پمپ بنزین")
                   + " — نسخهٔ " + Update.AppVersion.Current;
        Render();
    }

    private DashDebtInfo _debt;
    private (decimal All, decimal Petrol, decimal Diesel) _debtByFuel;

    private async Task<DashDebtInfo> BuildDebtInfoAsync()
    {
        // ⚠️ فقط شمارش، نه فهرست: این عدد تنها جایی است که این فهرست به کار
        // می‌آمد (‎persons.Count‎).
        var persons = await _host.Debtors.CountAsync();
        // ⚠️ جمع‌ها از دیتابیس، بی خواندنِ ردیف‌ها — داشبورد هم مثلِ نوارِ بالا
        // با هر باز شدن این را می‌خواهد.
        var balances = await _host.Debtors.ActiveTotalsAsync();
        var total = balances.All.Albaqi;
        _debtByFuel = (total, balances.Petrol.Albaqi, balances.Diesel.Albaqi);

        var companies = await _host.Companies.ListAsync();
        var comps = companies.Count(c => _host.Company.Summarize(c, c.Rows).AlbaqiAfn > 0);
        var invoices = await _host.Invoices.CountAsync();   // شمارش، نه فهرست
        return new DashDebtInfo(total, persons, invoices, comps);
    }

    /// <summary>
    /// کلیدِ کوچکِ «نوارِ عددهای بالا» (۱۴۰۵/۰۷/۱۶ — ‎Services.BannerPref‎). ⛔ فقط
    /// دیدن را عوض می‌کند؛ هیچ عددی این‌جا حساب نمی‌شود.
    /// </summary>
    public bool ShowBanner
    {
        get => Services.BannerPref.Show;
        set { Services.BannerPref.Set(value); OnPropertyChanged(); }
    }

    /// <summary>
    /// کلیدِ کوچکِ «سربرگِ بالا» (۱۴۰۵/۰۷/۱۹ — ‎Services.HeaderPref‎): پروفایل،
    /// پشتیبانی، تم و … ⛔ فقط دیدن.
    /// </summary>
    public bool ShowHeader
    {
        get => Services.HeaderPref.Show;
        set { Services.HeaderPref.Set(value); OnPropertyChanged(); }
    }

    /// <summary>ساعت و تاریخِ نوارِ بالا — هر ثانیه، فقط وقتی داشبورد باز است.</summary>
    public void TickClock()
    {
        //  نمایشی، همان سربرگ (‎DisplayClock‎) — هیچ عددی از این‌جا حساب نمی‌شود
        var d = Services.DisplayClock.Now;
        Clock = $"{d.Hour:00}:{d.Minute:00}:{d.Second:00}";
        Greeting = d.Hour < 12 ? "صبح بخیر 👋" : d.Hour < 17 ? "چاشت بخیر 👋" : "شب بخیر 👋";
        //  همان شکلِ سربرگ — روزِ هفته، روز، نامِ ماه، سال (۱۴۰۵/۰۷/۱۵)
        DateLine = "· " + MainViewModel.HeaderDate(d);
    }

    // ── رسم ─────────────────────────────────────────────────────────────────

    private static string Money(decimal v) => Shamsi.Money(Math.Round(v, 0, MidpointRounding.AwayFromZero));

    private void Render()
    {
        TickClock();

        var series = _calc.Series(Range, _db);
        _slot = series.Slot;
        _disp = series.Buckets.Skip(1).ToList();   // خانهٔ ۰ فقط پایهٔ رشد است
        var sel = SelectedIndex is null ? _slot : Math.Max(0, Math.Min(SelectedIndex.Value, _disp.Count - 1));
        var selB = _disp[sel];
        var prevB = sel == 0 ? series.Buckets[0] : _disp[sel - 1];
        var cur = DashboardService.Pick(selB, Fuel);
        var prev = DashboardService.Pick(prevB, Fuel);
        var isCur = sel == _slot;

        var rangeWord = Range switch
        {
            DashRange.Week => "این هفته", DashRange.Month => "این ماه",
            DashRange.Year => "امسال", _ => "امروز",
        };
        var perWord = Range switch
        {
            DashRange.Week => "هفته قبل", DashRange.Month => "ماه قبل",
            DashRange.Year => "سال قبل", _ => "روز قبل",
        };
        var bucketWord = isCur ? rangeWord : selB.Label;

        BuildAlerts();

        // ۱) فروش — بر حسبِ تیل، نه پول
        SalesCard.Title = "فروش تیل " + bucketWord;
        SalesCard.Value = Money(cur.Liters) + " لیتر";
        SalesCard.Sub = "⛽ " + Money(selB.Petrol.Liters) + " لیتر · 🟤 " + Money(selB.Diesel.Liters) + " لیتر";
        SalesCard.SetDelta(DashboardService.Growth(cur.Liters, prev.Liters), perWord);

        // ۲) قرض‌داران
        var debtTotal = Fuel switch
        {
            DashFuel.Petrol => _debtByFuel.Petrol,
            DashFuel.Diesel => _debtByFuel.Diesel,
            _ => _debtByFuel.All,
        };
        DebtCard.Value = Money(debtTotal) + " افغانی";
        DebtCard.SetDeltaText("👥 " + _debt.Persons + " قرض‌دار");
        DebtCard.Sub = "🧾 " + _debt.Invoices + " فاکتور قرضی · 🏢 " + _debt.Companies + " شرکت";

        // ۳) مصارف
        var q = _calc.ExpQuick(_db.Expenses);
        ExpenseCard.Title = "مصارف " + bucketWord;
        ExpenseCard.Value = Money(selB.Exp) + " افغانی";
        ExpenseCard.Sub = "این ماه: " + Money(q.Month) + " افغانی";
        ExpenseCard.SetDelta(DashboardService.Growth(selB.Exp, prevB.Exp), perWord);

        // ۴) گاوصندوق
        var sb = DashboardService.SafeBalance(_db.SafeEntries);
        SafeCard.Value = Money(sb.Afn) + " افغانی" + (sb.Usd != 0 ? " · $" + Money(sb.Usd) : "");
        SafeCard.Sub = "ورود " + Money(selB.SafeIn) + " · خروج " + Money(selB.SafeOut);
        SafeCard.SetDelta(DashboardService.Growth(selB.SafeIn - selB.SafeOut, prevB.SafeIn - prevB.SafeOut), perWord);

        BuildTanks();
        BuildFuelStatus();
        BuildRecent();
        BuildBars(sel);

        var gPct = DashboardService.Growth(cur.Afn, prev.Afn);
        DetailDate = "📅 " + selB.Full;
        DetailMoney = "💰 فروش: " + Money(cur.Afn) + " افغانی";
        DetailLiters = "🛢️ لیتر: " + Money(cur.Liters) + " لیتر (⛽ " + Money(selB.Petrol.Liters)
                     + " · 🟤 " + Money(selB.Diesel.Liters) + ")";
        DetailCount = "🧾 تعداد ثبت: " + cur.Count;
        DetailFuel = "سوخت: " + DashboardService.FuelWord(Fuel);
        DetailGrowth = "📈 رشد نسبت به " + perWord + ": "
                     + (gPct is null ? "داده کافی نیست" : (gPct > 0 ? "+" : "") + gPct + "٪");
        DetailGrowthColorKey = gPct is null or 0 ? "Pump.Muted" : gPct > 0 ? "Pump.Ok" : "Pump.Danger";

        ChartSub = DashboardService.FuelWord(Fuel) + " — روی هر ستون کلیک کنید تا جزئیات و رشد همان بازه بیاید";
        AreaSub = "فروش تیل (لیتر) " + bucketWord + " — " + DashboardService.FuelWord(Fuel) + " · روی هر نقطه بزنید";

        AreaValues = _disp.Select(b => (double)Math.Max(0, DashboardService.Pick(b, Fuel).Liters)).ToList();
        AreaLabels = _disp.Select(b => b.Label).ToList();
        TrendProfit = _disp.Select(b => (double)Math.Max(0, DashboardService.Pick(b, Fuel).Profit)).ToList();
        TrendExpense = _disp.Select(b => (double)Math.Max(0, b.Exp)).ToList();
    }

    private DashTank PetrolTank => DashboardService.Tank(FuelType.Petrol, _petrolStock,
        _petrolCap > 0 ? _petrolCap : null, _threshold);

    private DashTank DieselTank => DashboardService.Tank(FuelType.Diesel, _dieselStock,
        _dieselCap > 0 ? _dieselCap : null, _threshold);

    private void BuildTanks()
    {
        var list = new[] { PetrolTank, DieselTank };
        var totCur = list.Sum(t => t.Current);
        var totCap = list.Sum(t => t.Capacity);
        var pct = totCap > 0 ? (int)Math.Floor(Math.Min(100m, totCur / totCap * 100m) + 0.5m) : 0;
        DonutPercent = pct;
        DonutPercentText = pct + "٪";
        DonutPetrolShare = totCap > 0 ? (double)Math.Min(100m, list[0].Current / totCap * 100m) : 0;
        DonutDieselShare = totCap > 0 ? (double)Math.Min(100m, list[1].Current / totCap * 100m) : 0;

        TankLegend.Clear();
        var keys = new[] { "Pump.Ok", "Pump.Warn" };
        for (var i = 0; i < list.Length; i++)
            TankLegend.Add(new DashTankLegendViewModel
            {
                Name = list[i].Name,
                ColorKey = keys[i],
                Line = Money(list[i].Current) + " لیتر از " + Money(list[i].Capacity),
                Share = totCap > 0 ? (double)(list[i].Current / totCap * 100m) : 0,
            });

        // خطِ زیرِ دایره — «بیشترین موجودی»
        var top = list.OrderByDescending(t => t.Current).First();
        DonutNote = top.Current > 0
            ? "🏆 بیشترین موجودی: " + top.Name + " — " + Money(top.Current) + " لیتر ("
              + (top.Capacity > 0 ? (int)Math.Floor(Math.Min(100m, top.Current / top.Capacity * 100m) + 0.5m) : 0) + "٪)"
            : "هیچ تیلی در مخزن نیست";
    }

    private List<TankLevel> _petrolTanks = new(), _dieselTanks = new();

    private void BuildFuelStatus()
    {
        FuelStatus.Clear();
        foreach (var (t, sec) in new[] { (PetrolTank, "storage"), (DieselTank, "storage-diesel") })
        {
            AddFuelRow(t, sec);
            //  ⛔ هر مخزنِ شماره‌دار زیرِ همان تیل — همه یک‌جا (خواستهٔ صاحب ریپو، ۱۴۰۵/۰۷/۲۲)
            foreach (var lv in t.Fuel == FuelType.Petrol ? _petrolTanks : _dieselTanks)
            {
                var cur = lv.Display;
                string state, color;
                if (cur <= 0) { state = "خالی"; color = "Pump.Danger"; }
                else if (lv.Active && cur <= _threshold) { state = "در حالِ کشیدن — کم مانده"; color = "Pump.Danger"; }
                else if (lv.Active) { state = "در حالِ کشیدن"; color = "Pump.Ok"; }
                else { state = "منتظر"; color = "Pump.Muted"; }
                var pct = (int)Math.Floor(lv.Percent + 0.5m);
                FuelStatus.Add(new FuelStatusViewModel
                {
                    Icon = "🛢️",
                    Name = (t.Fuel == FuelType.Petrol ? "پطرول" : "دیزل") + " — مخزنِ " + Money(lv.Num),
                    State = state,
                    ColorKey = color,
                    Percent = pct,
                    PercentText = pct + "٪",
                    CurrentText = "موجودی: " + Money(cur) + " لیتر",
                    CapacityText = lv.Capacity > 0 ? "ظرفیت: " + Money(lv.Capacity) + " لیتر" : "ظرفیت نوشته نشده",
                    GoSection = sec,
                });
            }
        }
    }

    private void AddFuelRow(DashTank t, string sec)
    {
        {
            string state, color;
            if (t.Raw <= 0) { state = "تمام شده"; color = "Pump.Danger"; }
            else if (t.Raw <= _threshold) { state = "کمبود"; color = "Pump.Danger"; }
            else if (t.Raw <= _threshold * 2) { state = "رو به اتمام"; color = "Pump.Warn"; }
            else { state = "موجودی کافی"; color = "Pump.Ok"; }

            var cap = Math.Max(0, t.Capacity);
            var pct = cap > 0 ? Math.Max(0, Math.Min(100, (int)Math.Floor(t.Current / cap * 100m + 0.5m))) : 0;
            var parts = t.Name.Split(' ');
            FuelStatus.Add(new FuelStatusViewModel
            {
                Icon = parts[0],
                Name = parts.Length > 1 ? parts[1] : t.Name,
                State = state,
                ColorKey = color,
                Percent = pct,
                PercentText = pct + "٪",
                CurrentText = "موجودی: " + Money(t.Current) + " لیتر",
                CapacityText = "ظرفیت: " + Money(cap) + " لیتر",
                GoSection = sec,
            });
        }
    }

    /// <summary>
    /// زنگ و «آخرین هشدارها» — از همان فهرستی که به سرور و باتِ تلگرام می‌رود
    /// (<see cref="AlertWatch"/>)، نه از قاعدهٔ جداگانه.
    ///
    /// <para>
    /// ⛔ تا ۱۴۰۵/۰۷/۱۴ این‌جا قاعدهٔ خودش را داشت: مخزن با «موجودیِ خام زیرِ حد»
    /// (حتی مخزنی که هیچ خریدی برایش ثبت نشده) و قرض‌داران <b>اصلاً</b>. پس زنگ
    /// «۲» می‌گفت و بات «هیچ هشداری نیست»، و قرض‌داری که حسابش تمام شده بود
    /// هیچ‌جا به میرزا گفته نمی‌شد. حالا یک فهرست است و هر سه همان را می‌گویند.
    /// </para>
    /// </summary>
    public void ApplyAlerts() => BuildAlerts();

    /// <summary>
    /// ⛔ <b>چند هشدار روی داشبورد ساخته شود — نه همه.</b>
    ///
    /// سنجهٔ ده‌ساله (۱۴۰۵/۰۷/۱۴) با ششصد قرض‌دار ۱٬۸۰۱ هشدار داشت و این فهرست
    /// همه را یک‌جا می‌ساخت (‎ItemsControl‎ی بی‌مجازی‌سازی، هر کدام دکمه و
    /// چهار نوشته): <b>۵٫۵ ثانیه نخِ رابط</b> با هر بار دیده شدنِ داشبورد پس از
    /// عوض شدنِ فهرست. عدد همان «N مورد» و زنگ است؛ این‌جا فقط تازه‌ترین‌ها.
    /// </summary>
    public const int AlertLimit = 12;

    /// <summary>«و ۱٬۷۸۹ هشدارِ دیگر» — خالی یعنی همه دیده می‌شوند.</summary>
    [ObservableProperty] private string _alertsMore = "";

    private void BuildAlerts()
    {
        Alerts.Clear();
        var all = _host.LiveAlerts.Current;
        //  «تمام شد» اول، بعد «کم مانده»؛ مخزن پیش از قرض‌دار
        foreach (var a in all
                     .OrderBy(x => x.IsOut ? 0 : 1).ThenBy(x => x.IsTank ? 0 : 1)
                     .Take(AlertLimit))
        {
            Alerts.Add(new DashAlertViewModel
            {
                Icon = a.IsTank ? "🛢️" : a.IsShift ? (a.Key.StartsWith("cash-", StringComparison.Ordinal) ? "💰" : "⏰")
                     : (a.IsOut ? "⛔" : "⚠️"),
                Text = a.Text,
                Sub = a.IsShift ? "ورقِ همان شیفت را ببینید"
                    : a.IsOut ? (a.IsTank ? "همین حالا رسیدگی کنید" : "اضافه ندهید") : "رو به پایان",
                Action = a.Action ?? "",
                ColorKey = a.IsOut ? "Pump.Danger" : "Pump.Warn",
                GoSection = a.Section,
                IsReal = true,
            });
        }
        //  ⚠️ زنگ و عنوانِ فهرست **همه** را می‌شمارند؛ فقط `AlertLimit` تا ساخته می‌شوند
        BellCount = all.Count;
        AlertsMore = all.Count > AlertLimit
            ? "و " + Shamsi.Money(all.Count - AlertLimit) + " هشدارِ دیگر — کارت‌های سرخ و زردِ «قرض‌داران»"
            : "";
        OnPropertyChanged(nameof(AlertsTitle));
        if (BellCount == 0) AlertsOpen = false;
        AlertsCard.Value = BellCount + " مورد";
        AlertsCard.SetDeltaText(BellCount > 0 ? "نیاز به بررسی" : "همه‌چیز مرتب است");
        AlertsCard.Sub = _host.LiveAlerts.Ready ? "برای دیدن فهرست بزنید" : "در حالِ سنجش…";
    }

    private void BuildRecent()
    {
        var rows = new List<DashRecentViewModel>();
        foreach (var r in _latest ?? _db.Reports)
        {
            if (r.DateShamsi is null or "") continue;
            var isPetrol = r.Fuel == FuelType.Petrol;
            if (Fuel == DashFuel.Petrol && !isPetrol) continue;
            if (Fuel == DashFuel.Diesel && isPetrol) continue;
            foreach (var (w, sh) in new[] { ("روز", r.DayShift), ("شب", r.NightShift) })
            {
                if (sh is null || (sh.Money == 0 && sh.Sale == 0)) continue;
                rows.Add(new DashRecentViewModel
                {
                    Date = r.DateShamsi,
                    When = w,
                    Fuel = isPetrol ? "⛽ پطرول" : "🟤 دیزل",
                    Money = Money(sh.Money),
                    Liters = Money(sh.Sale) + " لیتر",
                    GoSection = isPetrol ? "shifts" : "shifts-diesel",
                });
            }
        }
        Recent.Clear();
        foreach (var r in rows.OrderByDescending(x => Shamsi.Key(x.Date)).Take(6)) Recent.Add(r);
    }

    private void BuildBars(int sel)
    {
        _barSel = sel;
        var vals = _disp.Select(b => DashboardService.Pick(b, Fuel)).ToList();
        var maxA = Math.Max(1m, vals.Count == 0 ? 1m : vals.Max(v => v.Afn));
        Bars.Clear();
        for (var i = 0; i < _disp.Count; i++)
        {
            var b = _disp[i];
            var v = vals[i];
            var h = (double)Math.Floor(v.Afn / maxA * 100m + 0.5m);
            Bars.Add(new DashBarViewModel
            {
                Index = i,
                Label = b.Label,
                Height = Math.Max(2, h),
                Tip = $"📅 {b.Full} — 💰 {Money(v.Afn)} افغانی · 🛢️ {Money(v.Liters)} لیتر · "
                    + $"📈 {ProfitVeil.Show(Money(v.Profit))} مفاد · 🧾 {v.Count} ثبت",
                IsSelected = i == sel,
            });
        }
    }
}
