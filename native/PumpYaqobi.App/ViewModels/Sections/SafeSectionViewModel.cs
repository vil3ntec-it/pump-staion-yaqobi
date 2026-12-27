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

/// <summary>یک ردیفِ گاوصندوق روی جدول.</summary>
public sealed partial class SafeRowViewModel : RowViewModel
{
    private readonly SafeEntry _e;
    private readonly SafeSectionViewModel _owner;

    public SafeRowViewModel(SafeEntry e, SafeSectionViewModel owner)
    {
        _e = e; _owner = owner;
        Loading = true;
        _dateShamsi = e.DateShamsi ?? "";
        _isBardagi = e.Kind == SafeEntryKind.Bardagi;
        _title = e.Title ?? "";
        _amount = e.Amount;
        _isUsd = e.Currency == Currency.Usd;
        _note = e.Note ?? "";
        Loading = false;
    }

    public SafeEntry Entity => _e;

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private bool _isBardagi;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private decimal _amount;
    [ObservableProperty] private bool _isUsd;
    [ObservableProperty] private string _note = "";

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnIsBardagiChanged(bool v)
    { Touch(); OnPropertyChanged(nameof(KindText)); OnPropertyChanged(nameof(KindChipBrushKey)); }
    partial void OnTitleChanged(string v) => Touch();
    partial void OnAmountChanged(decimal v) { Touch(); OnPropertyChanged(nameof(AmountText)); }
    partial void OnIsUsdChanged(bool v)
    { Touch(); OnPropertyChanged(nameof(CurrencyText)); OnPropertyChanged(nameof(CurrencyChipBrushKey)); }
    partial void OnNoteChanged(string v) => Touch();

    /// <summary>مبلغ برای نمایش و تایپ: با جداکنندهٔ هزارگان دیده می‌شود و
    /// هنگامِ تایپ، هم رقمِ فارسی می‌پذیرد هم لاتین هم کاما.</summary>
    public string AmountText
    {
        get => Shown(nameof(AmountText), Shamsi.Money(Amount));
        set { if (!Typed(nameof(AmountText), value)) return; Amount = Shamsi.Num(value); }
    }

    /// <summary>گزینه‌های کشویی — رشته، نه ‎ComboBoxItem‎ (باگِ ‎SelectedItem‎).</summary>
    public static string[] KindOptions { get; } = { "بردگی", "ماندگی" };
    public static string[] CurrencyOptions { get; } = { "افغانی", "دالر" };

    public string KindText
    {
        get => IsBardagi ? "بردگی" : "ماندگی";
        set => IsBardagi = value == "بردگی";
    }

    public string CurrencyText
    {
        get => IsUsd ? "دالر" : "افغانی";
        set => IsUsd = value == "دالر";
    }

    // ══ کپسول به‌جای کشویی ════════════════════════════════════════════════
    //
    // خواستهٔ صاحب ریپو، دو بار: «اون علامتِ ▾ فقط جا گرفته، حذفش کن» و
    // «با تب یا اینتر عوض بشه».
    //
    // ⚠️ و یک دلیلِ سنجیده هم دارد: هر ‎ComboBox‎ی داخلِ خانه یک قالبِ کامل با
    // ‎Popup‎ و ‎ItemsPresenter‎ی خودش می‌سازد. ‎ledgerperf‎ روی گاوصندوقِ
    // ۲۰۰ ردیفی: با کشویی ۲٬۳۷۴ میلی‌ثانیه، بی آن ۱٬۴۷۴ — یعنی نزدیک به
    // چهل درصدِ وقتِ باز شدن مالِ همین دو ستون بود.
    //
    // ‎ExcelGrid‎ کلاسِ ‎celltoggle‎ را با ‎Enter‎/‎Tab‎ می‌زند.

    public string KindChipBrushKey => IsBardagi ? "Pump.Danger" : "Pump.Ok";
    public string CurrencyChipBrushKey => IsUsd ? "Pump.Accent" : "Pump.Text";

    [RelayCommand]
    private void ToggleKind() => IsBardagi = !IsBardagi;

    [RelayCommand]
    private void ToggleCurrency() => IsUsd = !IsUsd;

    protected override void Apply()
    {
        _e.DateShamsi = EditedText(_e.DateShamsi, DateShamsi);
        _e.Kind = IsBardagi ? SafeEntryKind.Bardagi : SafeEntryKind.Mandagi;
        _e.Title = EditedText(_e.Title, Title);
        _e.Amount = Amount;
        _e.Currency = IsUsd ? Currency.Usd : Currency.Afn;
        _e.Note = EditedText(_e.Note, Note);
    }

