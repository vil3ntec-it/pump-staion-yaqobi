using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Printing;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Reporting.Pdf;

namespace PumpYaqobi.App.ViewModels.Sections;

public sealed partial class ExpenseRowViewModel : RowViewModel
{
    private readonly Expense _e;
    private readonly ExpenseSectionViewModel _owner;

    public ExpenseRowViewModel(Expense e, ExpenseSectionViewModel owner)
    {
        _e = e; _owner = owner;
        Loading = true;
        _dateShamsi = e.DateShamsi ?? "";
        _title = e.Title ?? "";
        _amount = e.Amount;
        _note = e.Note ?? "";
        Loading = false;
    }

    public Expense Entity => _e;

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private decimal _amount;
    [ObservableProperty] private string _note = "";

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnTitleChanged(string v) => Touch();
    partial void OnAmountChanged(decimal v) { Touch(); OnPropertyChanged(nameof(AmountText)); }
    partial void OnNoteChanged(string v) => Touch();

    public string AmountText { get => Shown(nameof(AmountText), Shamsi.MoneyOrBlank(Amount)); set { if (!Typed(nameof(AmountText), value)) return; Amount = Shamsi.Num(value); } }

    protected override void Apply()
    {
        _e.DateShamsi = EditedText(_e.DateShamsi, DateShamsi);
        _e.Title = EditedText(_e.Title, Title);
        _e.Amount = Amount;
        _e.Note = EditedText(_e.Note, Note);
    }

    protected override Task SaveAsync() => _owner.SaveEntityAsync(_e);
}

