using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Printing;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Reporting.Pdf;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>
/// یک کارتِ شیفت — «☀️ شیفت روزانه» یا «🌙 شیفت شبانه».
/// چیدمانِ خانه‌ها مو‌به‌مو همان کارتِ نسخهٔ وب است: نامِ کارمند و شمارهٔ پایه،
/// شروع و ختمِ پایه با دکمهٔ انتقال، جملهٔ قرض، فی لیتر، فایدهٔ فی‌لیتر
/// (اتومات از مخزن) و چهار خانهٔ خودکار.
/// </summary>
public sealed partial class ShiftFormViewModel : ObservableObject
{
    private readonly ParchaSectionViewModel _owner;

    public ShiftFormViewModel(ShiftKind kind, ParchaSectionViewModel owner)
    {
        Kind = kind; _owner = owner;
        //  ⛔ «فایده» پشتِ رمزِ «مفاد/ضرر» است (‎ProfitVeil‎) — باز/بسته شد ⇒ همان لحظه
        ProfitVeil.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(ProfitText)));
    }

    public ShiftKind Kind { get; }
    public bool IsDay => Kind == ShiftKind.Day;
    public bool IsNight => !IsDay;

    public string Title => (IsDay ? "☀️ شیفت روزانه (" : "🌙 شیفت شبانه (") + _owner.FuelLabel + ")";
    public string SaveText => IsDay ? "💾 ذخیره شیفت روز" : "💾 ذخیره شیفت شب";
    public string SavedText => IsDay ? "✅ شیفت روز ذخیره شد" : "✅ شیفت شب ذخیره شد";
    /// <summary>
    /// ══ ⛔ هیچ فلشی روی این دو دکمه نیست — و نباید برگردد ══════════════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «توی بخشِ پارچه‌ها دکمه‌های چپ و راست
    /// برعکس کار می‌کنن.»
    ///
    /// ⚠️ <b>رفتارشان درست بود</b> (‎PullBase‎ ختمِ کارتِ دیگر را در شروعِ
    /// این می‌نشاند و ‎PushBase‎ برعکس؛ هر دو سنجیده شدند). آن‌چه برعکس بود
    /// نوشتهٔ رویشان:
    ///
    ///   ۱) کارتِ روز ستونِ صفر است و در چیدمانِ راست‌به‌راست‌به‌چپ <b>سمتِ
    ///      راست</b> رندر می‌شود، پس «از شب» یعنی از چپ به راست — ولی فلشِ
    ///      ‎←‎ رویش نوشته بود.
    ///   ۲) و بدتر: ‎←‎ و ‎→‎ هر دو ‎Bidi_Mirrored=Yes‎ هستند، پس در متنِ
    ///      راست‌به‌چپ خودِ شکل‌دهنده آینه‌شان می‌کند. یعنی هر عددی هم که
    ///      می‌گذاشتیم، «درست» بودنش به رفتارِ رندرِ متن بند بود.
    ///
    /// پس فلش برداشته شد و جایش <b>واژه</b> نشست: ابهامِ جهت با واژه پیش
    /// نمی‌آید. ⛔ فلش را برنگردانید.
    /// </summary>
    public string PullText => IsDay ? "گرفتن از شب" : "گرفتن از روز";
    public string PushText => IsDay ? "فرستادن به شب" : "فرستادن به روز";

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _pumpNum = "";
    [ObservableProperty] private string _start = "";
    [ObservableProperty] private string _end = "";
    /// <summary>لیترِ آزمایشیِ پمپ (۱۴۰۵/۰۷/۲۲) — از فروش کم می‌شود؛ نه قرض نه مصرف.</summary>
    [ObservableProperty] private string _test = "";
    [ObservableProperty] private string _debt = "";
    [ObservableProperty] private string _price = "";
    [ObservableProperty] private string _profitPer = "";
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private bool _saved;

    /// <summary>جلوگیری از حلقه وقتی خودِ ‎calcShift‎ کادرِ فایده را می‌نویسد.</summary>
    private bool _writingProfitPer;

    // ══ «این پایه از پایهٔ قبلی کمتر است» ════════════════════════════════
    //
    // خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «اگر پارچهٔ اول ۲۲۳۰۰۰ بود و
    // چندین پارچه با عددهای بالاتر دادم و بعد یکی پیدا شد که ۲۲۲۰۰۰ باشد،
    // یک پیام بیاید بغلِ همان کادرِ شروع پایه و بگوید این کمتر است — و
    // مانعی نباشد.»
    //
    // ⛔ **مانع نیست.** ذخیره می‌شود، فقط نشان می‌گذارد. شمارندهٔ پایه واقعاً
    // می‌تواند عوض شود (تعویضِ پایه، صفر شدنِ شمارنده) و قفل کردنِ کاربر روی
    // دادهٔ درست بدتر از نشان دادنِ یک هشدار است.
    //
    // ⚠️ دکمهٔ «دیدم» فقط **همین یک ذخیره** را عادی می‌کند؛ با عوض شدنِ عدد
    // دوباره سنجیده می‌شود، وگرنه یک بار زدنش هشدار را برای همیشه می‌بُرد.

    /// <summary>هشدارِ کنارِ کادرِ «شروع پایه» — یک خط، همیشه همان‌جا.</summary>
    [ObservableProperty] private bool _lowBase;
    [ObservableProperty] private string _lowBaseText = "";

    /// <summary>
    /// ⛔ <b>خودِ عدد داخلِ کادرش سرخ می‌شود.</b> خواستهٔ صریحِ صاحب ریپو
    /// (۱۴۰۵/۰۷/۰۶): «و توی خود همون کادر هم عدد سرخ بشه.» پیش از این تنها
    /// نشانه یک کادرِ هشدارِ کنارِ فرم بود که با رفتن به کادرِ دیگر از چشم
    /// می‌افتاد.
    /// </summary>
    public string StartBrushKey => LowBase ? "Pump.Danger" : "Pump.Text";
    /// <summary>«دیدم / اوکی» زده شد — پس ردیفِ ورق سرخ نمی‌شود.</summary>
    [ObservableProperty] private bool _lowBaseAcked;

    /// <summary>سرخ شدنِ ردیفِ ورق = هشدار هست و «دیدم» زده نشده.</summary>
    public bool LowBaseUnacked => LowBase && !LowBaseAcked;

    partial void OnLowBaseChanged(bool v)
    {
        OnPropertyChanged(nameof(LowBaseUnacked));
        OnPropertyChanged(nameof(StartBrushKey));
    }
    partial void OnLowBaseAckedChanged(bool v) => OnPropertyChanged(nameof(LowBaseUnacked));

    /// <summary>«✔ دیدم» — سرخی برداشته می‌شود، عدد دست نمی‌خورد.</summary>
    [RelayCommand]
    private void AckLowBase() { LowBaseAcked = true; LowBase = false; }

    /// <summary>
    /// ⚠️ **حین بار شدنِ کارت سنجیده نمی‌شود** و این لازم است، نه سلیقه:
    /// «بزرگ‌ترین ختمِ ثبت‌شده» شاملِ ختمِ **خودِ همین شیفت** هم هست، پس هر
    /// شیفتِ ذخیره‌شده‌ای که باز شود ‎Start &lt; MaxEnd‎ می‌دهد و هشدار برای
    /// هر پارچهٔ سالمی هم بالا می‌آمد. هشدار مالِ لحظهٔ **تایپ** است.
    /// </summary>
    private bool _loading;

    partial void OnPumpNumChanged(string v)
    {
        if (_loading) return;
        _owner.CheckLowBase(this);
        _owner.RecheckSibling(this);
    }

    // ══ «ختمِ قبلی در همین تاریخ» — پیشنهادِ شروعِ پایه (۱۴۰۵/۰۷/۲۳) ═══════════
    //  گزارشِ صاحب ریپو: «روزهای زیادی را رساندم؛ حالا روزِ قدیمیِ جامانده را می‌زنم و شروعِ پایهٔ
    //  همان تاریخ را نمی‌آورد که بزنم — همان آخرین را نشان می‌دهد و هشدار می‌دهد.» حالا ختمِ شیفتِ
    //  **درست پیش از همین تاریخ** (همان زنجیرهٔ ‎PrevEndAsync‎ِ هشدار) در کادر دیده می‌شود و «⤵ همان»
    //  می‌نشاندش. ⛔ خودکار در کادر نوشته نمی‌شود: کارت را «ذخیره‌نشده» می‌کرد و عددِ کاربر را می‌پوشاند.
    [ObservableProperty] private decimal _prevEnd;
    [ObservableProperty] private string _prevEndHint = "0";
    public bool CanUsePrevEnd => PrevEnd > 0m && StartValue != PrevEnd;
    public string UsePrevEndTip => "شروعِ پایه = ختمِ شیفتِ پیش از همین تاریخ: " + PrevEndHint;
    partial void OnPrevEndChanged(decimal v)
    {
        PrevEndHint = v > 0m ? Shamsi.Money(v) : "0";
        OnPropertyChanged(nameof(CanUsePrevEnd));
        OnPropertyChanged(nameof(UsePrevEndTip));
    }

    [RelayCommand]
    private void UsePrevEnd() { if (PrevEnd > 0m) Start = Shamsi.Money(PrevEnd); }

    partial void OnStartChanged(string v)
    {
        OnPropertyChanged(nameof(CanUsePrevEnd));
        Recalc();
        if (_loading) return;
        LowBaseAcked = false;
        _owner.CheckLowBase(this);
    }
    partial void OnEndChanged(string v)
    {
        Recalc();
        if (!_loading) _owner.RecheckSibling(this);
    }
    partial void OnDebtChanged(string v) => Recalc();
    partial void OnTestChanged(string v) => Recalc();
    partial void OnPriceChanged(string v) => Recalc();

    /// <summary>
    /// ‎oninput="onProfitPerManual(p)"‎ در نسخهٔ وب هم بلافاصله ‎calcShift‎ را
    /// صدا می‌زد؛ پس تایپِ دستی هم از همین مسیر می‌گذرد و اگر فیِ خرید و فیِ
    /// فروش هر دو مثبت باشند، همان لحظه پس زده می‌شود. عمداً همان.
    /// </summary>
    partial void OnProfitPerChanged(string v) { if (!_writingProfitPer) Recalc(); }

    /// <summary>دکمهٔ «ذخیره شیفت …» روی همین کارت.</summary>
    [RelayCommand]
    private Task SaveAsync() => _owner.SaveShiftAsync(this);

    private void SetProfitPerQuiet(string v)
    {
        if (_profitPer == v) return;
        _writingProfitPer = true;
        _profitPer = v;
        OnPropertyChanged(nameof(ProfitPer));
        _writingProfitPer = false;
    }

    /// <summary>
    /// ⛔ نخستین کادرِ عددیِ ناخوانا (شورا، بندِ ۱) — پیش از این ‎Shamsi.Num‎ آن را ۰
    /// می‌خواند و پارچه با شروع/ختم/فیِ صفر ذخیره و به ورق و گاوصندوق می‌رفت.
    /// </summary>
    public string? BadNumber() => Shamsi.FirstUnreadable(
        ("شمارهٔ پایه", PumpNum), ("شروع پایه", Start), ("ختم پایه", End), ("لیتر آزمایشی", Test),
        ("فی لیتر", Price), ("جمله قرض", Debt), ("فایده فی لیتر", ProfitPer));

    public decimal StartValue => Shamsi.Num(Start);
    public decimal EndValue => Shamsi.Num(End);
    public decimal TestValue => Shamsi.Num(Test);
    public decimal DebtValue => Shamsi.Num(Debt);
    public decimal PriceValue => Shamsi.Num(Price);
    public decimal ProfitPerValue => Shamsi.Num(ProfitPer);

    /// <summary>‎calcShift(p)‎ با همان ورودی‌هایی که آن تابع از DOM می‌خواند.</summary>
    public ShiftCalc N => _owner.Calc.CalcShift(
        StartValue, EndValue, PriceValue, DebtValue, _owner.BuyPerLiter, ProfitPerValue, TestValue);

    // خانه‌های خودکار و نوشته‌هایشان از خودِ ShiftCalc می‌آیند تا آزمونِ
    // برابری همان چیزی را بسنجد که این‌جا نشان داده می‌شود.
    public string SaleText => N.SaleText;
    public string MoneyText => N.MoneyText;
    public string ProfitText => ProfitVeil.Show(N.ProfitText);
    public string AvailableText => N.AvailableText;
    public string BuyPerLabel => N.BuyPerLabel;

    /// <summary>‎availEl.style.color = available >= 0 ? var(--green) : var(--red)‎</summary>
    public string AvailableBrushKey => N.AvailableIsNegative ? "Pump.Danger" : "Pump.Ok";

    /// <summary>
    /// همان کاری که ‎calcShift‎ می‌کرد: اول کادرِ فایده را (در صورتِ خودکار
    /// بودن) می‌نویسد، بعد چهار خانهٔ محاسبه‌شده را تازه می‌کند.
    /// </summary>
    public void Recalc()
    {
        var n = N;
        if (n.ProfitPerIsAuto)
            SetProfitPerQuiet(n.ProfitPerBox.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));

        foreach (var name in new[] { nameof(SaleText), nameof(MoneyText), nameof(ProfitText),
                                     nameof(AvailableText), nameof(AvailableBrushKey),
                                     nameof(BuyPerLabel) })
            OnPropertyChanged(name);
    }

    /// <summary>‎clearShiftInputs(p)‎ — و بعد نرخِ اتحادیه دوباره می‌نشیند.</summary>
    public void Clear() => Load(null);

    public void Load(ShiftData? s)
    {
        _loading = true;
        Name = s?.Name ?? "";
        LowBase = false; LowBaseAcked = false; LowBaseText = "";
        PumpNum = s is null || s.PumpNum == 0 ? "" : s.PumpNum.ToString();
        Start = s is null || s.Start == 0m ? "" : Shamsi.Money(s.Start);
        End = s is null || s.End == 0m ? "" : Shamsi.Money(s.End);
        Test = s is null || s.TestLiters == 0m ? "" : Shamsi.Money(s.TestLiters);
        Debt = s is null || s.Debt == 0m ? "" : Shamsi.Money(s.Debt);
        Note = s?.Note ?? "";
        Saved = s is not null && s.Id != 0;

        SetProfitPerQuiet(s is null || s.ProfitPer == 0m ? "" : Shamsi.Money(s.ProfitPer));

        // ── باگ‌فیکسِ نسخهٔ وب که این‌جا هم لازم است ──────────────────────
        // ‎clearShiftInputs‎ فی را پاک می‌کرد و بعد ‎reapplyUnionRateToPrefix‎
        // نرخِ روزِ اتحادیه را دوباره می‌نشاند. اگر این نباشد، «پارچهٔ جدید»
        // نرخِ روز را می‌بَرد و کارمند باید هر بار دستی بنویسد.
        if (s is not null && s.Price != 0m) Price = Shamsi.Money(s.Price);
        else ReapplyUnionRate();

        _loading = false;
        Recalc();
        _loadedPrint = Print();
        _loadedId = s?.Id ?? 0;
    }

    // ══ «کاربر در این کارت چیزی نوشته که هنوز ذخیره نکرده؟» (۱۴۰۵/۰۷/۱۷) ════
    //
    // پایهٔ ورق و تاریخچه حالا شیفتِ پارچه را هم عوض می‌کنند. کارتی که همان
    // شیفت را نشان می‌دهد با برگشتن به بخش باید عددِ تازه را بگیرد — وگرنه
    // «ذخیره»ی بعدی عددِ کهنه را برمی‌گرداند. ⛔ ولی کارتی که کاربر در آن
    // تایپ کرده هرگز زیرِ دستش عوض نمی‌شود.
    private string _loadedPrint = "";
    private long _loadedId;

    private string Print() => string.Join("|", Name, PumpNum, Start, End, Test, Debt, Price, Note);

    /// <summary>از آخرین بار شدن، کاربر چیزی را عوض کرده؟</summary>
    public bool IsEdited => Print() != _loadedPrint;

    /// <summary>شیفتی که الان در کارت است (۰ = کارتِ خالی).</summary>
    public long LoadedId => _loadedId;

    /// <summary>
    /// کاربر در این کارت چیزی نوشته که هنوز ثبت نشده؟ (برای Enterِ «ذخیرهٔ همه»)
    /// ⚠️ فی به‌تنهایی «پر» نیست — نرخِ اتحادیه خودش در کارتِ خالی می‌نشیند.
    /// </summary>
    public bool HasUnsavedInput => IsEdited
        && new[] { Name, PumpNum, Start, End, Debt, Note }.Any(x => (x ?? "").Trim().Length > 0);

    /// <summary>
    /// کارت یک شیفتِ ذخیره‌شده را نشان می‌داد و کاربر همهٔ کادرهایش را پاک کرد
    /// (فیِ خودکار شمرده نمی‌شود). با عوض شدنِ تیل همین «خالی» به یاد می‌ماند.
    /// </summary>
    public bool ClearedByUser => _loadedId != 0 && IsEdited
        && new[] { Name, PumpNum, Start, End, Debt, Note }.All(x => (x ?? "").Trim().Length == 0);

    /// <summary>همین حالا ذخیره شد — آن‌چه روی کارت است همان شیفتِ ثبت‌شده است.</summary>
    public void MarkSaved(long shiftId) { _loadedPrint = Print(); _loadedId = shiftId; }

    /// <summary>
    /// ‎reapplyUnionRateToPrefix(p)‎ — نرخِ اتحادیهٔ **همین سوخت** در کادرِ فی.
    /// نرخِ پطرول و دیزل دو کلیدِ جدا هستند و هرگز جای هم نمی‌نشینند.
    /// </summary>
    public void ReapplyUnionRate()
    {
        var rate = _owner.UnionRate;
        Price = rate > 0m ? Shamsi.Money(rate) : "";
    }

}

