using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Printing;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Reporting.Pdf;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یک ردیفِ چکنه. «بردگی» و «الباقی» محاسبه‌اند مگر ردیفِ پولی.</summary>
public sealed partial class RetailRowViewModel : RowViewModel
{
    private readonly RetailRow _e;
    private readonly RetailSectionViewModel _owner;

    public RetailRowViewModel(RetailRow e, RetailSectionViewModel owner)
    {
        _e = e; _owner = owner;
        Loading = true;
        _dateShamsi = e.DateShamsi ?? "";
        _name = e.Name ?? "";
        _fuel = e.Fuel;
        _liters = e.Liters;
        _pricePerLiter = e.PricePerLiter;
        _byMoney = e.ByMoney;
        _manualBardagi = e.Bardagi;
        _rasid = e.Rasid;
        _note = e.Note ?? "";
        Loading = false;
    }

    public RetailRow Entity => _e;

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private FuelType _fuel;
    [ObservableProperty] private decimal _liters;
    [ObservableProperty] private decimal _pricePerLiter;
    [ObservableProperty] private bool _byMoney;
    [ObservableProperty] private decimal _manualBardagi;
    [ObservableProperty] private decimal _rasid;
    [ObservableProperty] private string _note = "";

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnNameChanged(string v) => Touch();
    partial void OnFuelChanged(FuelType v) { Touch(); OnPropertyChanged(nameof(FuelText)); }
    // ⚠️ همان قاعدهٔ ‎updateChakana‎: نوشتن در «مقدار بردگی» یعنی حالتِ دستی،
    // و نوشتنِ دوبارهٔ تیل/فی حالتِ خودکار (تیل×فی) را برمی‌گرداند.
    partial void OnLitersChanged(decimal v) { Touch(); AutoIfMeasured(); Refresh(); }
    partial void OnPricePerLiterChanged(decimal v) { Touch(); AutoIfMeasured(); Refresh(); }
    partial void OnByMoneyChanged(bool v) { Touch(); Refresh(); }
    partial void OnManualBardagiChanged(decimal v) { Touch(); Refresh(); }

    private void AutoIfMeasured()
    {
        if (Liters > 0m && (PricePerLiter > 0m || ManualBardagi == 0m)) ByMoney = false;
    }
    partial void OnRasidChanged(decimal v) { Touch(); Refresh(); }
    partial void OnNoteChanged(string v) => Touch();

    private void Refresh()
    {
        OnPropertyChanged(nameof(LitersText)); OnPropertyChanged(nameof(PriceText));
        OnPropertyChanged(nameof(ManualBardagiText)); OnPropertyChanged(nameof(RasidText));
        OnPropertyChanged(nameof(BardagiText)); OnPropertyChanged(nameof(AlbaqiText));
    }

    public string LitersText { get => Shown(nameof(LitersText), Shamsi.MoneyOrBlank(Liters)); set { if (!Typed(nameof(LitersText), value)) return; Liters = Shamsi.Num(value); } }
    public string PriceText { get => Shown(nameof(PriceText), Shamsi.MoneyOrBlank(PricePerLiter)); set { if (!Typed(nameof(PriceText), value)) return; PricePerLiter = Shamsi.Num(value); } }
    public string ManualBardagiText { get => Shown(nameof(ManualBardagiText), Shamsi.MoneyOrBlank(ManualBardagi)); set { if (!Typed(nameof(ManualBardagiText), value)) return; ManualBardagi = Shamsi.Num(value); } }
    public string RasidText { get => Shown(nameof(RasidText), Shamsi.MoneyOrBlank(Rasid)); set { if (!Typed(nameof(RasidText), value)) return; Rasid = Shamsi.Num(value); } }

    /// <summary>
    /// «مقدار بردگی» — یک خانهٔ ویرایش‌پذیر، درست مثلِ نسخهٔ وب: خوانده‌شدنش
    /// عددِ محاسبه‌شده است و نوشتنِ دستی رویش، ردیف را «پولی» می‌کند.
    /// </summary>
    public string BardagiText
    {
        get => Shown(nameof(BardagiText), Shamsi.Money(_owner.Calc.Bardagi(_e)));
        set { if (!Typed(nameof(BardagiText), value)) return; ManualBardagi = Shamsi.Num(value); ByMoney = true; }
    }
    public string AlbaqiText => Shamsi.Money(_owner.Calc.Albaqi(_e));

    public string FuelText
    {
        get => Fuel.ToPersian();
        set => Fuel = value == "دیزل" ? FuelType.Diesel : FuelType.Petrol;
    }

