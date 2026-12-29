using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یک تخلیهٔ ثبت‌شده.</summary>
public sealed class TankerRowViewModel
{
    public TankerRowViewModel(TankerUnload u, int index) { Entity = u; Index = index; }

    public TankerUnload Entity { get; }
    public int Index { get; }

    public string FuelText => Entity.Fuel == FuelType.Diesel ? "🟤 دیزل" : "⛽ پطرول";
    public string DateShamsi => Entity.DateShamsi ?? "";
    public string Driver => Entity.Driver ?? "";
    public string Note => Entity.Note ?? "";
    public string ManifestText => Shamsi.Money(Entity.Manifest);
    public string ActualText => Shamsi.Money(Entity.Actual);

    internal decimal Diff => TankDipService.UnloadDifference(Entity);

    /// <summary>«کم‌آمد ۶۰» یا «✅ کامل» — همان دو حالتِ نسخهٔ وب.</summary>
    public string DiffText => Diff < 0m ? "کم‌آمد " + Shamsi.Money(-Diff) : "✅ کامل";
    public string DiffBrushKey => Diff < 0m ? "Pump.Danger" : "Pump.Ok";
}

/// <summary>یک سنجشِ پایه با پیمانه (۳.۱.۲۶۸).</summary>
public sealed class CalibRowViewModel
{
    public CalibRowViewModel(PumpCalibration c) { Entity = c; }

    public PumpCalibration Entity { get; }
    public string DateShamsi => Entity.DateShamsi ?? "";
    public string FuelText => Entity.Fuel == FuelType.Diesel ? "🟤 دیزل" : "⛽ پطرول";
    public string PumpText => "پایهٔ " + Shamsi.Money(Entity.PumpNum);
    public string CanText => Shamsi.Money(Entity.CanLiters);
    public string MeterText => Shamsi.Money(Entity.MeterLiters);
    public string Note => Entity.Note ?? "";

    public decimal ErrorPct =>
        PumpYaqobi.Services.Data.ToolsDataService.CalibrationErrorPct(Entity.CanLiters, Entity.MeterLiters);

    /// <summary>خطای ±۰٫۵٪ پذیرفتنی است؛ بیشتر از آن سرخ.</summary>
    public string ErrorText => (ErrorPct > 0m ? "+" : "") + Shamsi.Money(ErrorPct, 2) + "٪"
        + (Math.Abs(ErrorPct) <= 0.5m ? " ✅" : ErrorPct > 0m ? " — پایه بیشتر می‌شمارد" : " — پمپ ضرر می‌کند");
    public string ErrorBrushKey => Math.Abs(ErrorPct) <= 0.5m ? "Pump.Ok" : "Pump.Danger";
}

/// <summary>
/// ══ تخلیهٔ تانکر ═══════════════════════════════════════════════════════════
/// رونوشتِ ‎confirmTankerLog‎ · ‎deleteTankerLog‎ · ‎_renderTankerPanel‎.
///
/// دفترِ «چقدر در بارنامه نوشته بود و چقدر واقعاً تحویل گرفتیم». به موجودیِ
/// مخزن دست نمی‌زند — موجودی از خودِ خریدها می‌آید — ولی کم‌آمدش در گزارشِ
/// ماهانه جمع می‌شود.
/// </summary>
public sealed partial class TankerSectionViewModel : SectionViewModel
{
    private readonly AppHost _host;

    public TankerSectionViewModel(AppHost host) : base("tanker", "storage", "تخلیهٔ تانکر")
        => _host = host;

    /// <summary>⚠️ ‎BulkRows‎: پر شدنِ جدول یک خبر می‌دهد نه ‎n‎ خبر
    /// — وگرنه جدول به ازای هر ردیف یک‌بار از نو چیده می‌شود و بخش می‌ایستد.</summary>
    public BulkRows<TankerRowViewModel> Rows { get; } = new();

    /// <summary>
    /// ردیفِ «جمله»ی ته جدول — بارنامه، تحویل، و جمعِ کم‌آمد (همان عددی که
    /// «گزارش پایان ماه» هم می‌خواند).
    /// </summary>
    public IReadOnlyList<TotalCell> TotalCells { get; private set; } = Array.Empty<TotalCell>();

    [ObservableProperty] private bool _isDiesel;
    [ObservableProperty] private string _manifest = "";
    [ObservableProperty] private string _actual = "";
    [ObservableProperty] private string _driver = "";
    [ObservableProperty] private string _plate = "";

    // ── 🧪 سنجشِ پایه‌ها با پیمانه (۳.۱.۲۶۸) ─────────────────────────────────
    public ObservableCollection<CalibRowViewModel> Calibs { get; } = new();
    [ObservableProperty] private string _calPump = "";
    [ObservableProperty] private string _calCan = "20";
    [ObservableProperty] private string _calMeter = "";
    [ObservableProperty] private string _calNote = "";
    public bool HasCalibs => Calibs.Count > 0;