/// <summary>
/// یک سطر از «تاریخچهٔ پایه‌ها» — شروع و ختمِ یک شیفت، با نامِ کارمند، تاریخ،
/// شمارهٔ پایه و روزِ هفته. خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶).
/// </summary>
public sealed class BaseHistoryRowViewModel
{
    public BaseHistoryRowViewModel(ParchaDataService.BaseHistoryRow r, int index)
    {
        Index = index;
        DateShamsi = r.DateShamsi;
        DayName = r.DayName;
        ReportText = "#" + r.ReportNum;
        KindText = r.Kind == ShiftKind.Night ? "🌙 شب" : "☀️ روز";
        Name = r.Name.Length == 0 ? "—" : r.Name;
        PumpText = r.PumpNum == 0 ? "—" : Shamsi.Money(r.PumpNum);
        StartText = Shamsi.Money(r.Start);
        EndText = Shamsi.Money(r.End);
        LitersText = Shamsi.Money(r.End - r.Start);
        Low = r.Low;
        LowText = r.Low ? "🔴 کمتر" : "";
    }

    public int Index { get; }
    public string DateShamsi { get; }
    public string DayName { get; }
    public string ReportText { get; }
    public string KindText { get; }
    public string Name { get; }
    public string PumpText { get; }
    public string StartText { get; }
    public string EndText { get; }
    public string LitersText { get; }

    /// <summary>همان سرخیِ ورق — شروعی که از ختمِ پایهٔ قبلیِ همان شماره کمتر است.</summary>
    public bool Low { get; }
    public string LowText { get; }
    public string StartBrushKey => Low ? "Pump.Danger" : "Pump.Text";
}

/// <summary>یک گزارشِ ۲۴ ساعته در فهرستِ پایینِ صفحه.</summary>
public sealed class ReportCardViewModel
{
    public ReportCardViewModel(ParchaReport r, ParchaService calc,
                               Func<long, ShiftKind, ReportShiftEditor, Task>? save = null)
    {
        Entity = r;
        _shifts = new[]
        {
            new ReportShiftView("☀️ شیفتِ روز", r.DayShift, r.Id, ShiftKind.Day, save),
            new ReportShiftView("🌙 شیفتِ شب", r.NightShift, r.Id, ShiftKind.Night, save),
        };
        Title = $"گزارش #{r.ReportNum} — {r.DateShamsi}";
        var t = calc.Summarize(new[] { r });
        SaleText = Shamsi.Money(t.Sale);
        MoneyText = Shamsi.Money(t.Money);
        DebtText = Shamsi.Money(t.Debt);
        AvailableText = Shamsi.Money(t.Available);
        _profit = Shamsi.Money(t.Profit);
        DayName = r.DayShift?.Name ?? "—";
        NightName = r.NightShift?.Name ?? "—";
    }

