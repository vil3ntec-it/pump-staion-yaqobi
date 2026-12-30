using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Printing;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Reporting.Pdf;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یک قرض‌دارِ بی‌حرکت.</summary>
public sealed class OldLoanRowViewModel
{
    public OldLoanRowViewModel(AgingRow r, int index) { Row = r; Index = index; }

    public AgingRow Row { get; internal set; }
    public int Index { get; }

    public string Name => Row.Person.Name ?? "";
    public string Phone => string.IsNullOrWhiteSpace(Row.Person.Phone) ? "—" : Row.Person.Phone!;
    public string UnitText => Row.Figures.IsMoney ? "افغانی" : "لیتر";

    public string AlbaqiText =>
        Shamsi.Money(Math.Round(Row.Figures.Albaqi, 0, MidpointRounding.AwayFromZero))
        + " " + UnitText;

    /// <summary>‎-1‎ یعنی هیچ ردیفش تاریخ ندارد.</summary>
    public string IdleText => Row.DaysIdle < 0 ? "بی‌تاریخ"
                            : Shamsi.Money(Row.DaysIdle) + " روز بی‌حرکت";

    /// <summary>
    /// همان سه رنگِ نسخهٔ وب: از ۶۰ روز قرمز، از ۳۰ روز زرد، وگرنه خاکستری.
    /// </summary>
    public string IdleBrushKey => Row.DaysIdle >= 60 ? "Pump.Danger"
                                : Row.DaysIdle >= 30 ? "Pump.Warn" : "Pump.Muted";
}

/// <summary>
/// ══ قرض‌های کهنه ═══════════════════════════════════════════════════════════
/// رونوشتِ ‎_agingRows‎ · ‎_renderAgingPanel‎.
///
/// فقط کسانی که هنوز الباقیِ مثبت دارند، و بی‌حرکت‌ترین‌ها اول. «واحد تیل» و
/// «واحد پول» دو فهرستِ جدا هستند و هرگز با هم جمع نمی‌شوند — الباقیِ یکی
/// لیتر است و آن‌یکی افغانی.
/// </summary>
public sealed partial class OldLoansSectionViewModel : SectionViewModel
{
    private readonly AppHost _host;

    public OldLoansSectionViewModel(AppHost host) : base("oldloans", "debt", "قرض‌های کهنه")
        => _host = host;

    /// <summary>⚠️ ‎BulkRows‎: پر شدنِ جدول یک خبر می‌دهد نه ‎n‎ خبر
    /// — وگرنه جدول به ازای هر ردیف یک‌بار از نو چیده می‌شود و بخش می‌ایستد.</summary>
    public BulkRows<OldLoanRowViewModel> Rows { get; } = new();

    /// <summary>۰ همه · ۱ فقط واحد تیل · ۲ فقط واحد پول.</summary>
    /// <remarks>⛔ دکمهٔ «همه» از صفحه برداشته شد (۱۴۰۵/۰۷/۱۶، خواستهٔ صاحب ریپو)؛
    /// پس صفحه با «واحد تیل» باز می‌شود. خودِ حالتِ «همه» در منطق مانده
    /// (‎AgingFilter.All‎ و گزارشِ آن) و دست نخورده است.</remarks>
    [ObservableProperty] private int _filterIndex = 1;

    [ObservableProperty] private string _totalText = "—";
    [ObservableProperty] private string _stale30 = "0";
    [ObservableProperty] private string _stale60 = "0";
    [ObservableProperty] private string _countText = "0";

    /// <summary>ردیفِ «جمله»ی ته جدول — همان جمع‌های بالای صفحه.</summary>
    public IReadOnlyList<TotalCell> TotalCells => new[]
    {
        new TotalCell("قرض‌دارها", CountText),
        new TotalCell("جمعِ الباقی", TotalText, "Pump.Danger", column: "الباقی"),
        new TotalCell("بیش از ۳۰ روز", Stale30, "Pump.Warn"),
        new TotalCell("بیش از ۶۰ روز", Stale60, "Pump.Danger"),
    };

    partial void OnTotalTextChanged(string v) => OnPropertyChanged(nameof(TotalCells));
    partial void OnCountTextChanged(string v) => OnPropertyChanged(nameof(TotalCells));

    public bool IsEmpty => Rows.Count == 0;
    public bool IsAll => FilterIndex == 0;
    public bool IsFuel => FilterIndex == 1;
    public bool IsMoney => FilterIndex == 2;