    protected override void Apply()
    {
        _e.DateShamsi = EditedText(_e.DateShamsi, DateShamsi);
        _e.Name = EditedText(_e.Name, Name);
        _e.Fuel = Fuel;
        _e.Liters = Liters;
        _e.PricePerLiter = PricePerLiter;
        _e.ByMoney = ByMoney;
        _e.Bardagi = ManualBardagi;
        _e.Rasid = Rasid;
        _e.Note = EditedText(_e.Note, Note);
    }

    protected override Task SaveAsync() => _owner.SaveEntityAsync(_e);
}

/// <summary>
/// ══ بخشِ چکنه ══════════════════════════════════════════════════════════════
/// فروشِ خرد. ردیفِ «به پول» بردگی‌اش همان عددِ نوشته‌شده است، نه لیتر×فی —
/// همان قاعده‌ای که آزمونِ برابری با نسخهٔ وب رویش ایستاده.
/// </summary>
public sealed partial class RetailSectionViewModel
    : LedgerSectionViewModel<RetailRowViewModel, RetailRow>
{

    /// <summary>
    /// ⛔ برگشتن به این بخش دفترِ دیتابیس را دوباره می‌خواند (۱۴۰۵/۰۷/۱۶) — با ترمزِ
    /// ‎PumpDbContext.Version‎، پس بی تغییر هیچ پرس‌وجویی. پیش از این تا بستنِ برنامه
    /// همان عکسِ اول می‌ماند: رسیدی که از جای دیگر (رسیدِ چکنه، سطلِ زباله) آمد یا رفت
    /// دیده نمی‌شد، و تایپ در ردیفِ کهنه رسیدِ برگشته را دوباره زنده می‌کرد.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;
    public override bool ActivationRepeatsLoad => true;

    public override async Task OnActivatedAsync()
    {
        if (IsLoaded) await ReloadWithMonthsAsync();
    }
    public RetailSectionViewModel(AppHost host)
        : base("chakana", "debtrasid", "چکنه", host.RetailLedger)
    {
        // ↓ درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = "chakana";

        Calc = host.Retail;
        // «📝 یادداشت این بخش» — همتای ‎.sec-note-box‎ی سایت. کلیدش همان
        // کلیدِ نسخهٔ وب است تا نوت‌های واردشده سرِ جای خودشان بنشینند.
        Notes = new SectionNotesViewModel(Id, host.SectionNotes,
            (m, ok) => host.Toast(m, ok ? ToastKind.Ok : ToastKind.Warn));
        // «✅ جدول ماه … باز شد» — همان پیامِ سایت پس از «📅 ماه جدید»
        Toast = t => host.Toast(t, ToastKind.Ok);
    }

    internal RetailService Calc { get; }

    [ObservableProperty] private RetailSummary _summary;

    public string TotalLiters => Shamsi.Money(Summary.Liters);
    public string TotalBardagi => Shamsi.Money(Summary.Bardagi);
    public string TotalRasid => Shamsi.Money(Summary.Rasid);
    public string TotalAlbaqi => Shamsi.Money(Summary.Albaqi);

    partial void OnSummaryChanged(RetailSummary v)
    {
        OnPropertyChanged(nameof(TotalLiters)); OnPropertyChanged(nameof(TotalBardagi));
        OnPropertyChanged(nameof(TotalRasid)); OnPropertyChanged(nameof(TotalAlbaqi));
    }

    protected override RetailRowViewModel Wrap(RetailRow e) => new(e, this);
    protected override long EntityIdOf(RetailRowViewModel r) => r.Entity.Id;
    protected override RetailRow EntityOf(RetailRowViewModel r) => r.Entity;
    protected override Action CalculateFull(IEnumerable<RetailRow> source)
    {
        var result = Calc.Summarize(source);
        return () => Summary = result;
    }

    protected override void Recalc() => Summary = Calc.Summarize(Rows.Select(r => r.Entity));

    /// <summary>ردیفِ «جمله» — همان چهار عددِ بالای صفحه، ته جدول هم.</summary>
    protected override IReadOnlyList<TotalCell> BuildTotals() => new[]
    {
        new TotalCell("مقدار تیل", TotalLiters),
        new TotalCell("مقدار بردگی", TotalBardagi),
        new TotalCell("رسید", TotalRasid, "Pump.Ok"),
        new TotalCell("الباقی", TotalAlbaqi, Summary.Albaqi > 0m ? "Pump.Danger" : "Pump.Ok"),
    };

    /// <summary>‎pdfChakana(monthKey)‎ — ورقِ چکنهٔ همین ماه.</summary>
    [RelayCommand]
    private async Task PdfAsync()
    {
        var rows = await ReportRowsAsync();
        var input = new RetailReportInput(Shamsi.MonthLabel(Month), rows, DocDates.Line());
        await Documents.ShowAsync(() => new RetailReport(input, Calc),
                                   "چکنه " + Shamsi.MonthLabel(Month));
    }
}