    public ParchaReport Entity { get; }
    public string Title { get; }

    /// <summary>روزِ هفته و تاریخ — سرِ کارت در صفحهٔ گزارش‌ها.</summary>
    public string DateLine => Shamsi.ToDate(Entity.DateShamsi) is { } d
        ? Shamsi.DayName(d) + "، " + Entity.DateShamsi : Entity.DateShamsi ?? "—";

    /// <summary>دو شیفتِ همین پارچه — صفحهٔ «گزارشِ یک پارچه»، با «✏️ ویرایش».</summary>
    public IReadOnlyList<ReportShiftView> Shifts => _shifts;
    private readonly ReportShiftView[] _shifts;
    public string SaleText { get; }
    public string MoneyText { get; }
    public string DebtText { get; }
    public string AvailableText { get; }
    private readonly string _profit;
    /// <summary>⛔ پشتِ رمزِ «مفاد/ضرر» (‎ProfitVeil‎) — در هر بار دیده شدن سنجیده می‌شود.</summary>
    public string ProfitText => ProfitVeil.Show(_profit);
    public string DayName { get; }
    public string NightName { get; }
}

/// <summary>
/// یک شیفتِ یک پارچه. دیدنی، و با «✏️ ویرایش» نوشتنی (۱۴۰۵/۰۷/۱۹ — «گزارش‌ها
/// ویرایشی باشند، نه فقط دیدنی»). ⛔ نوشتن فقط از ‎ReportShiftEditor.Save‎ و
/// همان ‎ParchaDataService.EditShiftAsync‎ِ تاریخچه — پارچه، پایهٔ ورق، فروشِ
/// گاوصندوق و حساب‌های همان ورق با هم؛ راهِ دومی ساخته نشد.
/// </summary>
public sealed class ReportShiftView
{
    public ReportShiftView(string title, ShiftData? s, long reportId = 0, ShiftKind kind = ShiftKind.Day,
                           Func<long, ShiftKind, ReportShiftEditor, Task>? save = null)
    {
        Editor = s is null || save is null ? null : new ReportShiftEditor(s, reportId, kind, save);
        Title = title;
        Has = s is not null && (s.Start != 0m || s.End != 0m || !string.IsNullOrWhiteSpace(s.Name));
        var liters = s is null ? 0m : Math.Max(0m, ParchaService.SoldLiters(s.Start, s.End, s.TestLiters));
        Lines = !Has || s is null ? Array.Empty<(string, string)>() : new (string, string)[]
        {
            ("نام کارمند", string.IsNullOrWhiteSpace(s.Name) ? "—" : s.Name!),
            ("شماره پایه", s.PumpNum > 0 ? s.PumpNum.ToString() : "—"),
            ("شروع پایه", Shamsi.Money(s.Start)),
            ("ختم پایه", Shamsi.Money(s.End)),
            ("آزمایشی", s.TestLiters == 0m ? "—" : Shamsi.Money(s.TestLiters)),
            ("لیتر", Shamsi.Money(liters)),
            ("فی لیتر", Shamsi.Money(s.Price)),
            ("فروش", Shamsi.Money(s.Sale)),
            ("جمله قرض", Shamsi.Money(s.Debt)),
            ("پول موجود", Shamsi.Money(s.Available)),
            ("فایده", ProfitVeil.Show(Shamsi.Money(s.Profit))),
            ("یادداشت", string.IsNullOrWhiteSpace(s.Note) ? "—" : s.Note!),
        };
    }

    public string Title { get; }
    public bool Has { get; }
    public bool Empty => !Has;
    public ReportShiftEditor? Editor { get; }
    public bool CanEdit => Has && Editor is not null;
    public IReadOnlyList<(string Label, string Value)> Lines { get; }
    public IEnumerable<ReportLine> Items => Lines.Select(l => new ReportLine(l.Label, l.Value));
}

public sealed record ReportLine(string Label, string Value);

/// <summary>کادرهای ویرایشِ یک شیفت در صفحهٔ گزارش — نوشته همان است که کاربر زده.</summary>
public sealed partial class ReportShiftEditor : ObservableObject
{
    private readonly Func<long, ShiftKind, ReportShiftEditor, Task> _save;
    private readonly ShiftData _s;
    public long ReportId { get; }
    public ShiftKind Kind { get; }

    public ReportShiftEditor(ShiftData s, long reportId, ShiftKind kind, Func<long, ShiftKind, ReportShiftEditor, Task> save)
    {
        _s = s; ReportId = reportId; Kind = kind; _save = save;
        Reset();
    }

    [ObservableProperty] private bool _editing;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _pumpNum = "";
    [ObservableProperty] private string _start = "";
    [ObservableProperty] private string _end = "";
    [ObservableProperty] private string _price = "";
    [ObservableProperty] private string _debt = "";
    [ObservableProperty] private string _error = "";

    public decimal StartValue => Shamsi.Num(Start);
    public decimal EndValue => Shamsi.Num(End);
    public decimal PriceValue => Shamsi.Num(Price);
    public decimal DebtValue => Shamsi.Num(Debt);
    public int PumpValue => (int)Shamsi.Num(PumpNum);

    private static string Raw(decimal v) => v == 0m ? "" : v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Reset()
    {
        Name = _s.Name ?? "";
        PumpNum = _s.PumpNum > 0 ? _s.PumpNum.ToString() : "";
        Start = Raw(_s.Start); End = Raw(_s.End); Price = Raw(_s.Price); Debt = Raw(_s.Debt);
        Error = "";
    }

    [RelayCommand] private void Begin() { Reset(); Editing = true; }
    [RelayCommand] private void Cancel() { Reset(); Editing = false; }

    [RelayCommand]
    private async Task Save()
    {
        if (Shamsi.FirstUnreadable(("شمارهٔ پایه", PumpNum), ("شروع", Start), ("ختم", End), ("فی", Price), ("قرض", Debt)) is { } bad)
        { Error = "⚠️ «" + bad + "» عدد نیست — ذخیره نشد"; return; }
        if (EndValue < StartValue) { Error = "⚠️ ختم پایه نمی‌تواند کمتر از شروع باشد"; return; }
        Busy = true; Error = "";
        try { await _save(ReportId, Kind, this); }
        finally { Busy = false; }
    }
}

/// <summary>گزارش‌های یک ماه — کشویی در صفحهٔ گزارش‌ها.</summary>
public sealed partial class ReportMonthGroup : ObservableObject
{
    public ReportMonthGroup(string title, IReadOnlyList<ReportCardViewModel> items, bool open)
    { Title = title; Items = items; _isOpen = open; }
    public string Title { get; }
    public IReadOnlyList<ReportCardViewModel> Items { get; }
    public string CountText => Shamsi.Money(Items.Count) + " گزارش";
    [ObservableProperty] private bool _isOpen;
}

/// <summary>گزارش‌های یک سال.</summary>
public sealed partial class ReportYearGroup : ObservableObject
{
    public ReportYearGroup(string title, IReadOnlyList<ReportMonthGroup> months, bool open)
    { Title = title; Months = months; _isOpen = open; }
    public string Title { get; }
    public IReadOnlyList<ReportMonthGroup> Months { get; }
    public string CountText => Shamsi.Money(Months.Sum(m => m.Items.Count)) + " گزارش";
    [ObservableProperty] private bool _isOpen;
}

/// <summary>
/// ══ بخشِ پارچه‌ها ═══════════════════════════════════════════════════════════
/// همان صفحهٔ نسخهٔ وب: بالا کارتِ «ثبت پارچه فعلی» با دو کارتِ شیفتِ روز و شب
/// کنارِ هم، و پایین فهرستِ «گزارش‌های ۲۴ ساعته».
///
/// چهار عددِ خودکار (فروش، جملهٔ موجودی، فایده، پولِ موجود) از سرویسی می‌آیند
/// که با ۴۰۰ شیفتِ گرفته‌شده از خودِ نسخهٔ وب آزموده شده.
/// </summary>
public sealed partial class ParchaSectionViewModel : SectionViewModel, ICtrlTabHost
{
    private readonly AppHost _host;
    private ParchaReport? _current;

    public ParchaSectionViewModel(AppHost host) : base("shifts", "shifts", "پارچه‌ها")
    {
        // «📝 یادداشت این بخش» — همتای ‎.sec-note-box‎ی سایت. کلیدش همان
        // کلیدِ نسخهٔ وب است تا نوت‌های واردشده سرِ جای خودشان بنشینند.
        Notes = new SectionNotesViewModel(Id, host.SectionNotes,
            (m, ok) => host.Toast(m, ok ? ToastKind.Ok : ToastKind.Warn));
        _host = host;
        _paDate = Shamsi.Today();
        // درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = "shift";

        Day = new ShiftFormViewModel(ShiftKind.Day, this);
        Night = new ShiftFormViewModel(ShiftKind.Night, this);
    }

    internal ParchaService Calc => _host.Parcha;

    /// <summary>
    /// ‎_forceNewParcha‎ و ‎_forceNewDiesel‎ — دو جفتِ کاملاً جدا. دکمهٔ «پارچهٔ
    /// جدیدِ روز» فقط پرچمِ روزِ **همان سوخت** را بالا می‌برد؛ پس زدنش هرگز
    /// پارچهٔ شب یا پارچهٔ سوختِ دیگر را دست نمی‌زند. خواستهٔ صریحِ صاحب ریپو.
    /// </summary>
    private readonly Dictionary<(FuelType, ShiftKind), bool> _forceNew = new();

    private bool ForceNew(FuelType f, ShiftKind k) =>
        _forceNew.TryGetValue((f, k), out var v) && v;

    private void SetForceNew(FuelType f, ShiftKind k, bool v) => _forceNew[(f, k)] = v;

    /// <summary>
    /// ══ کارتی که خالی شد، خالی می‌ماند (۱۴۰۵/۰۷/۱۸) ════════════════════════
    ///
    /// گزارشِ صاحب ریپو: «پارچه رو به دیزل و بعد دوباره پطرول کنم، اون پارچه که
    /// قبلاً ذخیره شده بود میاد پارچه رو پر نشون میده.» ریشه: ‎LoadCurrentAsync‎
    /// با هر عوض شدنِ تیل آخرین پارچه را در **هر دو** کارت می‌نشاند — حتی کارتی
    /// که پس از ذخیره خالی شده بود (Enter، «پارچهٔ جدید»، ذخیرهٔ دیزل).
    /// ⛔ پس «خالی شد پس از ذخیره» به ازای هر (تیل، شیفت) به یاد می‌ماند و بار
    /// شدنِ دوباره آن کارت را پر نمی‌کند. ذخیرهٔ بعدی همان کارت پاکش می‌کند.
    /// ⚠️ هیچ داده‌ای عوض نمی‌شود — فقط آن‌چه کارت نشان می‌دهد.
    /// </summary>
    private readonly HashSet<(FuelType, ShiftKind)> _blank = new();