/// <summary>
/// ══ بخشِ مصارف ═════════════════════════════════════════════════════════════
/// فهرستِ مصارفِ یک ماه و جمعشان. همین جمع، در «مفاد/ضرر» هم به کار می‌رود —
/// پس یک نسخه بیشتر ندارد.
/// </summary>
public sealed partial class ExpenseSectionViewModel
    : LedgerSectionViewModel<ExpenseRowViewModel, Expense>
{
    private readonly ExpenseService _calc;

    public ExpenseSectionViewModel(AppHost host)
        : base("expenses", "expenses", "مصارف", host.ExpenseLedger)
    {
        // ↓ درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = "expense";

        _calc = host.Expenses; _host = host;
        // «📝 یادداشت این بخش» — همتای ‎.sec-note-box‎ی سایت. کلیدش همان
        // کلیدِ نسخهٔ وب است تا نوت‌های واردشده سرِ جای خودشان بنشینند.
        Notes = new SectionNotesViewModel(Id, host.SectionNotes,
            (m, ok) => host.Toast(m, ok ? ToastKind.Ok : ToastKind.Warn));
        // «✅ جدول ماه … باز شد» — همان پیامِ سایت پس از «📅 ماه جدید»
        Toast = t => host.Toast(t, ToastKind.Ok);
    }

    private readonly AppHost _host;

    /// <summary>جمعِ ماهِ انتخاب‌شده — همان چیزی که در «مفاد/ضرر» هم به کار می‌رود.</summary>
    [ObservableProperty] private decimal _total;
    /// <summary>«مصارف امروز» — فقط ردیف‌های همین تاریخ.</summary>
    [ObservableProperty] private decimal _todayTotal;
    /// <summary>«مصارف کل» — همهٔ ماه‌ها، نه فقط ماهِ روی صفحه.</summary>
    [ObservableProperty] private decimal _grandTotal;

    public string TotalText => Shamsi.Money(Total);
    public string TodayText => Shamsi.Money(TodayTotal);
    public string GrandText => _grandMessage ?? Shamsi.Money(GrandTotal);

    partial void OnTotalChanged(decimal v) => OnPropertyChanged(nameof(TotalText));
    partial void OnTodayTotalChanged(decimal v) => OnPropertyChanged(nameof(TodayText));
    partial void OnGrandTotalChanged(decimal v) => OnPropertyChanged(nameof(GrandText));

    /// <summary>
    /// واردِ مصارف که می‌شویم، جدول از دیتابیس تازه می‌شود — ردیف‌های «مصرف»ِ
    /// ورق ممکن است همین حالا اضافه شده باشند (سایت هم با هر ‎showSection‎
    /// دوباره ‎renderExpenses‎ را صدا می‌زد).
    /// </summary>
    /// <summary>
    /// ⛔ فعال‌سازیِ این بخش فقط دفترِ دیتابیس را دوباره می‌خواند، پس با
    /// <c>PumpDbContext.Version</c>ِ دست‌نخورده اصلاً صدا زده نمی‌شود —
    /// ریشهٔ «هر بخش رو باز می‌کنم جدول‌ها یک ثانیه بعد میان» (۱۴۰۵/۰۷/۰۵).
    /// شرحش بالای <see cref="SectionViewModel.ActivationOnlyReadsDb"/>.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;
    public override bool ActivationRepeatsLoad => true;

    public override async Task OnActivatedAsync()
    {
        if (IsLoaded) await ReloadWithMonthsAsync();
    }

    protected override ExpenseRowViewModel Wrap(Expense e) => new(e, this);
    protected override long EntityIdOf(ExpenseRowViewModel r) => r.Entity.Id;
    protected override Expense EntityOf(ExpenseRowViewModel r) => r.Entity;

    protected override Action CalculateFull(IEnumerable<Expense> source)
    {
        var today = Shamsi.Today();
        decimal sum = 0, daily = 0;
        foreach (var row in source)
        {
            sum += row.Amount;
            if (Shamsi.SameDay(today, row.DateShamsi)) daily += row.Amount;
        }
        return () => { Total = sum; TodayTotal = daily; _ = RefreshGrandAsync(); };
    }

    protected override void Recalc()
    {
        Total = _calc.Total(Rows.Select(r => r.Entity));
        var today = Shamsi.Today();
        TodayTotal = _calc.Total(Rows.Select(r => r.Entity).Where(e => Shamsi.SameDay(e.DateShamsi, today)));
        _ = RefreshGrandAsync();
    }

    /// <summary>
    /// «مصارف کل» از همهٔ ماه‌ها خوانده می‌شود، نه از ردیف‌های روی صفحه.
    ///
    /// ⚠️ پیش از این ‎ListAsync(null)‎ بود: همهٔ ردیف‌های همهٔ ماه‌ها به شیءِ
    /// کامل تبدیل می‌شدند تا یک عدد جمع شود — و چون ‎Recalc‎ با هر ویرایشِ هر
    /// خانه صدا زده می‌شود، این کار با هر تایپ تکرار می‌شد. حالا فقط همان یک
    /// ستون خوانده می‌شود و جمع در حافظه با ‎decimal‎ زده می‌شود؛ عدد مو‌به‌مو
    /// همان است.
    /// </summary>
    private string? _grandMessage;
    private CancellationTokenSource? _grandRead;

    protected override void OnVisibilityChanged(bool shown)
    {
        base.OnVisibilityChanged(shown);
        if (!shown) _grandRead?.Cancel();
        else if (_grandMessage != null && TotalsReady && _grandRead == null)
            _ = RefreshGrandAsync();
    }

    private async Task RefreshGrandAsync()
    {
        _grandRead?.Cancel();
        using var read = _grandRead = new CancellationTokenSource();
        var gen = RowViewModel.LedgerGeneration;
        _grandMessage = "…";
        OnPropertyChanged(nameof(GrandText));
        try
        {
            await Task.Delay(100, read.Token);
            var result = await Task.Run(() => _host.ExpenseLedger.SumAsync(e => e.Amount, ct: read.Token), read.Token);
            if (read.IsCancellationRequested || gen != RowViewModel.LedgerGeneration) return;
            GrandTotal = result;
            _grandMessage = null;
            OnPropertyChanged(nameof(GrandText));
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (read.IsCancellationRequested || gen != RowViewModel.LedgerGeneration) return;
            _grandMessage = "جمع در دسترس نیست";
            OnPropertyChanged(nameof(GrandText));
            SaveGuard.ReportFailure(ex.Message);
        }
        finally { if (_grandRead == read) _grandRead = null; }
    }

    /// <summary>ردیفِ «جمله» — جمعِ همین ماه؛ همان عددی که «مفاد/ضرر» می‌خواند.</summary>
    protected override IReadOnlyList<TotalCell> BuildTotals() => new[]
    {
        new TotalCell("مبلغِ ماه", TotalText, "Pump.Warn", column: "مبلغ"),
        new TotalCell("امروز", TodayText, column: TotalCell.NoColumn),
    };

    /// <summary>‎pdfExpenses(monthKey)‎ — ورقِ مصارفِ همین ماه.</summary>
    [RelayCommand]
    private async Task PdfAsync()
    {
        var rows = await ReportRowsAsync();
        var input = new ExpenseReportInput(Shamsi.MonthLabel(Month), rows,
                                           Shamsi.Today(), DocDates.Line());
        await Documents.ShowAsync(() => new ExpenseReport(input),
                                   "مصارف " + Shamsi.MonthLabel(Month));
    }
}
