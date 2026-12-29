using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Printing;
using PumpYaqobi.App.Services;
using PumpYaqobi.Reporting.Pdf;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یک ثبتِ نرخ.</summary>
public sealed class RateHistoryRowViewModel
{
    public RateHistoryRowViewModel(RateHistoryEntry e, int index) { Entity = e; Index = index; }

    public RateHistoryEntry Entity { get; }
    public int Index { get; }

    public string FuelText => Entity.Fuel == FuelType.Diesel ? "🟤 دیزل" : "⛽ پطرول";
    public string RateText => Shamsi.Money(Entity.Rate) + " فی لیتر";
    public string DateShamsi => Entity.DateShamsi ?? "";
}

/// <summary>
/// ══ تاریخچهٔ نرخِ اتحادیه ═══════════════════════════════════════════════════
/// رونوشتِ ‎_renderRateHistPanel‎ — فقط دفترچهٔ «کِی چند بود».
///
/// خودش چیزی نمی‌نویسد: با هر ذخیرهٔ تنظیمات، اگر نرخ واقعاً عوض شده باشد
/// یک ردیف این‌جا می‌نشیند. روی هیچ محاسبه‌ای اثر ندارد.
/// </summary>
public sealed partial class RateHistorySectionViewModel : SectionViewModel
{
    private readonly AppHost _host;

    public RateHistorySectionViewModel(AppHost host)
        : base("ratehist", "history", "تاریخچهٔ نرخ") => _host = host;

    /// <summary>⚠️ ‎BulkRows‎: پر شدنِ جدول یک خبر می‌دهد نه ‎n‎ خبر
    /// — وگرنه جدول به ازای هر ردیف یک‌بار از نو چیده می‌شود و بخش می‌ایستد.</summary>
    public BulkRows<RateHistoryRowViewModel> Rows { get; } = new();

    public bool IsEmpty => Rows.Count == 0;

    protected override Task LoadAsync() => RefreshAsync();

    /// <summary>
    /// ⛔ فعال‌سازیِ این بخش فقط دفترِ دیتابیس را دوباره می‌خواند، پس با
    /// <c>PumpDbContext.Version</c>ِ دست‌نخورده اصلاً صدا زده نمی‌شود —
    /// ریشهٔ «هر بخش رو باز می‌کنم جدول‌ها یک ثانیه بعد میان» (۱۴۰۵/۰۷/۰۵).
    /// شرحش بالای <see cref="SectionViewModel.ActivationOnlyReadsDb"/>.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;

    public override Task OnActivatedAsync() => RefreshAsync();
    public override bool ActivationRepeatsLoad => true;

    public bool HasNewer { get; private set; }
    public bool HasOlder { get; private set; }
    private int _request;

    private Task RefreshAsync() => ReadAsync(null, false);

    [RelayCommand]
    private Task OlderAsync() => HasOlder && Rows.Count != 0
        ? ReadAsync(Rows[^1].Entity.Id, false) : Task.CompletedTask;

    [RelayCommand]
    private Task NewerAsync() => HasNewer && Rows.Count != 0
        ? ReadAsync(Rows[0].Entity.Id, true) : Task.CompletedTask;

    private async Task ReadAsync(long? anchor, bool newer)
    {
        var request = ++_request;
        var tools = _host.Tools;
        var ledger = _host.DbPath;
        var (page, more) = await Task.Factory.StartNew(() => tools.RatePageAsync(anchor, newer),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        if (request != _request || ledger != _host.DbPath) return;
        if (anchor != null && page.Count == 0) { await RefreshAsync(); return; }
        int offset = anchor == null ? 0 : newer
            ? Math.Max(0, Rows[0].Index - 1 - page.Count) : Rows[^1].Index;
        HasNewer = newer ? more : anchor.HasValue;
        HasOlder = newer ? anchor.HasValue : more;
        using (Rows.Batch())
        {
            Rows.Clear();
            foreach (var e in page) Rows.Add(new RateHistoryRowViewModel(e, ++offset));
        }
        OnPropertyChanged(nameof(HasNewer));
        OnPropertyChanged(nameof(HasOlder));
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>🖨 PDF — همان سه ستونِ جدول (۱۴۰۵/۰۷/۲۰). ورق‌ها بیرونِ نخِ رابط ساخته می‌شوند.</summary>
    [RelayCommand]
    private Task PdfAsync()
    {
        var ledger = _host.DbPath;
        var tools = _host.Tools;
        var input = PdfInput(Array.Empty<RateHistoryRowViewModel>(), DocDates.Line());
        return Documents.ShowAsync(() => new HistoryReport(input, emit =>
            tools.ForEachRate(ledger, e => emit(PrintRow(new RateHistoryRowViewModel(e, 0))))),
            "تاریخچهٔ نرخ اتحادیه");
    }

    private static HistoryReportRow PrintRow(RateHistoryRowViewModel r) =>
        new(new[] { r.FuelText, r.RateText, r.DateShamsi });

    public static HistoryReportInput PdfInput(IReadOnlyList<RateHistoryRowViewModel> rows, string dates) =>
        new("نرخ اتحادیه", "همهٔ ثبت‌ها",
            new[] { new HistoryReportColumn("نوع تیل"), new HistoryReportColumn("نرخ", Brush: "Pump.Ok"),
                    new HistoryReportColumn("تاریخ") },
            rows.Select(PrintRow).ToList(),
            dates);
}