    private void MarkBlank(FuelType f, ShiftKind k) => _blank.Add((f, k));
    internal bool IsBlankCard(FuelType f, ShiftKind k) => ForceNew(f, k) || _blank.Contains((f, k));

    /// <summary>‎Ctrl+Tab‎ ⇒ پطرول ⇄ دیزل از **هر** جای بخش، نه فقط وقتی کادری فوکوس دارد (۱۴۰۵/۰۷/۱۸).</summary>
    public bool CtrlTab()
    {
        if (!ShowMain) return false;
        IsDiesel = !IsDiesel;
        return true;
    }

    /// <summary>نرخِ اتحادیهٔ همین سوخت — ‎DB.unionRatePetrol‎ / ‎unionRateDiesel‎.</summary>
    internal decimal UnionRate => _host.Settings.UnionRate(Fuel);

    public ShiftFormViewModel Day { get; }
    public ShiftFormViewModel Night { get; }

    public ObservableCollection<ReportCardViewModel> Reports { get; } = new();

    /// <summary>«🗂️ تاریخچهٔ پایه‌ها» — کشویی، پشتِ همان دکمه‌ای که تا امروز
    /// هیچ فرمانی نداشت.</summary>
    public BulkRows<BaseHistoryRowViewModel> BaseHistory { get; } = new();

    [ObservableProperty] private bool _showBaseHistory;

    public string BaseHistoryToggleText =>
        ShowBaseHistory ? "🗂️ بستنِ تاریخچهٔ پایه‌ها" : "🗂️ تاریخچهٔ پایه‌ها";

    partial void OnShowBaseHistoryChanged(bool v)
    {
        OnPropertyChanged(nameof(BaseHistoryToggleText));
        if (v) _ = ReloadBaseHistoryAsync();
    }

    /// <summary>
    /// ⚠️ جدولِ داخلِ کادرِ کشویی عمداً ‎ExcelGrid‎ است: کادرِ بسته یعنی جدولِ
    /// نامرئی و جدولِ نامرئی ردیف‌هایش را پارک می‌کند — همان قاعده‌ای که
    /// ‎idle‎ قفلش کرده. و تا کاربر بازش نکند، **یک پرس‌وجو هم** زده نمی‌شود.
    /// </summary>
    [RelayCommand]
    private void ToggleBaseHistory() => ShowBaseHistory = !ShowBaseHistory;

    private async Task ReloadBaseHistoryAsync()
    {
        var list = await _host.ParchaData.BaseHistoryAsync(Fuel);
        using (BaseHistory.Batch())
        {
            BaseHistory.Clear();
            var i = 1;
            foreach (var r in list) BaseHistory.Add(new BaseHistoryRowViewModel(r, i++));
        }
    }

    [ObservableProperty] private bool _isDiesel;
    [ObservableProperty] private string _paDate;
    [ObservableProperty] private string _reportNumText = "—";
    [ObservableProperty] private string _dateFilter = "";

    public FuelType Fuel => IsDiesel ? FuelType.Diesel : FuelType.Petrol;
    public string FuelLabel => IsDiesel ? "دیزل" : "پطرول";
    public string CardTitle => "📝 ثبت پارچه فعلی (" + FuelLabel + ")";
    public string FuelToggleText => IsDiesel ? "⛽ رفتن به پطرول" : "🟤 دیزل";

    /// <summary>فیِ خریدِ همین سوخت — پایهٔ پر شدنِ خودکارِ «فایدهٔ فی‌لیتر».</summary>
    public decimal BuyPerLiter => _host.Settings.GetDecimal(
        IsDiesel ? SettingsService.BuyPerLiterDiesel : SettingsService.BuyPerLiterPetrol);

    /// <summary>فیِ خریدِ هر دو تیل را از خریدِ «در حالِ کشیدن» تازه می‌کند.</summary>
    private async Task RefreshBuyAsync()
    {
        try
        {
            await _host.StorageData.RefreshBuyPerLiterAsync(FuelType.Petrol);
            await _host.StorageData.RefreshBuyPerLiterAsync(FuelType.Diesel);
            OnPropertyChanged(nameof(BuyPerLiter));
        }
        catch (Exception ex) { Services.CrashGuard.Write("فیِ خریدِ در حالِ کشیدن", ex, report: false); }
    }

    partial void OnIsDieselChanged(bool v)
    {
        OnPropertyChanged(nameof(FuelLabel));
        OnPropertyChanged(nameof(CardTitle));
        OnPropertyChanged(nameof(FuelToggleText));
        OnPropertyChanged(nameof(Day));
        OnPropertyChanged(nameof(Night));
        OnPropertyChanged(nameof(UnionRate));
        Day.Recalc(); Night.Recalc();
        OnPropertyChanged(nameof(BaseHistoryToggleText));
        //  ⛔ کارتی که کاربر خودش خالی کرد، با برگشتن به همین تیل خالی می‌ماند
        //  (۱۴۰۵/۰۷/۲۰) — همان قاعدهٔ ‎_blank‎ برای «خالی شد پس از ذخیره».
        var left = v ? FuelType.Petrol : FuelType.Diesel;
        if (Day.ClearedByUser) MarkBlank(left, ShiftKind.Day);
        if (Night.ClearedByUser) MarkBlank(left, ShiftKind.Night);
        _ = Services.CrashGuard.RunAsync("خواندنِ پارچه‌ها", LoadAsync);
    }

    partial void OnDateFilterChanged(string v)
    {
        _pageAnchor = null;
        if (ReportsOpen) LogTask = CrashGuard.RunAsync("خواندنِ گزارش‌ها", () => ReadCardsAsync(null, false));
    }

    /// <summary>
    /// کارِ فعال‌سازی فقط خواندنِ همین دفتر است — با ترمزِ ‎Version‎ (۱۴۰۵/۰۷/۱۷).
    /// </summary>
    public override bool ActivationOnlyReadsDb => !_resumeLog;

    /// <summary>
    /// برگشتن به پارچه‌ها ⇒ پارچهٔ جاری دوباره خوانده می‌شود، تا ویرایشی که در
    /// ورق یا تاریخچه شد این‌جا هم دیده شود. ⛔ کارتی که کاربر در آن چیزی نوشته
    /// و هنوز ذخیره نکرده دست نمی‌خورد.
    /// </summary>
    public override async Task OnActivatedAsync()
    {
        Services.Hints.DidYouKnow("parcha");                 // شورا، ث۲ — فقط بارِ اول
        //  فیِ خرید = همان خریدی که الان از مخزن کشیده می‌شود، هر تیل جدا (۱۴۰۵/۰۷/۲۲)
        await RefreshBuyAsync();
        //  ⛔ فقط کارتی که همین حالا یک شیفتِ ذخیره‌شده را نشان می‌دهد و کاربر در
        //  آن چیزی ننوشته، با نسخهٔ تازهٔ **همان** شیفت پر می‌شود. کارتِ خالی
        //  («پارچهٔ جدید»، دیزلِ پس از ذخیره) و کارتِ تایپ‌شده دست نمی‌خورند.
        if (_current is not null && (Day.LoadedId != 0 || Night.LoadedId != 0))
        {
            var fresh = await _host.ParchaData.LoadReportAsync(_current.Id);
            if (fresh is not null)
            {
                Refresh(Day, fresh.DayShift);
                Refresh(Night, fresh.NightShift);
                if (Day.LoadedId == fresh.DayShiftId) _current.DayShift = fresh.DayShift;
                if (Night.LoadedId == fresh.NightShiftId) _current.NightShift = fresh.NightShift;
            }
        }
        await ReloadLogAsync();
        //  پارچه‌ای در تاریخچه یا ورق حذف/ویرایش شد ⇒ هشدارِ کارت‌ها با دفترِ امروز
        RecheckBothCards();

        static void Refresh(ShiftFormViewModel f, ShiftData? s)
        {
            if (s is null || f.LoadedId == 0 || f.LoadedId != s.Id || f.IsEdited) return;
            f.Load(s);
        }
    }

    // CurrentAsync already includes both saved shifts. Refresh the prices
    // before binding those shifts and avoid reading the same report and log
    // again on first navigation. Returning to the page still uses the guarded
    // activation path above, including its protection for unfinished edits.
    public override bool ActivationRepeatsLoad => IsActive;