    [RelayCommand]
    private async Task AddCalibrationAsync()
    {
        var c = await _host.Tools.AddCalibrationAsync(IsDiesel ? FuelType.Diesel : FuelType.Petrol,
            (int)Shamsi.Num(CalPump), Shamsi.Num(CalCan), Shamsi.Num(CalMeter), CalNote);
        if (c is null) { _host.Toast("شمارهٔ پایه، لیترِ پیمانه و لیترِ شمارنده هر سه لازم است", ToastKind.Error); return; }
        var row = new CalibRowViewModel(c);
        _host.Toast((Math.Abs(row.ErrorPct) <= 0.5m ? "✅ " : "⚠️ ") + row.PumpText + ": " + row.ErrorText,
                    Math.Abs(row.ErrorPct) <= 0.5m ? ToastKind.Ok : ToastKind.Warn);
        CalMeter = ""; CalNote = "";
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task DeleteCalibrationAsync(CalibRowViewModel? row)
    {
        if (row is null) return;
        if (!await Dialogs.ConfirmAsync("حذفِ سنجش", "این سنجش حذف شود؟")) return;
        await _host.Tools.DeleteCalibrationAsync(row.Entity.Id);
        await RefreshAsync();
    }
    [ObservableProperty] private string _company = "";

    /// <summary>
    /// کم‌آمدِ هر راننده و هر شرکت — از بیشترین به کمترین (۳.۱.۲۶۸). فقط کسانی که
    /// دست‌کم یک لیتر کم آورده‌اند. ⚠️ فقط نمایش؛ موجودیِ مخزن را عوض نمی‌کند.
    /// </summary>
    public IReadOnlyList<string> ShortByDriver { get; private set; } = Array.Empty<string>();
    public IReadOnlyList<string> ShortByCompany { get; private set; } = Array.Empty<string>();
    public bool HasShortList => ShortByDriver.Count + ShortByCompany.Count > 0;

    [ObservableProperty] private string _note = "";

    public bool IsEmpty => Rows.Count == 0;
    public string FuelToggleText => IsDiesel ? "🟤 دیزل" : "⛽ پطرول";

    partial void OnIsDieselChanged(bool v) => OnPropertyChanged(nameof(FuelToggleText));

    /// <summary>پیش‌نمایشِ زندهٔ کم‌آمد، پیش از ثبت.</summary>
    public string PreviewText
    {
        get
        {
            var m = Shamsi.Num(Manifest);
            var a = Shamsi.Num(Actual);
            if (m <= 0m || a <= 0m) return "بارنامه و تحویل هر دو لازم است";
            var d = a - m;
            return d < 0m ? "⚠️ کم‌آمدِ تحویل: " + Shamsi.Money(-d) + " لیتر"
                 : d > 0m ? "➕ بیشتر از بارنامه: " + Shamsi.Money(d) + " لیتر"
                 : "✅ تحویل کامل";
        }
    }

    public string PreviewBrushKey =>
        Shamsi.Num(Manifest) <= 0m || Shamsi.Num(Actual) <= 0m ? "Pump.Muted"
        : Shamsi.Num(Actual) - Shamsi.Num(Manifest) < 0m ? "Pump.Danger" : "Pump.Ok";

    partial void OnManifestChanged(string v) => RefreshPreview();
    partial void OnActualChanged(string v) => RefreshPreview();

    private void RefreshPreview()
    {
        OnPropertyChanged(nameof(PreviewText));
        OnPropertyChanged(nameof(PreviewBrushKey));
    }

    protected override Task LoadAsync() => RefreshAsync();

    public override Task OnActivatedAsync() => RefreshAsync();
    public override bool ActivationRepeatsLoad => true;

    private CancellationTokenSource? _summary;
    private int _request, _offset;
    private bool _moving;
    private bool _prev, _next;
    public bool PreviousVisible => _prev;
    public bool NextVisible => _next;

    public override void OnDeactivated()
    {
        _request++;
        _summary?.Cancel();
    }

    private void Bind(UnloadSlice page, int offset)
    {
        _offset = offset;
        _prev = page.Previous;
        _next = page.Next;
        using (Rows.Batch())
        {
            Rows.Clear();
            foreach (var u in page.Rows) Rows.Add(new TankerRowViewModel(u, offset + Rows.Count + 1));
        }
        OnPropertyChanged(nameof(PreviousVisible));
        OnPropertyChanged(nameof(NextVisible));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand] private Task OlderAsync() => MoveAsync(false);
    [RelayCommand] private Task NewerAsync() => MoveAsync(true);

    private async Task MoveAsync(bool reverse)
    {
        if (_moving || Rows.Count == 0 || !(reverse ? _prev : _next)) return;
        var key = (reverse ? Rows[0] : Rows[^1]).Entity;
        var request = _request;
        var ledger = _host.DbPath;
        var tools = _host.Tools;
        _moving = true;
        try
        {
            var page = await Task.Factory.StartNew(() => tools.UnloadPageAsync(new LedgerCursor(key.DateKey, key.Id), reverse),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
            if (request != _request || ledger != _host.DbPath) return;
            if (page.Rows.Count == 0) { await RefreshAsync(); return; }
            Bind(page, reverse ? Math.Max(0, _offset - page.Rows.Count) : _offset + Rows.Count);
        }
        finally { _moving = false; }
    }

    private void ApplySummary(UnloadSummary? all, string status = "در حال محاسبه…")
    {
        static List<string> Labels(IEnumerable<UnloadGroup> groups, string icon) =>
            groups.Select(x => $"{icon} {x.Name} — {Shamsi.Money(x.Count)} تخلیه — کم‌آمد {Shamsi.Money(x.Short)} لیتر").ToList();
        TotalCells = all is null ? new[] { new TotalCell("جمله", status) } : new[]
        {
            new TotalCell("تخلیه‌ها", Shamsi.Money(all.Count)),
            new TotalCell("بارنامه", Shamsi.Money(all.Manifest)),
            new TotalCell("تحویل", Shamsi.Money(all.Actual)),
            new TotalCell("کم‌آمد", Shamsi.Money(all.Short), all.Short > 0m ? "Pump.Danger" : "Pump.Ok", "نتیجه"),
        };
        ShortByDriver = all is null ? Array.Empty<string>() : Labels(all.Drivers, "🚚");
        ShortByCompany = all is null ? Array.Empty<string>() : Labels(all.Companies, "🏭");
        OnPropertyChanged(nameof(TotalCells));
        OnPropertyChanged(nameof(ShortByDriver));
        OnPropertyChanged(nameof(ShortByCompany));
        OnPropertyChanged(nameof(HasShortList));
    }

    private async Task RefreshAsync()
    {
        var request = ++_request;
        _summary?.Cancel();
        var ledger = _host.DbPath;
        var tools = _host.Tools;
        bool Current() => request == _request && ledger == _host.DbPath;
        var page = await Task.Factory.StartNew(() => tools.UnloadPageAsync(),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        if (!Current()) return;
        Bind(page, 0);
        ApplySummary(null);
        async Task Summarize()
        {
            using var read = _summary = new CancellationTokenSource();
            try
            {
                var all = await Task.Run(() => tools.UnloadSummaryAsync(read.Token), read.Token);
                if (Current()) ApplySummary(all);
            }
            catch (OperationCanceledException) when (read.IsCancellationRequested) { }
            catch
            {
                if (Current()) ApplySummary(null, "خطا در محاسبه");
                throw;
            }
            finally { if (ReferenceEquals(_summary, read)) _summary = null; }
        }
        if (page.Next) _ = CrashGuard.RunAsync("جمع تخلیه‌ها", Summarize);
        else await Summarize();
        if (!Current()) return;
        var calibrations = await tools.CalibrationsAsync();
        if (!Current()) return;
        Calibs.Clear();
        foreach (var c in calibrations) Calibs.Add(new CalibRowViewModel(c));
        OnPropertyChanged(nameof(HasCalibs));
    }

    [RelayCommand]
    private void ToggleFuel() => IsDiesel = !IsDiesel;

    [RelayCommand]
    private async Task AddAsync()
    {
        var u = await _host.Tools.AddUnloadAsync(
            IsDiesel ? FuelType.Diesel : FuelType.Petrol,
            Shamsi.Num(Manifest), Shamsi.Num(Actual), Driver.Trim(), Note.Trim(), Plate, Company);

        if (u is null)
        {
            _host.Toast("لیتر بارنامه و لیتر تحویل هر دو لازم است", ToastKind.Error);
            return;
        }

        var d = TankDipService.UnloadDifference(u);
        _host.Toast(d < 0m ? "⚠️ " + Shamsi.Money(-d) + " لیتر کم‌آمدِ تحویل"
                           : "✅ ثبت شد — تحویل کامل",
                    d < 0m ? ToastKind.Warn : ToastKind.Ok);

        Manifest = ""; Actual = ""; Note = "";
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task DeleteAsync(TankerRowViewModel? row)
    {
        if (row is null) return;
        if (!await Dialogs.ConfirmAsync("حذفِ تخلیه", "این تخلیه حذف شود؟")) return;
        await _host.Tools.DeleteUnloadAsync(row.Entity.Id);
        await RefreshAsync();
    }
}