    protected override Task SaveAsync() => _owner.SaveEntityAsync(_e);
}

/// <summary>
/// ══ بخشِ گاوصندوق ══════════════════════════════════════════════════════════
/// همان صفحهٔ <c>renderSafe</c>ِ نسخهٔ وب: بردگی/ماندگیِ یک ماه و سه کادرِ جمع.
/// دو ارز هرگز با هم جمع نمی‌شوند — قاعدهٔ ثابتِ برنامه.
/// </summary>
public sealed partial class SafeSectionViewModel : LedgerSectionViewModel<SafeRowViewModel, SafeEntry>
{
    private readonly SafeService _calc;

    private readonly AppHost _host;


    public SafeSectionViewModel(AppHost host)
        : base("safe", "safe", "گاوصندوق", host.SafeLedger)
    {
        // ↓ درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = "safe";

        _host = host;
        _calc = host.Safe;
        // «📝 یادداشت این بخش» — همتای ‎.sec-note-box‎ی سایت. کلیدش همان
        // کلیدِ نسخهٔ وب است تا نوت‌های واردشده سرِ جای خودشان بنشینند.
        Notes = new SectionNotesViewModel(Id, host.SectionNotes,
            (m, ok) => host.Toast(m, ok ? ToastKind.Ok : ToastKind.Warn));
        // «✅ جدول ماه … باز شد» — همان پیامِ سایت پس از «📅 ماه جدید»
        Toast = t => host.Toast(t, ToastKind.Ok);
    }

    [ObservableProperty] private SafeSummary _summary;

    public string BardagiAfn => Shamsi.Money(Summary.Bardagi.Afn);
    public string BardagiUsd => Shamsi.Money(Summary.Bardagi.Usd);
    public string MandagiAfn => Shamsi.Money(Summary.Mandagi.Afn);
    public string MandagiUsd => Shamsi.Money(Summary.Mandagi.Usd);
    public string NetAfn => Shamsi.Money(Summary.Net.Afn);
    public string NetUsd => Shamsi.Money(Summary.Net.Usd);

    partial void OnSummaryChanged(SafeSummary value)
    {
        OnPropertyChanged(nameof(BardagiAfn)); OnPropertyChanged(nameof(BardagiUsd));
        OnPropertyChanged(nameof(MandagiAfn)); OnPropertyChanged(nameof(MandagiUsd));
        OnPropertyChanged(nameof(NetAfn)); OnPropertyChanged(nameof(NetUsd));
    }

    /// <summary>
    /// ⛔ فروشِ ورق/پارچه در <b>نخستین ردیفِ خالیِ همین ماه</b>ِ گاوصندوق می‌نشیند
    /// (‎ShiftWaraqSyncService.SyncSalesToSafeAsync‎). بی خواندنِ دوباره، همان
    /// ردیف هنوز «خالی» دیده می‌شد، کاربر در آن تایپ می‌کرد و ذخیره (که کلِ ردیف
    /// را می‌نویسد) فروشِ ورق را پاک می‌کرد. همان قاعدهٔ مصارف؛ و با ترمزِ
    /// ‎Version‎، دفترِ دست‌نخورده هیچ خواندنی ندارد.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;
    public override bool ActivationRepeatsLoad => true;

    public override async Task OnActivatedAsync()
    {
        if (IsLoaded) await ReloadWithMonthsAsync();
    }

    /// <summary>
    /// ⛔ بردگی به نامِ یک شرکت ⇒ رسید در حسابِ همان شرکت، با همان ارز
    /// (‎SafeCompanySyncService‎). نامِ ناشناس هیچ حسابی نمی‌سازد.
    /// </summary>
    public override async Task SaveEntityAsync(SafeEntry e)
    {
        await base.SaveEntityAsync(e);
        var res = await _host.SafeSync.SyncAsync(e);
        if (res == PumpYaqobi.Services.Data.ExchangeLinkResult.Linked && _linkedOnce.Add(e.Id))
            _host.Toast("✅ رسید در حسابِ شرکت ثبت شد", ToastKind.Ok);
    }
    private readonly HashSet<long> _linkedOnce = new();

    protected override async Task BeforeDeleteAsync(SafeEntry e) => await _host.SafeSync.UnlinkAsync(e);