    protected override async Task LoadAsync()
    {
        if (IsActive)
        {
            Services.Hints.DidYouKnow("parcha");
            await RefreshBuyAsync();
        }
        await LoadCurrentAsync();
        await ReloadLogAsync();
        if (ShowBaseHistory) await ReloadBaseHistoryAsync();
        if (IsActive) RecheckBothCards();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  ══ «این پایه کمتر است» ══════════════════════════════════════════════
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// بزرگ‌ترین ختمِ پایهٔ ثبت‌شده، به ازای هر شمارهٔ پایه — و ‎0‎ برای
    /// «هر شماره‌ای».
    ///
    /// ⚠️ در حافظه کَش می‌شود و فقط با ذخیره یا عوض شدنِ سوخت دوباره خوانده
    /// می‌شود: این سنجه با **هر حرفِ تایپ** صدا زده می‌شود و یک پرس‌وجو به
    /// ازای هر کلید یعنی همان کندی‌ای که قاعدهٔ سرعتِ این ریپو قدغنش کرده.
    /// </summary>
    private readonly Dictionary<(FuelType Fuel, int Num, int DateKey, long Report, bool Night, long Self), decimal?> _lastBase = new();

    /// <summary>
    /// جای این کارت در زنجیرهٔ زمان — شرحش بالای ‎ParchaDataService.PrevEndAsync‎.
    /// کارتی که شیفتِ ذخیره‌شده‌ای از ‎_current‎ را نشان می‌دهد همان‌جای خودش است؛
    /// کارتِ تازه پس از همهٔ پارچه‌های همان تاریخ.
    /// </summary>
    private (FuelType, int, int, long, bool, long) ChainKey(ShiftFormViewModel form)
    {
        var num = (int)Shamsi.Num(form.PumpNum);
        var sid = form.LoadedId;
        var mine = sid != 0 && _current is { } c
                   && (form.IsNight ? c.NightShift?.Id == sid || c.NightShiftId == sid
                                    : c.DayShift?.Id == sid || c.DayShiftId == sid);
        var dk = mine ? _current!.DateKey : Shamsi.Key(PaDate);
        if (dk <= 0) dk = int.MaxValue;
        return (Fuel, num, dk, mine ? _current!.Id : long.MaxValue, form.IsNight, sid);
    }

    /// <summary>
    /// ⛔ <b>کَش به شمارهٔ دفتر بسته است</b> (۱۴۰۵/۰۷/۱۹). گزارشِ صاحب ریپو: «شروعِ
    /// پایه را اشتباه زدم و از گزارش‌ها پاک کردم؛ حالا عددِ درست را قبول نمی‌کند و
    /// سرِ خود صد هزار را می‌آورد.» کَش فقط با ذخیرهٔ همین صفحه پاک می‌شد، پس
    /// پارچهٔ حذف‌شده (از فهرستِ گزارش‌ها، تاریخچه، ‎Ctrl+Z‎ یا ویرایش در ورق) تا
    /// بستنِ برنامه «پایهٔ قبلی» می‌ماند. حالا هر نوشتنی در دفتر کَش را می‌برد —
    /// یک پرس‌وجو به ازای هر تغییرِ دفتر، نه به ازای هر حرف.
    /// </summary>
    private long _lastBaseVer = -1;

    private void DropStaleLastBase()
    {
        var ver = PumpYaqobi.Services.Data.DataVersion.Current;
        if (ver == _lastBaseVer) return;
        _lastBase.Clear();
        _lastBaseVer = ver;
    }

    /// <summary>
    /// دفتر عوض شد (حذف، برگشت…) ⇒ هشدارِ <b>نشان‌داده‌شده</b> همین حالا از نو.
    /// ⚠️ فقط کارتی که همین حالا هشدار دارد: کارتی که از پارچهٔ ذخیره‌شده پر شده
    /// نباید با ختمِ خودش سنجیده شود و هشدارِ تازه‌ای بگیرد.
    /// </summary>
    private void RecheckBothCards()
    {
        DropStaleLastBase();
        foreach (var f in new[] { Day, Night })
            if (f.LowBaseText.Length > 0 && f.StartValue > 0m) CheckLowBase(f);
    }

    /// <summary>«ختمِ قبلی» برای کادرِ شروعِ این کارت — همان مرجعِ هشدار، از کَش یا یک پرسش.</summary>
    internal void RefreshPrevEnd(ShiftFormViewModel form)
    {
        if (DayEndFor(form) is decimal typed) { form.PrevEnd = typed; return; }
        DropStaleLastBase();
        var key = ChainKey(form);
        if (_lastBase.TryGetValue(key, out var prev)) { form.PrevEnd = prev ?? 0m; return; }
        _ = FillPrevEndAsync(key, form);
    }

    private async Task FillPrevEndAsync((FuelType Fuel, int Num, int DateKey, long Report, bool Night, long Self) key,
                                        ShiftFormViewModel form)
    {
        try
        {
            var ver = PumpYaqobi.Services.Data.DataVersion.Current;
            var v = await _host.ParchaData.PrevEndAsync(key.Fuel, key.Num, key.DateKey, key.Report, key.Night, key.Self);
            if (ver == PumpYaqobi.Services.Data.DataVersion.Current && ver == _lastBaseVer) _lastBase[key] = v;
            if (key.Fuel == Fuel && ChainKey(form) == key && DayEndFor(form) is null) form.PrevEnd = v ?? 0m;
        }
        catch { /* پیشنهاد رفاه است، نه اصل */ }
    }

    /// <summary>تاریخ یا پارچه عوض شد ⇒ پیشنهاد و هشدارِ هر دو کارت از نو، با همان تاریخِ تازه.</summary>
    private void RecheckForDate()
    {
        DropStaleLastBase();
        foreach (var f in new[] { Day, Night })
        {
            if (f.StartValue > 0m && !f.Saved) CheckLowBase(f);
            else RefreshPrevEnd(f);
        }
    }

    internal void CheckLowBase(ShiftFormViewModel form)
    {
        DropStaleLastBase();
        RefreshPrevEnd(form);
        var num = (int)Shamsi.Num(form.PumpNum);
        var start = form.StartValue;
        if (start <= 0m) { form.LowBase = false; form.LowBaseText = ""; return; }

        // ⛔ ختمِ روزِ همین کارت (حتی ذخیره‌نشده) جلوتر از دیسک است
        if (DayEndFor(form) is decimal typed) { Apply(form, start, typed, num); return; }

        var key = ChainKey(form);
        if (!_lastBase.TryGetValue(key, out var prev))
        {
            // هنوز نمی‌دانیم — می‌پرسیم و همان لحظه دوباره می‌سنجیم
            _ = FillLastBaseAsync(key, form);
            return;
        }

        Apply(form, start, prev ?? 0m, num);
    }

    /// <summary>
    /// ══ روز و شب یک‌جا — «ختم توی روز نوشته شده، فقط ذخیره نشده» ══════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۸): شروع و ختمِ روز را نوشت و خواست شب را هم
    /// همان‌جا بنویسد و یک‌جا ذخیره کند، ولی هشدارِ «کمتر از پایهٔ قبلی» آمد —
    /// چون شروعِ شب با آخرین ختمِ <b>روی دیسک</b> سنجیده می‌شد، نه با ختمی که
    /// همین حالا در کارتِ روز است.
    ///
    /// پس برای کارتِ <b>شب</b>: اگر کارتِ روز ختمی دارد و شمارهٔ پایه‌اش همان
    /// است (هر دو خالی هم «همان» است)، مرجع همان ختمِ تایپ‌شده است. سه حالِ
    /// <see cref="Apply"/> دست نخورد؛ فقط «قبلی» درست‌تر شد.
    /// ⚠️ روز هیچ‌وقت با شب سنجیده نمی‌شود — شب بعد از روز است، نه پیش از آن.
    /// </summary>
    private decimal? DayEndFor(ShiftFormViewModel form)
    {
        if (!form.IsNight) return null;
        var end = Day.EndValue;
        if (end <= 0m) return null;
        if ((int)Shamsi.Num(Day.PumpNum) != (int)Shamsi.Num(form.PumpNum)) return null;
        return end;
    }

    /// <summary>ختم یا شمارهٔ پایهٔ روز عوض شد ⇒ هشدارِ شب همان لحظه از نو.</summary>
    internal void RecheckSibling(ShiftFormViewModel changed)
    {
        if (!changed.IsDay || Night.StartValue <= 0m) return;
        CheckLowBase(Night);
    }

    /// <summary>
    /// ══ زنجیرهٔ پایه: «ختمِ این، شروعِ بعدی» ══════════════════════════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «یکی رو رسوندم ۱۰۰۰۰۰ و ختمِ این
    /// باشه؛ شروعِ اون پارچهٔ جدید باید ۱۰۰۰۰۰ باشه، و اگه مثلاً ۱۰۰۰۰۱ بود
    /// بگه این مقدار از اون یکی بیشتر زده شده و بررسی باید بشه… و من چندین
    /// پایه دارم و می‌خوام با پایه‌ها در ارتباط باشن.»
    ///
    /// پس سه حال، و هر سه <b>به ازای همان شمارهٔ پایه</b>:
    /// <list type="bullet">
    ///   <item>‎start &lt; prev‎ ⇒ «کمتر است»</item>
    ///   <item>‎start &gt; prev‎ ⇒ «بیشتر زده شده»</item>
    ///   <item>‎start == prev‎ ⇒ زنجیره سالم است، هیچ نشانه‌ای</item>
    /// </list>
    ///
    /// ⚠️ <b>روز و شبِ یک پایه یک زنجیره‌اند</b>، نه دو تا: شمارندهٔ پایه یکی
    /// است و شیفتِ شب از همان‌جایی شروع می‌شود که روز تمام کرده. پایهٔ دوم
    /// زنجیرهٔ خودش را دارد و هیچ‌وقت با پایهٔ اول سنجیده نمی‌شود — همان
    /// قاعده‌ای که <c>LastBaseAsync</c> و <c>BaseHistoryAsync</c> از قبل
    /// داشتند (کلید <c>PumpNum</c>).
    ///
    /// ⛔ <b>هیچ‌کدام مانع نیست.</b> شمارندهٔ پایه واقعاً عوض می‌شود (تعویضِ
    /// پایه، صفر شدنِ شمارنده)، پس قفل کردنِ کاربر روی دادهٔ درست بدتر از یک
    /// هشدار است.
    ///
    /// ⛔ <b>دقیق، بی هیچ تلورانس</b> (۱۴۰۵/۰۷/۱۹، خواستهٔ صریحِ صاحب ریپو):
    /// «۸۰۰۰۰۰ ⇒ ۸۰۰۰۰۰ ✅ · ۸۰۰۰۰۱ ❌ · ۷۹۹۹۹۹ ❌ · ۸۰۰۰۰ ❌ — هیچ محدوده،
    /// گردکردن یا اختلافِ مجاز نباشد.» پس هر اختلافی، در هر دو سو، هشدار است و
    /// مقایسه روی عددِ کامل است (کاما و رقمِ فارسی را ‎Shamsi.Num‎ از قبل
    /// می‌خواند). کلیدِ پیشینِ «⛓️ برسیِ زنجیره» و قیدِ «بیشتر فقط با شمارهٔ
    /// پایه» برداشته شدند: مرجع حالا ختمِ <b>همان</b> پایه به ترتیبِ زمان است
    /// (‎PrevEndAsync‎؛ بی‌شماره فقط با بی‌شماره)، نه بزرگ‌ترین ختمِ همه.
    /// </summary>
    private void Apply(ShiftFormViewModel form, decimal start, decimal prev, int num)
    {
        void None() { form.LowBase = false; form.LowBaseText = ""; }

        //  زنجیره‌ای نیست (نخستین پارچهٔ این پایه) ⇒ با چیزی سنجیده نمی‌شود
        if (prev <= 0m) { None(); return; }

        //  ⛔ برابریِ <b>کاملِ</b> عدد — هیچ محدوده، تلورانس یا گردکردنی
        if (start == prev) { None(); return; }

        var pump = num > 0 ? "پایهٔ " + Shamsi.Money(num) : "پایه";
        form.LowBaseText = start < prev
            ? "⚠️ ختمِ " + pump + " " + Shamsi.Money(prev) + " بود؛ این شروع "
              + Shamsi.Money(prev - start) + " لیتر کمتر است — ثبت می‌شود، ولی در ورق سرخ می‌ماند."
            : "⚠️ ختمِ " + pump + " " + Shamsi.Money(prev) + " بود؛ این شروع "
              + Shamsi.Money(start - prev) + " لیتر بیشتر زده شده — بررسی شود. ثبت می‌شود.";
        form.LowBase = !form.LowBaseAcked;
    }

    private async Task FillLastBaseAsync((FuelType Fuel, int Num, int DateKey, long Report, bool Night, long Self) key,
                                         ShiftFormViewModel form)
    {
        try
        {
            var ver = PumpYaqobi.Services.Data.DataVersion.Current;
            var v = await _host.ParchaData.PrevEndAsync(key.Fuel, key.Num, key.DateKey, key.Report, key.Night, key.Self);
            //  ⚠️ دفتر وسطِ پرسش عوض شد ⇒ این جوابِ کهنه در کَش نمی‌نشیند
            if (ver == PumpYaqobi.Services.Data.DataVersion.Current && ver == _lastBaseVer)
                _lastBase[key] = v;
            //  ⚠️ فقط اگر کارت هنوز همان‌جاست (تاریخ/پایه وسطِ پرسش عوض نشده)
            if (key.Fuel == Fuel && form.StartValue > 0m && ChainKey(form) == key)
                Apply(form, form.StartValue, DayEndFor(form) ?? v ?? 0m, key.Num);
        }
        catch { /* هشدار رفاه است، نه اصل — نبودش صفحه را نمی‌شکند */ }
    }

    /// <summary>
    /// ‎getCurrentReport(fuel)‎ — **آخرین** پارچهٔ همان سوخت، نه پارچهٔ تاریخِ
    /// نوشته‌شده. نسخهٔ وب هم همین را می‌کند؛ تاریخِ کادر تازه هنگامِ ذخیره
    /// سنجیده می‌شود و اگر فرق داشت، پارچهٔ تازه باز می‌شود.
    /// </summary>
    private async Task LoadCurrentAsync()
    {
        _current = await _host.ParchaData.CurrentAsync(Fuel);
        ReportNumText = _current is null ? "—" : _current.ReportNum.ToString();
        LoadCard(Day, ShiftKind.Day, _current?.DayShift);
        LoadCard(Night, ShiftKind.Night, _current?.NightShift);
        RecheckForDate();
    }

    private void LoadCard(ShiftFormViewModel form, ShiftKind kind, ShiftData? s)
    {
        if (IsBlankCard(Fuel, kind) || !SameDayAsBox(_current)) form.Clear();
        else form.Load(s);
    }

    /// <summary>
    /// ══ پارچهٔ روزِ دیگر در کارت نمی‌نشیند (۱۴۰۵/۰۷/۲۰) ═════════════════════
    ///
    /// گزارشِ صاحب ریپو: «وقتی نوع رو عوض کنی پارچهٔ روزِ قبل رو خودکار میاره
    /// داخل؛ پاک هم کنی، نوع رو عوض و دوباره برگردونی همونه.» ریشه: ‎CurrentAsync‎
    /// <b>آخرین</b> پارچهٔ همان تیل است، هر تاریخی که داشته باشد، و ‎LoadCurrentAsync‎
    /// (سرِ باز شدن و با <b>هر</b> عوض شدنِ تیل) آن را در کارت می‌نشاند — در حالی
    /// که کادرِ تاریخ امروز را می‌گوید. ذخیرهٔ آن کارت هم پارچهٔ <b>تازه‌ای</b> با
    /// عددهای دیروز می‌ساخت (تاریخ فرق دارد).
    /// ⛔ پس کارت فقط پارچه‌ای را نشان می‌دهد که تاریخش همان کادرِ تاریخ است.
    /// هیچ داده‌ای عوض نمی‌شود؛ پارچهٔ دیروز در گزارش‌ها و ورق سرِ جایش است.
    /// </summary>
    private bool SameDayAsBox(ParchaReport? r)
    {
        if (r is null) return true;            //  هیچ پارچه‌ای نیست ⇒ ‎Load(null)‎ همان خالی است
        var k = Shamsi.Key((r.DateShamsi ?? "").Trim());
        return k > 0 && k == Shamsi.Key((PaDate ?? "").Trim());
    }

    /// <summary>
    /// ══ «📑 گزارش‌های ۲۴ ساعته» — صفحهٔ جدا (۱۴۰۵/۰۷/۱۳) ═══════════════════
    ///
    /// خواستهٔ صاحب ریپو: «فهرستِ گزارش‌ها زیرِ پارچه‌هاست؛ یک کادر بگذار که
    /// صفحهٔ جدا باز کند و همهٔ گزارش‌ها را ماه‌به‌ماه و سال‌به‌سال نشان بدهد،
    /// با برگشت؛ و روی هر گزارش زدم گزارشِ همان پارچه بیاید — فقط‌خواندنی.»
    ///
    /// ⛔ زیرِ پارچه‌ها فقط یک ‎COUNT‎ خوانده می‌شود. پیش از این هر بار که بخش
    /// باز می‌شد **همهٔ** پارچه‌ها با هر دو شیفت خوانده و کارت می‌شدند — همان
    /// «همهٔ ردیف‌ها را بخوان». فهرست فقط با باز شدنِ صفحه می‌آید.
    /// ⛔ این صفحه هیچ چیزی نمی‌نویسد (جز «✕»ی همیشگی، که حالا می‌پرسد).
    /// </summary>
    [ObservableProperty] private bool _reportsOpen;
    [ObservableProperty] private ReportCardViewModel? _openReport;
    [ObservableProperty] private string _reportsCountText = "";

    public ObservableCollection<ReportYearGroup> ReportYears { get; } = new();
    public bool ShowReportList => ReportsOpen && OpenReport is null;
    public bool ShowReportDetail => ReportsOpen && OpenReport is not null;
    public bool ShowMain => !ReportsOpen;
    public ParchaSectionViewModel? ReportsPage => ReportsOpen ? this : null;
    public bool NoReports => ReportsOpen && !ReadingReports && ReportYears.Count == 0;
    public Task LogTask { get; private set; } = Task.CompletedTask;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NoReports))] private bool _readingReports;
    public bool HasReportPages => HasOlderReports || HasNewerReports;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasReportPages))] private bool _hasOlderReports;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasReportPages))] private bool _hasNewerReports;

    partial void OnReportsOpenChanged(bool v)
    {
        OnPropertyChanged(nameof(ReportsPage));
        foreach (var n in new[] { nameof(ShowReportList), nameof(ShowReportDetail), nameof(ShowMain), nameof(NoReports) })
            OnPropertyChanged(n);
        _pageAnchor = null;
        if (v) LogTask = CrashGuard.RunAsync("خواندنِ گزارش‌ها", () => ReadCardsAsync(null, false));
        else
        {
            _pageRead?.Cancel();
            OpenReport = null;
            ReportYears.Clear();
            Reports.Clear();
            HasNewerReports = HasOlderReports = false;
        }
    }

    partial void OnOpenReportChanged(ReportCardViewModel? v)
    {
        OnPropertyChanged(nameof(ShowReportList));
        OnPropertyChanged(nameof(ShowReportDetail));
    }

    [RelayCommand] private void OpenReports() => ReportsOpen = true;

    /// <summary>«‹ برگشت» — از گزارشِ یک پارچه به فهرست، از فهرست به پارچه‌ها.</summary>
    [RelayCommand]
    private void ReportsBack()
    {
        if (OpenReport is not null) { OpenReport = null; return; }
        ReportsOpen = false;
    }

    [RelayCommand] private void ShowReport(ReportCardViewModel? card) => OpenReport = card;

    /// <summary>
    /// «✏️ ویرایش»ِ صفحهٔ گزارش — همان ‎EditShiftAsync‎ِ تاریخچه، بعد حساب‌های ورق‌هایی
    /// که این شیفت در آن‌ها پایه دارد، بعد همین صفحه با دادهٔ تازه. نشد ⇒ کادرها می‌مانند
    /// و دلیل همان‌جا گفته می‌شود؛ هیچ چیزی نیمه‌کاره نوشته نمی‌شود.
    /// </summary>
    internal async Task SaveReportShiftAsync(long reportId, ShiftKind kind, ReportShiftEditor ed)
    {
        var res = await _host.ParchaData.EditShiftAsync(reportId, kind, ed.Name, ed.PumpValue,
                                                        ed.StartValue, ed.EndValue, ed.PriceValue, ed.DebtValue);
        if (!res.Ok) { ed.Error = "⚠️ " + (res.Error ?? "ذخیره نشد"); return; }
        foreach (var id in res.WaraqIds)
        {
            try { await _host.WaraqPosting.SyncAsync(id); }
            catch { /* ورق ذخیره شد؛ حساب‌ها با ذخیرهٔ بعدیِ همان ورق درست می‌شوند */ }
        }
        ed.Editing = false;
        _host.Toast("✅ گزارش ویرایش شد — ورق و گاوصندوق هم به‌روز شدند", ToastKind.Ok);
        _lastBase.Clear();
        await ReloadLogAsync();
        //  کارتِ بالای صفحه همان پارچه است؟ دادهٔ تازه‌اش بنشیند (اگر دست‌نخورده است)
        if (_current?.Id == reportId && !Day.IsEdited && !Night.IsEdited) await LoadCurrentAsync();
    }

    private CancellationTokenSource? _countRead, _pageRead;
    private LedgerCursor? _pageAnchor;
    private bool _newerPage, _resumeLog;
    private FuelType? _pageFuel;

    public override void OnDeactivated()
    {
        _resumeLog |= _countRead != null || _pageRead != null;
        _pageRead?.Cancel();
        _countRead?.Cancel();
        base.OnDeactivated();
    }

    private bool LargeLedger => new System.IO.FileInfo(_host.DbPath).Length >= 64L * 1024 * 1024;

    private async Task ReloadLogAsync()
    {
        _resumeLog = false;
        _countRead?.Cancel();
        if (LargeLedger)
        {
            ReportsCountText = "…";
            _ = CrashGuard.RunAsync("خواندنِ گزارش‌ها", CountReportsAsync);
        }
        else await CountReportsAsync();
        if (!ReportsOpen) return;
        if (_pageFuel != Fuel) _pageAnchor = null;
        await (LogTask = ReadCardsAsync(_pageAnchor, _pageAnchor != null && _newerPage));
    }

    private async Task CountReportsAsync()
    {
        var (data, fuel, path) = (_host.ParchaData, Fuel, _host.DbPath);
        using var read = _countRead = new CancellationTokenSource();
        try
        {
            var count = LargeLedger
                ? await Task.Run(() => data.CountAsync(fuel, read.Token), read.Token)
                : await data.CountAsync(fuel, read.Token);
            if (!read.IsCancellationRequested && fuel == Fuel && path == _host.DbPath)
                ReportsCountText = count == 0 ? "هنوز گزارشی نیست" : Shamsi.Money(count) + " گزارش — " + FuelLabel;
        }
        catch (Exception) when (read.IsCancellationRequested) { }
        finally { if (_countRead == read) _countRead = null; }
    }

    [RelayCommand] private Task OlderReportsAsync() => MoveReportsAsync(false);
    [RelayCommand] private Task NewerReportsAsync() => MoveReportsAsync(true);

    private Task MoveReportsAsync(bool newer)
    {
        if (ReadingReports || !ShowReportList || Reports.Count == 0 ||
            !(newer ? HasNewerReports : HasOlderReports)) return Task.CompletedTask;
        var r = Reports[newer ? 0 : Reports.Count - 1].Entity;
        return LogTask = CrashGuard.RunAsync("خواندنِ گزارش‌ها",
            () => ReadCardsAsync(new LedgerCursor(r.DateKey, r.Id), newer));
    }

    private async Task ReadCardsAsync(LedgerCursor? anchor, bool newer)
    {
        if (!ReportsOpen) return;
        var (data, fuel, path, f) = (_host.ParchaData, Fuel, _host.DbPath, DateFilter.Trim());
        _pageRead?.Cancel();
        using var read = _pageRead = new CancellationTokenSource();
        ReadingReports = true;
        try
        {
            List<ParchaReport> list;
            bool more = false;
            if (LargeLedger)
            {
                (list, more) = await Task.Run(() => data.ReadLogPage(fuel, f, anchor, newer, read.Token), read.Token);
                // A deletion can remove the last row of the current page.
                if (list.Count == 0 && anchor != null)
                {
                    anchor = null;
                    newer = false;
                    (list, more) = await Task.Run(() => data.ReadLogPage(fuel, f, null, false, read.Token), read.Token);
                }
            }
            else
            {
                list = await data.ListAsync(fuel, null, read.Token);
                anchor = null;
            }
            if (read.IsCancellationRequested || !ReportsOpen || fuel != Fuel || path != _host.DbPath) return;
            _pageFuel = fuel;
            _pageAnchor = anchor;
            _newerPage = newer;
            HasNewerReports = newer ? more : anchor.HasValue;
            HasOlderReports = newer ? anchor.HasValue : more;
            ApplyCards(list, f);
        }
        catch (Exception) when (read.IsCancellationRequested) { }
        finally
        {
            if (_pageRead == read) { _pageRead = null; ReadingReports = false; }
        }
    }

    private void ApplyCards(List<ParchaReport> list, string f)
    {
        Reports.Clear();
        foreach (var r in list.OrderByDescending(r => r.DateKey).ThenByDescending(r => r.Id))
            if (f.Length == 0 || (r.DateShamsi ?? "").Contains(f))
                Reports.Add(new ReportCardViewModel(r, Calc, SaveReportShiftAsync));

        ReportYears.Clear();
        var years = Reports.GroupBy(c => c.Entity.DateKey > 0 ? c.Entity.DateKey / 10000 : 0).ToList();
        for (var yi = 0; yi < years.Count; yi++)
        {
            var y = years[yi];
            var months = y.GroupBy(c => c.Entity.DateKey / 100 % 100).ToList();
            var mg = months.Select((m, mi) => new ReportMonthGroup(
                (Shamsi.MonthName(m.Key) is { Length: > 0 } n ? n : "بی‌تاریخ") + (y.Key > 0 ? " " + y.Key : ""),
                m.ToList(), open: yi == 0 && mi == 0)).ToList();
            ReportYears.Add(new ReportYearGroup(y.Key > 0 ? "سالِ " + y.Key : "بی‌تاریخ", mg, open: yi == 0));
        }
        OnPropertyChanged(nameof(NoReports));
        if (OpenReport is not null)
            OpenReport = Reports.FirstOrDefault(c => c.Entity.Id == OpenReport.Entity.Id);
    }

    /// <summary>
    /// دکمهٔ «ذخیره شیفت …». کلِ منطقِ ‎saveShift‎ در
    /// <see cref="ParchaDataService.SaveShiftFlowAsync"/> است — همان‌جا که
    /// آزمونِ برابری با نسخهٔ وب آن را می‌سنجد. این‌جا فقط کادرها خوانده و
    /// نتیجه نشان داده می‌شود.
    /// </summary>
    internal async Task<bool> SaveShiftAsync(ShiftFormViewModel form)
    {
        if (form.BadNumber() is { } bad)
        {
            _host.Toast("«" + bad + "» عدد نیست — پارچه ذخیره نشد.", ToastKind.Warn);
            return false;
        }
        var fuel = Fuel;
        var kind = form.Kind;

        // ══ «ده پارچه با همان تاریخ باید هر ده تا در همان ورق بیایند» ══════
        //
        // گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۰۶). ورق از روزِ اول همین کار را می‌کرد —
        // هر پارچه با ‎srcKey‎ِ خودش یک ردیفِ جدا در **همان** ورقِ آن تاریخ —
        // ولی فقط وقتی پارچهٔ تازه‌ای ساخته می‌شد. بی دکمهٔ «پارچهٔ جدید»،
        // ذخیرهٔ دوم همان پارچه را **بازنویسی** می‌کرد و ردیفِ اول از ورق
        // می‌رفت: کاربر ده تا پر می‌کرد و یکی می‌دید.
        //
        // ⛔ و درست هم همین بود: «ذخیره»ی دوباره یعنی **ویرایشِ** همان پارچه،
        // نه پارچهٔ تازه. فرقشان یک چیز است: کارمند و شمارهٔ پایه. اگر عوض
        // شده باشد، این یک پارچهٔ **دیگر** است.
        //
        // ⚠️ این تصمیم عمداً این‌جاست، نه در ‎SaveShiftFlowAsync‎: آن تابع
        // قرارش با نسخهٔ وب است و ‎ShiftParityTests‎ شمارِ پارچه‌هایش را
        // مو‌به‌مو می‌سنجد. این‌جا لایهٔ رابط است — همان جایی که دکمهٔ
        // «پارچهٔ جدید» هم پرچمش را می‌گذارد.
        var force = ForceNew(fuel, kind);
        var autoNew = false;
        if (!force && _current is not null
            && (_current.DateShamsi ?? "").Trim() == (PaDate ?? "").Trim())
        {
            var prev = kind == ShiftKind.Day ? _current.DayShift : _current.NightShift;
            if (prev is not null
                && (((prev.Name ?? "").Trim() != (form.Name ?? "").Trim())
                    || prev.PumpNum != (int)Shamsi.Num(form.PumpNum)))
            { force = true; autoNew = true; }
        }

        var res = await _host.ParchaData.SaveShiftFlowAsync(new ShiftSaveRequest(
            Fuel: fuel,
            Kind: kind,
            DateShamsi: PaDate,
            Name: form.Name,
            PumpNum: (int)Shamsi.Num(form.PumpNum),
            Start: form.StartValue,
            End: form.EndValue,
            Price: form.PriceValue,
            Debt: form.DebtValue,
            BoxProfitPer: form.ProfitPerValue,
            AvailMan: 0m,
            Note: form.Note,
            BuyPerLiter: BuyPerLiter,
            ForceNew: force,
            LowBase: form.LowBaseUnacked,
            TestLiters: form.TestValue,
            LoadedDieselShiftId: fuel == FuelType.Diesel ? form.LoadedId : null));

        if (!res.Ok) { _host.Toast(res.Error ?? "", ToastKind.Error); return false; }
        //  فروشِ تازه شاید خریدِ کشیده‌شده را جلو برد ⇒ فیِ خریدِ پارچهٔ بعدی
        await RefreshBuyAsync();

        SetForceNew(fuel, kind, false);
        _blank.Remove((fuel, kind));
        _current = res.Report;
        if (res.Report is not null) ReportNumText = res.Report.ReportNum.ToString();

        form.Saved = true;
        //  آن‌چه روی کارت است همان است که ثبت شد (برای تازه شدن با برگشت به بخش)
        if (res.Shift is not null) form.MarkSaved(res.Shift.Id);
        _host.Toast(fuel == FuelType.Diesel
                        ? "✅ پارچه دیزل ذخیره شد"
                        : "✅ شیفت " + (form.IsDay ? "روز" : "شب") + " ذخیره شد",
                    ToastKind.Ok);

        if (autoNew)
            _host.Toast("🆕 کارمند/شمارهٔ پایه عوض شده بود — پارچهٔ تازه‌ای در "
                        + "همان ورقِ " + PaDate + " باز شد", ToastKind.Info);

        // ⚠️ دو حال دارد (کمتر / بیشتر)، پس پیام نمی‌گوید کدام — همان یک خطِ
        // کنارِ کادر گفته است. پیامِ ثابتِ «کمتر» برای حالتِ «بیشتر» دروغ بود.
        if (form.LowBaseUnacked)
            _host.Toast("🔴 زنجیرهٔ پایه نخواند — ثبت شد و در ورق سرخ ماند",
                        ToastKind.Warn);

        // پایهٔ تازه ⇒ کَشِ «بزرگ‌ترین ختم» کهنه شد
        _lastBase.Clear();

        // نسخهٔ وب پس از ذخیرهٔ دیزل فرم را خالی می‌کند، پطرول را نه
        if (fuel == FuelType.Diesel) { form.Clear(); MarkBlank(fuel, kind); }

        await ReloadLogAsync();
        if (ShowBaseHistory) await ReloadBaseHistoryAsync();
        return true;
    }

    // ══ Enter ⇒ «هر کارتی که پر است ذخیره، و پارچهٔ جدید» (۱۴۰۵/۰۷/۱۸) ════════
    //
    // خواستهٔ صاحب ریپو: «هر کدوم پر بود یا هر دو که پر بودن با اینتر هر دو ذخیره
    // و پارچه جدید ساخته بشه اتومات.» ⛔ ذخیره همان ‎SaveShiftAsync‎ِ دکمه‌هاست؛
    // و «پارچهٔ جدید» همان ‎NewParcha‎ (پرچم + کارتِ خالی) — هیچ رکوردی ساخته
    // نمی‌شود تا کاربر کارتِ تازه را ذخیره کند.
    // ⚠️ روز و شبِ یک Enter در **همان** پارچه می‌نشینند: پرچمِ «پارچهٔ جدید»ِ
    // کارتِ دوم پس از ذخیرهٔ اولی برداشته می‌شود، وگرنه شب پارچهٔ جدای خودش را می‌ساخت.
    // ⚠️ اگر یکی ننشست، هیچ کارتی خالی نمی‌شود — نوشتهٔ کاربر گم نمی‌شود.
    internal async Task<int> SaveFilledAndNewAsync()
    {
        var forms = new[] { Day, Night }.Where(f => f.HasUnsavedInput).ToList();
        if (forms.Count == 0)
        {
            _host.Toast("هیچ کارتی پر نیست — اول روز یا شب را پر کنید", ToastKind.Info);
            return 0;
        }
        var fuel = Fuel;
        var saved = 0;
        foreach (var f in forms)
        {
            if (!await SaveShiftAsync(f)) return saved;
            saved++;
            SetForceNew(fuel, f.IsDay ? ShiftKind.Night : ShiftKind.Day, false);
        }
        if (Fuel != fuel) return saved;
        SetForceNew(fuel, ShiftKind.Day, true);
        SetForceNew(fuel, ShiftKind.Night, true);
        MarkBlank(fuel, ShiftKind.Day); MarkBlank(fuel, ShiftKind.Night);
        Day.Clear(); Night.Clear();
        _host.Toast("🆕 " + (saved == 2 ? "روز و شب" : forms[0].IsDay ? "روز" : "شب")
                    + " ذخیره شد — پارچهٔ " + (fuel == FuelType.Diesel ? "دیزلِ " : "")
                    + "جدید آماده است", ToastKind.Ok);
        return saved;
    }

    // ⛔ کادرِ تاریخ با ‎LostFocus‎ می‌نشیند (همان ‎onchange‎ی سایت)، نه با هر
    // کلید: پاک کردنِ یک رقم («1405/07/15» ⇐ «1405/07/1») گزارشِ تازه‌ای
    // می‌ساخت و فرمِ تایپ‌شده را خالی می‌کرد. و تاریخِ نیمه‌کاره هیچ کاری نمی‌کند.
    partial void OnPaDateChanged(string v) =>
        SaveGuard.Watch(PaDateChangedAsync((v ?? "").Trim()), "تاریخِ گزارشِ پارچه");

    private async Task PaDateChangedAsync(string newDate)
    {
        if (newDate.Length == 0 || Shamsi.Key(newDate) == 0) return;

        if (_current is null)
        {
            _current = await _host.ParchaData.AddAsync(Fuel, newDate);
            ReportNumText = _current.ReportNum.ToString();
            SetForceNew(Fuel, ShiftKind.Day, false);
            SetForceNew(Fuel, ShiftKind.Night, false);
            await ReloadLogAsync();
            return;
        }

        var hasData = _current.DayShift is not null || _current.NightShift is not null;
        if (hasData)
        {
            if ((_current.DateShamsi ?? "") == newDate) return;
            _current = await _host.ParchaData.AddAsync(Fuel, newDate);
            ReportNumText = _current.ReportNum.ToString();
            SetForceNew(Fuel, ShiftKind.Day, false);
            SetForceNew(Fuel, ShiftKind.Night, false);
            Day.Clear(); Night.Clear();
            await ReloadLogAsync();
            _host.Toast("🆕 گزارش جدید برای " + newDate + " باز شد", ToastKind.Ok);
        }
        else
        {
            _current.DateShamsi = newDate;
            await _host.ParchaData.SaveReportAsync(_current);
            await ReloadLogAsync();
        }
        RecheckForDate();
    }

    /// <summary>«➕ گزارش جدید» — ‎startNewReport()‎.</summary>
    [RelayCommand]
    private async Task StartNewReportAsync()
    {
        if (_current is not null && _current.DayShift is null && _current.NightShift is null)
        { _host.Toast("گزارش فعلی هنوز خالی است", ToastKind.Error); return; }

        _current = await _host.ParchaData.AddAsync(Fuel, PaDate);
        ReportNumText = _current.ReportNum.ToString();
        Day.Clear(); Night.Clear();
        await ReloadLogAsync();
        _host.Toast("✅ گزارش جدید شروع شد", ToastKind.Ok);
    }

    /// <summary>
    /// «🆕 پارچهٔ جدید روز» — ‎newParcha('day', fuel)‎.
    ///
    /// ⚠️ این‌جا **هیچ رکوردی ساخته نمی‌شود**: فقط پرچم بالا می‌رود و همان یک
    /// کارت خالی می‌شود. پیش از این، هر بار زدنِ این دکمه یک پارچهٔ خالی در
    /// دیتابیس می‌ساخت و چون کارتِ دیگر هم از همان پارچهٔ تازه بار می‌شد،
    /// دادهٔ شیفتِ دیگر از جلوی چشم می‌رفت. نسخهٔ وب چنین نمی‌کند.
    /// </summary>
    [RelayCommand]
    private void NewParchaDay() => NewParcha(ShiftKind.Day);

    [RelayCommand]
    private void NewParchaNight() => NewParcha(ShiftKind.Night);

    private void NewParcha(ShiftKind kind)
    {
        SetForceNew(Fuel, kind, true);
        (kind == ShiftKind.Day ? Day : Night).Clear();
        RefreshPrevEnd(kind == ShiftKind.Day ? Day : Night);
        _host.Toast("🆕 پارچهٔ " + (IsDiesel ? "دیزل " : "") + "جدید "
                    + (kind == ShiftKind.Day ? "روز" : "شب")
                    + " — فرم خالی شد، حالا پر و ذخیره کن", ToastKind.Info);
    }

    /// <summary>
    /// ‎transferBase(from, to)‎ + ‎confirmTransfer()‎ — ختمِ پایهٔ مبدا به شروعِ
    /// پایهٔ مقصد، و بعد بازمحاسبهٔ مقصد. کادرِ خالیِ مبدا انتقال نمی‌دهد.
    /// </summary>
    [RelayCommand]
    private void PullBase(ShiftFormViewModel? to)
    {
        if (to is null) return;
        TransferBase(to.IsDay ? Night : Day, to);
    }

    [RelayCommand]
    private void PushBase(ShiftFormViewModel? from)
    {
        if (from is null) return;
        TransferBase(from, from.IsDay ? Night : Day);
    }

    private void TransferBase(ShiftFormViewModel from, ShiftFormViewModel to)
    {
        if (from.End.Trim().Length == 0) { _host.Toast("ختم پایه مبدا خالی است", ToastKind.Error); return; }
        to.Start = from.End;     // نشستنِ مقدار خودش ‎calcShift(to)‎ را می‌آورد
        to.Recalc();
        _host.Toast("✅ پایه انتقال یافت", ToastKind.Ok);
    }

    /// <summary>
    /// ‎pdfShifts()‎ / ‎pdfDieselShifts()‎ — ورقِ «همهٔ گزارش‌ها».
    ///
    /// در حالتِ پطرول، دیزلِ **همان روزها** هم کنارِ پطرول می‌آید (کارِ
    /// ‎getDieselForDate‎ در نسخهٔ وب)؛ روزی که فقط دیزل دارد اصلاً کارت
    /// نمی‌گیرد — وگرنه ورق پر می‌شد از کارت‌هایی که نیمهٔ پطرولشان «ثبت
    /// نشده» است. در حالتِ دیزل، ورق فقط دیزل است و بخشِ پطرول ندارد.
    ///
    /// فیلترِ تاریخِ بالای فهرست روی ورق هم اثر می‌گذارد — چیزی که چاپ می‌شود
    /// همانی است که روی صفحه دیده می‌شود.
    /// </summary>
    [RelayCommand]
    private async Task PdfAsync()
    {
        var f = DateFilter.Trim();
        bool Keep(ParchaReport r) => f.Length == 0 || (r.DateShamsi ?? "").Contains(f);

        var diesel = (await _host.ParchaData.ListAsync(FuelType.Diesel, null)).Where(Keep).ToList();
        List<ParchaReport> all;

        if (IsDiesel)
        {
            all = diesel;
        }
        else
        {
            var petrol = (await _host.ParchaData.ListAsync(FuelType.Petrol, null))
                         .Where(Keep).ToList();
            var dates = petrol.Select(r => r.DateShamsi ?? "—").ToHashSet();
            all = petrol.Concat(diesel.Where(r => dates.Contains(r.DateShamsi ?? "—"))).ToList();
        }

        all = all.OrderBy(r => r.DateKey).ThenBy(r => r.Id).ToList();

        var input = new ShiftsReportInput(all, DocDates.Line(), IsDiesel, HideProfit: ProfitVeil.Hidden);
        await Documents.ShowAsync(() => new ShiftsReport(input),
                                  "گزارش‌های پارچه — " + FuelLabel);
    }

    [RelayCommand]
    private void ToggleFuel() => IsDiesel = !IsDiesel;

    [RelayCommand]
    private async Task DeleteReportAsync(ReportCardViewModel? card)
    {
        if (card is null) return;
        //  ⚠️ حذفِ یک پارچه هر دو شیفت را می‌برد — بی پرسش نه
        if (!await Dialogs.ConfirmAsync("حذف گزارش", card.Title + " با هر دو شیفتش حذف شود؟")) return;
        if (OpenReport?.Entity.Id == card.Entity.Id) OpenReport = null;
        await _host.ParchaData.DeleteAsync(card.Entity.Id);
        if (_current?.Id == card.Entity.Id) { _current = null; ReportNumText = "—"; Day.Load(null); Night.Load(null); }
        //  ⛔ «پایهٔ قبلی»ِ پارچهٔ پاک‌شده همین حالا از هشدارها می‌رود
        RecheckBothCards();
        await ReloadLogAsync();
    }
}