    private AgingFilter Filter => FilterIndex switch
    {
        1 => AgingFilter.Fuel,
        2 => AgingFilter.Money,
        _ => AgingFilter.All,
    };

    partial void OnFilterIndexChanged(int v)
    {
        foreach (var n in new[] { nameof(IsAll), nameof(IsFuel), nameof(IsMoney) })
            OnPropertyChanged(n);
        // A previous fuel report must never appear under the money heading.
        lock (_publication)
        {
            ++_revision;
            _hasReport = false;
            PdfCommand.NotifyCanExecuteChanged();
            Rows.Clear();
            TotalText = CountText = Stale30 = Stale60 = "—";
            OnPropertyChanged(nameof(IsEmpty));
        }
        _ = Services.CrashGuard.RunAsync("خواندنِ قرض‌های قدیمی", RefreshAsync);
    }

    [RelayCommand]
    private void SetFilter(string? which) =>
        FilterIndex = which switch { "fuel" => 1, "money" => 2, _ => 0 };

    /// <summary>
    /// ‎pdfOldLoans(filter)‎ — ورقِ همان فهرستی که روی صفحه است.
    ///
    /// در حالتِ «همه» ورق ستونِ «واحد» می‌گیرد و جمعِ کل «—» می‌ماند: لیتر و
    /// افغانی با هم جمع نمی‌شوند.
    /// </summary>
    private bool CanPrint() => _hasReport;

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private Task PdfAsync()
    {
        var rows = Rows.Select(r => r.Row).ToList();
        var input = new OldLoansReportInput(Filter, rows, DocDates.Line());
        var name = Filter switch
        {
            AgingFilter.Fuel => "قرض‌های کهنه — واحد تیل",
            AgingFilter.Money => "قرض‌های کهنه — واحد پول",
            _ => "قرض‌های کهنه",
        };
        return Documents.ShowAsync(() => new OldLoansReport(input), name);
    }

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

    private readonly LatestReportRead _report = new();
    private readonly object _publication = new();
    private long _revision;
    private bool _hasReport;

    private async Task RefreshAsync()
    {
        var tools = _host.Tools;
        long revision;
        AgingFilter filter;
        lock (_publication)
        {
            revision = ++_revision;
            filter = Filter;
            _hasReport = false;
            PdfCommand.NotifyCanExecuteChanged();
        }
        var ledger = _host.DbPath;
        var rows = await _report.ReadAsync(() => _host.DbPath, ct => tools.AgingAsync(filter, ct));
        if (rows is null) return;

        // A filter change may occur after the reader checked cancellation
        // and before its continuation publishes the rows and the PDF payload.
        lock (_publication)
        {
            if (revision != _revision || filter != Filter || ledger != _host.DbPath) return;
            PublishReport(filter, rows);
        }
    }

    private void PublishReport(AgingFilter filter, IReadOnlyList<AgingRow> rows)
    {

        LatestReportRead.Publish(Rows, rows, static (r, i) => new OldLoanRowViewModel(r, i),
            static (v, r) => v.Row.Person.Id == r.Person.Id && v.Row.Person.Name == r.Person.Name
                && v.Row.Person.Phone == r.Person.Phone && v.Row.DaysIdle == r.DaysIdle
                && v.Row.Figures == r.Figures,
            static (v, r) => v.Row = r);

        // ⚠️ جمعِ کل فقط وقتی معنی دارد که واحدها یکی باشند. در حالتِ «همه»
        // لیتر و افغانی قاطی می‌شوند، پس عمداً جمع نشان داده نمی‌شود — همان
        // چیزی که PDFهای جدای «تیل» و «پول» در نسخهٔ وب رعایت می‌کردند.
        TotalText = filter == AgingFilter.All
            ? "—"
            : Shamsi.Money(Math.Round(rows.Sum(r => r.Figures.Albaqi), 0,
                                      MidpointRounding.AwayFromZero))
              + (filter == AgingFilter.Money ? " افغانی" : " لیتر");

        CountText = Shamsi.Money(rows.Count);
        Stale30 = Shamsi.Money(rows.Count(r => r.DaysIdle >= 30));
        Stale60 = Shamsi.Money(rows.Count(r => r.DaysIdle >= 60));
        OnPropertyChanged(nameof(IsEmpty));
        _hasReport = true;
        PdfCommand.NotifyCanExecuteChanged();
    }
}