    protected override SafeRowViewModel Wrap(SafeEntry e) => new(e, this);
    protected override long EntityIdOf(SafeRowViewModel r) => r.Entity.Id;
    protected override SafeEntry EntityOf(SafeRowViewModel r) => r.Entity;
    protected override SafeEntry NewEntity() =>
        new() { DateShamsi = Shamsi.Today(), Kind = SafeEntryKind.Mandagi };

    /// <summary>جمع‌ها از همان سرویسِ آزمودهٔ لایهٔ Application می‌آیند.</summary>
    protected override Action CalculateFull(IEnumerable<SafeEntry> source)
    {
        var result = _calc.Summarize(source);
        return () => Summary = result;
    }

    protected override void Recalc() => Summary = _calc.Summarize(Rows.Select(r => r.Entity));

    /// <summary>
    /// ردیفِ «جمله» — ⚠️ افغانی و دالر در دو خانهٔ جدا می‌مانند و هرگز با هم
    /// جمع نمی‌شوند (همان قاعدهٔ سرویس: نرخ وارد حساب نمی‌شود).
    /// </summary>
    protected override IReadOnlyList<TotalCell> BuildTotals() => new[]
    {
        // ══ سه خانه، نه شش ═════════════════════════════════════════════════
        //
        // گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۰۷): «پایینِ جدول، توی جمله‌ها چی‌ها
        // نوشته درستش کن؛ خیلی خراب است… با کادرهای خودِ همان کادر وصل نیست،
        // هم‌اندازهٔ همان‌ها نمی‌شود، و آدم نمی‌فهمد چی به چیه.»
        //
        // ⛔ ریشه دو تا بود و هر دو بسته شد:
        //   ۱) شش خانهٔ بی‌ستون در نواری که شش ستون دارد ⇒ هیچ‌وقت روی مرزِ
        //      ستون‌ها نمی‌نشستند (‎TotalsStrip.Snap‎ حالا سه خانه را می‌چسباند،
        //      شش تا جا نمی‌شد).
        //   ۲) «بردگی (افغانی)» و «بردگی ($)» دو خانهٔ جدا بودند و واحد فقط
        //      در برچسبِ ریزِ بالا نوشته می‌شد. حالا هر خانه یک موضوع است و
        //      واحد **کنارِ خودِ عدد** است.
        //
        // ⚠️ هیچ عددی عوض نشد و هیچ جمعِ تازه‌ای ساخته نشد — همان شش عددِ
        // ‎Summary‎، سه‌تا-سه‌تا در یک خانه. افغانی و دالر همچنان **هرگز** با
        // هم جمع نمی‌شوند (قاعدهٔ خودِ سرویس: نرخ وارد حساب نمی‌شود).
        new TotalCell("بردگی", BardagiAfn + " افغانی · " + BardagiUsd + " $",
                      "Pump.Warn", TotalCell.NoColumn),
        new TotalCell("ماندگی", MandagiAfn + " افغانی · " + MandagiUsd + " $",
                      "Pump.Ok", TotalCell.NoColumn),
        //  ⚠️ رنگ از افغانی می‌آید (ارزِ اصلیِ دفتر)؛ منفی بودنِ هر کدام از
        //  دو عدد سرخش می‌کند، وگرنه یک خالصِ منفیِ دالری بی‌نشان می‌مانْد.
        new TotalCell("خالص", NetAfn + " افغانی · " + NetUsd + " $",
                      Summary.Net.Afn < 0m || Summary.Net.Usd < 0m ? "Pump.Danger" : "Pump.Ok",
                      TotalCell.NoColumn),
    };

    /// <summary>‎printSafe(monthKey)‎ — ورقِ همین ماه، همان‌طور که روی صفحه است.</summary>
    [RelayCommand]
    private async Task PdfAsync()
    {
        // ⚠️ عکسِ ردیف‌ها همین‌جا — روی نخِ رابط — گرفته می‌شود، نه داخلِ
        // سازندهٔ سند: ‎Rows‎ یک ‎ObservableCollection‎ است و خواندنش از نخِ
        // پس‌زمینه، وقتی کاربر هم‌زمان ردیفی می‌افزاید، می‌ترکد.
        var rows = await ReportRowsAsync();
        var input = new SafeReportInput(Shamsi.MonthLabel(Month), rows, DocDates.Line());
        await Documents.ShowAsync(() => new SafeReport(input, _calc),
                                   "گاوصندوق " + Shamsi.MonthLabel(Month));
    }
}
