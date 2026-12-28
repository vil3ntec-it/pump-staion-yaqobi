using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یک فاکتور روی جدول.</summary>
public sealed partial class InvoiceRowViewModel : RowViewModel
{
    private readonly Invoice _v;
    private readonly InvoiceSectionViewModel _owner;

    public InvoiceRowViewModel(Invoice v, InvoiceSectionViewModel owner)
    {
        _v = v; _owner = owner;
        Loading = true;
        _dateShamsi = v.DateShamsi ?? ""; _customer = v.CustomerName ?? "";
        _debtAlias = v.DebtAlias ?? ""; _vehicle = v.VehicleType ?? ""; _phone = v.Phone ?? "";
        _fuel = v.Fuel; _price = v.PricePerLiter; _liters = v.Liters; _amount = v.Amount;
        Loading = false;
    }

    public Invoice Entity => _v;

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private string _customer = "";
    [ObservableProperty] private string _debtAlias = "";
    [ObservableProperty] private string _vehicle = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private FuelType _fuel;
    [ObservableProperty] private decimal _price;
    [ObservableProperty] private decimal _liters;
    [ObservableProperty] private decimal _amount;

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnCustomerChanged(string v) => Touch();
    partial void OnDebtAliasChanged(string v) => Touch();
    partial void OnVehicleChanged(string v) => Touch();
    partial void OnPhoneChanged(string v) => Touch();
    partial void OnFuelChanged(FuelType v) { Touch(); OnPropertyChanged(nameof(FuelText)); }
    partial void OnPriceChanged(decimal v) { Touch(); Refresh(); }
    partial void OnLitersChanged(decimal v) { Touch(); Refresh(); }
    partial void OnAmountChanged(decimal v) { Touch(); Refresh(); }

    private void Refresh()
    {
        foreach (var n in new[] { nameof(PriceText), nameof(LitersText), nameof(AmountText),
                                  nameof(TotalText), nameof(KindText), nameof(PartsText),
                                  nameof(HasFuelPart), nameof(HasMoneyPart),
                                  nameof(FuelLineText), nameof(FuelPartText) })
            OnPropertyChanged(n);
    }

    public int Number => _v.InvoiceNumber;
    public bool IsApproved => _v.Status == InvoiceStatus.Approved;
    public bool IsPending => !IsApproved;
    public string StatusText => IsApproved ? "تایید شده" : "در انتظارِ تایید";

    public string PriceText { get => Shown(nameof(PriceText), Shamsi.MoneyOrBlank(Price)); set { if (!Typed(nameof(PriceText), value)) return; Price = Shamsi.Num(value); } }
    public string LitersText { get => Shown(nameof(LitersText), Shamsi.MoneyOrBlank(Liters)); set { if (!Typed(nameof(LitersText), value)) return; Liters = Shamsi.Num(value); } }
    public string AmountText { get => Shown(nameof(AmountText), Shamsi.MoneyOrBlank(Amount)); set { if (!Typed(nameof(AmountText), value)) return; Amount = Shamsi.Num(value); } }

    /// <summary>«فقط مبلغ» یا «تیل» — همان تفکیکی که همهٔ رفتارها به آن بند است.</summary>
    public string KindText => InvoiceService.IsMoneyOnly(_v) ? "فقط مبلغ" : "تیل";

    /// <summary>
    /// خطِ زیرِ نامِ مشتری در فهرست — همان ‎.mt‎ نسخهٔ وب: بخش‌های فاکتور،
    /// جمعِ کل و تاریخ، پشتِ سرِ هم.
    /// </summary>
    public string PartsText
    {
        get
        {
            var parts = new List<string>();
            if (Liters > 0) parts.Add((Fuel == FuelType.Diesel ? "🟤 " : "⛽ ")
                                      + Shamsi.Money(Liters) + " لیتر × " + Shamsi.Money(Price));
            if (Amount > 0) parts.Add("💵 " + Shamsi.Money(Amount) + " افغانی");
            parts.Add("💰 " + TotalText + " افغانی");
            parts.Add("📅 " + (DateShamsi.Length > 0 ? DateShamsi : "—"));
            return string.Join("   ·   ", parts);
        }
    }

    /// <summary>
    /// جست‌وجوی فهرست — همان کادرِ «شماره فاکتور، نام مشتری، شماره تماس یا
    /// تاریخ» نسخهٔ وب: هر چهار تا، نه فقط نام.
    /// </summary>
    public bool Matches(string q) =>
        Number.ToString().Contains(q, StringComparison.Ordinal)
        || Customer.Contains(q, StringComparison.OrdinalIgnoreCase)
        || Phone.Contains(q, StringComparison.OrdinalIgnoreCase)
        || DateShamsi.Contains(q, StringComparison.Ordinal)
        || Vehicle.Contains(q, StringComparison.OrdinalIgnoreCase);

    /// <summary>‎.inv-chip‎ — «🟢 تایید شده» یا «🟡 در صف».</summary>
    public string ChipText => IsApproved ? "🟢 تایید شده" : "🟡 در صف";
    public string ChipBrushKey => IsApproved ? "Pump.Ok" : "Pump.Warn";

    /// <summary>
    /// جمعِ کل = پارهٔ تیل + پارهٔ پول — همان ‎FTotalText‎ِ فرمِ ثبت. ⛔ تا
    /// ۱۴۰۵/۰۷/۱۶ فاکتورِ دوبخشی (تیل + پول) فقط پارهٔ تیل را نشان می‌داد، زیرِ
    /// برچسبی که خودش «پارهٔ تیل + پارهٔ پول» است. در فاکتورِ «فقط مبلغ» فی × لیتر
    /// صفر است، پس همان مبلغ می‌ماند.
    /// </summary>
    public string TotalText =>
        Shamsi.Money(Math.Round((InvoiceService.IsMoneyOnly(_v) ? 0m : Liters * Price) + Amount, 0, MidpointRounding.AwayFromZero));

    // ══ برای صفحهٔ خودِ فاکتور ═══════════════════════════════════════════════
    //
    // ⚠️ خانهٔ خالی نباید نشان داده شود. پیش از این صفحهٔ فاکتور نُه ردیفِ
    // ثابت داشت و «به نام دیگر»، «نوع ماشین» و «شماره تماس» — که اغلب خالی‌اند
    // — یک برچسب با هیچ‌چیزِ روبه‌رویش بودند.
    public bool HasAlias => DebtAlias.Trim().Length > 0;
    public bool HasVehicle => Vehicle.Trim().Length > 0;
    public bool HasPhone => Phone.Trim().Length > 0;
    public bool HasFuelPart => Liters > 0m;
    public bool HasMoneyPart => Amount > 0m;

    /// <summary>«۲۰۰ لیتر × ۶۷» — همان پارهٔ تیل، یک‌جا.</summary>
    public string FuelLineText =>
        Shamsi.Money(Liters) + " لیتر " + Fuel.ToPersian() + " × " + Shamsi.Money(Price);

    public string FuelPartText => Shamsi.Money(Math.Round(Liters * Price, 0, MidpointRounding.AwayFromZero));

    public string FuelText
    {
        get => Fuel.ToPersian();
        set => Fuel = value == "دیزل" ? FuelType.Diesel : FuelType.Petrol;
    }

    public void RefreshStatus()
    {
        OnPropertyChanged(nameof(IsApproved));
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ChipText));
        OnPropertyChanged(nameof(ChipBrushKey));
    }

    protected override void Apply()
    {
        _v.DateShamsi = EditedText(_v.DateShamsi, DateShamsi); _v.CustomerName = EditedText(_v.CustomerName, Customer); _v.DebtAlias = EditedText(_v.DebtAlias, DebtAlias);
        _v.VehicleType = EditedText(_v.VehicleType, Vehicle); _v.Phone = EditedText(_v.Phone, Phone); _v.Fuel = Fuel;
        _v.PricePerLiter = Price; _v.Liters = Liters; _v.Amount = Amount;
    }

    protected override Task SaveAsync() => _owner.SaveAsync(_v);
}

/// <summary>حالتِ صفحهٔ بخش: فرم، فهرستِ در صف، فهرستِ تایید شده، یا یک فاکتور.</summary>
public enum InvoicePane { Form, Pending, Approved, All, Detail }

/// <summary>
/// ══ بخشِ فاکتورها ═══════════════════════════════════════════════════════════
///
/// بازنویسیِ کامل تا «عینِ سایت» شود — خواستهٔ صریحِ صاحب ریپو: «ببین بخش
/// فاکتورها آن مدلی است، باید عینِ همان باشد بدون حتی یک ذره تفاوت.»
///
/// پیش از این نیتیو فقط یک فهرستِ ساده بود: دکمهٔ «فاکتورِ تازه» یک ردیفِ خالی
/// می‌ساخت و کاربر باید همان‌جا پرش می‌کرد. در سایت اما بخش سه تکه است:
///
///   ۱. <b>برگهٔ رسمیِ فاکتور</b> (‎.invp‎) — نام مشتری، به نام دیگر، شمارهٔ
///      خودکار، تاریخ، نوع تیل، فی، لیتر، نوع ماشین، «مبلغ بدون تیل»، شمارهٔ
///      تماس، و «جمله کل» که زنده حساب می‌شود.
///   ۲. <b>سه کارتِ آماری</b> — در صف، تایید شده، و مقایسهٔ نرخ.
///   ۳. <b>صفحهٔ فهرست</b> با جست‌وجو، و صفحهٔ تمام‌صفحهٔ خودِ فاکتور.
///
/// جمله کل مو‌به‌مو ‎invCalcTotal()‎: اگر فی و لیتر باشند ‎فی × لیتر‎، به‌اضافهٔ
/// «مبلغ بدون تیل». فاکتوری که فقط مبلغ دارد ‎by_money‎ است و لیتر ندارد.
/// </summary>
public sealed partial class InvoiceSectionViewModel : SectionViewModel
{
    /// <summary>سرِ برگهٔ فاکتور — «فاکتور» + نامِ پمپِ کاربر (‎PumpBrand‎، ۱۴۰۵/۰۷/۱۵).</summary>
    public string BrandInvoiceTitle => "فاکتور " + PumpYaqobi.Application.Localization.PumpBrand.Name;

    private readonly AppHost _host;

    public InvoiceSectionViewModel(AppHost host) : base("invoices", "invoices", "ثبت فاکتورها")
    {
        _host = host;
        Pager = new(host);
        // درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = "invoice";
    }

    /// <summary>
    /// کارتِ «مقایسهٔ نرخ» جای خودش را در ردیفِ آماری دارد (کارتِ سوم)، پس
    /// ردیفِ خودکارِ کارت‌های زیربخش این‌جا لازم نیست — وگرنه یک لینک دو بار
    /// پیدا می‌شود و با سایت فرق می‌کند.
    /// </summary>
    protected override bool ShowSubLinks => false;

    /// <summary>⚠️ ‎BulkRows‎: پر شدنِ جدول یک خبر می‌دهد نه ‎n‎ خبر
    /// — وگرنه جدول به ازای هر ردیف یک‌بار از نو چیده می‌شود و بخش می‌ایستد.</summary>
    public BulkRows<InvoiceRowViewModel> Rows { get; } = new();

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _pendingCount;
    [ObservableProperty] private int _approvedCount;

    /// <summary>همان عددها با رقمِ فارسی و جداکنندهٔ هزار — مثلِ ‎n2fa‎ی سایت.</summary>
    public InvoicePager Pager { get; }
    [ObservableProperty] private bool _isPaged;
    private bool _pendingTotals;
    private CancellationTokenSource? _totalsRead;
    public Task TotalsTask { get; private set; } = Task.CompletedTask;
    public string PendingText => _pendingTotals ? "…" : Shamsi.Money(PendingCount);
    public string ApprovedText => _pendingTotals ? "…" : Shamsi.Money(ApprovedCount);

    partial void OnPendingCountChanged(int v) => OnPropertyChanged(nameof(PendingText));
    partial void OnApprovedCountChanged(int v) => OnPropertyChanged(nameof(ApprovedText));

    /// <summary>خالصِ «مقایسهٔ نرخ» — عددِ کارتِ سوم، از خودِ همان زیربخش.</summary>
    [ObservableProperty] private string _rateNetText = "0";

    // ══ برگهٔ فاکتور ═══════════════════════════════════════════════════════
    [ObservableProperty] private string _fCustomer = "";
    [ObservableProperty] private string _fAlias = "";
    [ObservableProperty] private string _fNumber = "";
    [ObservableProperty] private string _fDate = "";
    [ObservableProperty] private bool _fIsDiesel;
    [ObservableProperty] private string _fPrice = "";
    [ObservableProperty] private string _fLiters = "";
    [ObservableProperty] private string _fVehicle = "";
    [ObservableProperty] private string _fAmount = "";
    [ObservableProperty] private string _fPhone = "";
    [ObservableProperty] private string _fTotalText = "0 افغانی";
    [ObservableProperty] private string _numberHint = "(اولین فاکتور — قابل تغییر)";

    partial void OnFPriceChanged(string v) => CalcTotal();
    partial void OnFLitersChanged(string v) => CalcTotal();
    partial void OnFAmountChanged(string v) => CalcTotal();
    partial void OnFCustomerChanged(string v) => CalcTotal();
    partial void OnFAliasChanged(string v) => CalcTotal();
    partial void OnFIsDieselChanged(bool v) => CalcTotal();
    partial void OnSearchChanged(string v) => ApplyFilter();

    // ══ شکستنِ «جمله کل» به دو پاره ══════════════════════════════════════════
    //
    // گزارشِ صاحب ریپو: «دیزاینِ فاکتور را عوض کن، یو‌ای یو‌اکس باشد.»
    //
    // ⚠️ و یک نادرستیِ کهنه هم همین‌جا بود: نوشتهٔ کنارِ عدد «جمله کل
    // (فی × لیتر)» بود، در حالی که خودِ حساب **مبلغِ بدون تیل** را هم جمع
    // می‌زد. کاربر عددی می‌دید که با نوشتهٔ کنارش نمی‌خواند.
    //
    // حالا هر پاره عددِ خودش را دارد و جمع هم زیرشان می‌نشیند — چون همین دو
    // پاره‌اند که سرِ تایید به **دو دفترِ جدا** می‌روند، و کاربر باید پیش از
    // زدنِ دکمه ببیندشان.

    /// <summary>بخشِ تیل: لیتر × فی.</summary>
    public decimal FuelPart => Shamsi.Num(FPrice) * Shamsi.Num(FLiters);

    /// <summary>بخشِ پول: «مبلغ بدون تیل» که به اعتبارِ حساب می‌نشیند.</summary>
    public decimal MoneyPart => Shamsi.Num(FAmount);

    public string FFuelPartText => Shamsi.Money(Math.Round(FuelPart, 0, MidpointRounding.AwayFromZero));
    public string FMoneyPartText => Shamsi.Money(Math.Round(MoneyPart, 0, MidpointRounding.AwayFromZero));

    /// <summary>پارهٔ تیل اصلاً هست؟ (وگرنه خطش نشان داده نمی‌شود)</summary>
    public bool HasFuelPart => FuelPart > 0m;
    public bool HasMoneyPart => MoneyPart > 0m;

    /// <summary>نامی که این فاکتور با آن در حساب می‌نشیند — «به نام دیگر» مقدم است.</summary>
    public string TargetName =>
        FAlias.Trim().Length > 0 ? FAlias.Trim()
        : FCustomer.Trim().Length > 0 ? FCustomer.Trim() : "—";

    /// <summary>
    /// ══ «سرِ تایید چه می‌شود» ══════════════════════════════════════════════
    ///
    /// زیرعنوانِ بخش این را می‌گفت ولی با جمله‌ای کلی. کاربر پیش از زدنِ دکمه
    /// نمی‌دید که **این** فاکتور به کدام دفتر و با چه عددی می‌رود. حالا
    /// می‌بیند، با نام و عددِ همین لحظه.
    /// </summary>
    public string GoesToFuelText =>
        HasFuelPart
            ? "«رسیدِ تیل»ِ " + TargetName + " ← " + Shamsi.Money(Shamsi.Num(FLiters)) + " لیتر "
              + (FIsDiesel ? "دیزل" : "پطرول")
            : "پارهٔ تیل ندارد";

    public string GoesToMoneyText =>
        HasMoneyPart
            ? "دفترِ پولِ " + TargetName + " ← " + FMoneyPartText + " افغانی اعتبار"
            : "پارهٔ پول ندارد";

    // ══ می‌شود ثبت کرد؟ ═════════════════════════════════════════════════════
    //
    // ⚠️ پیش از این هر دو شرط فقط **پس از** زدنِ دکمه و به شکلِ توست گفته
    // می‌شدند. حالا همان دو جمله زیرِ دکمه‌اند و دکمه هم تا درست نشود
    // نمی‌خورد — همان چیزی که «یو‌اکس» یعنی.

    public bool CanSubmit =>
        FCustomer.Trim().Length > 0 && (Shamsi.Num(FLiters) > 0m || MoneyPart > 0m);

    public string SubmitHint =>
        FCustomer.Trim().Length == 0 ? "⚠️ نامِ مشتری را بنویسید"
        : Shamsi.Num(FLiters) <= 0m && MoneyPart <= 0m
            ? "⚠️ یا لیتر و فی را بنویسید، یا «مبلغ بدون تیل» را"
            : "";

    /// <summary>
    /// ‎invCalcTotal()‎ — پارهٔ تیل (فی × لیتر) به‌اضافهٔ «مبلغ بدون تیل».
    /// همان دو خطِ نسخهٔ وب، بی کم و زیاد.
    /// </summary>
    private void CalcTotal()
    {
        var total = FuelPart + MoneyPart;
        FTotalText = Shamsi.Money(Math.Round(total, 0, MidpointRounding.AwayFromZero)) + " افغانی";

        foreach (var n in new[]
        {
            nameof(FFuelPartText), nameof(FMoneyPartText),
            nameof(HasFuelPart), nameof(HasMoneyPart),
            nameof(TargetName), nameof(GoesToFuelText), nameof(GoesToMoneyText),
            nameof(CanSubmit), nameof(SubmitHint),
        }) OnPropertyChanged(n);
    }

    // ══ کدام صفحه جلوی چشم است ══════════════════════════════════════════════
    [ObservableProperty] private InvoicePane _pane = InvoicePane.Form;
    [ObservableProperty] private InvoiceRowViewModel? _detail;

    partial void OnPaneChanged(InvoicePane v)
    {
        foreach (var n in new[] { nameof(IsForm), nameof(IsList), nameof(IsDetail),
                                  nameof(IsPendingPane), nameof(IsApprovedPane), nameof(IsAllPane),
                                  nameof(ListTitle), nameof(ListCountText) })
            OnPropertyChanged(n);
        IsPageOpen = v != InvoicePane.Form;
        ApplyFilter();
    }

    public bool IsForm => Pane == InvoicePane.Form;
    public bool IsList => Pane is InvoicePane.Pending or InvoicePane.Approved or InvoicePane.All;
    public bool IsDetail => Pane == InvoicePane.Detail;

    // ══ کلیدهای صافیِ بالای فهرست ════════════════════════════════════════════
    //
    // ⚠️ پیش از این تنها راهِ عوض کردنِ «در صف ⇄ تایید شده» برگشتن به فرم و
    // زدنِ کارتِ دیگر بود — سه کلیک برای کاری که یکی بس است.
    public bool IsPendingPane => Pane == InvoicePane.Pending;
    public bool IsApprovedPane => Pane == InvoicePane.Approved;
    public bool IsAllPane => Pane == InvoicePane.All;

    public string ListTitle => Pane switch
    {
        InvoicePane.Approved => "🟢 فاکتورهای تایید شده",
        InvoicePane.All => "🧾 همهٔ فاکتورها",
        _ => "🟡 فاکتورهای در صف",
    };

    public string ListCountText => (IsPaged ? "در این صفحه " : "") + Shamsi.Money(Rows.Count) + " فاکتور";

    private List<InvoiceRowViewModel> _all = new();

    protected override async Task LoadAsync()
    {
        _totalsRead?.Cancel();
        Pager.Clear();
        IsPaged = _host.Invoices.IsLarge();
        _pendingTotals = IsPaged;
        var list = IsPaged ? new List<Invoice>() : await _host.Invoices.ListAsync();
        _all = list.Select(v => new InvoiceRowViewModel(v, this)).ToList();

        PendingCount = list.Count(v => v.Status == InvoiceStatus.Pending);
        ApprovedCount = list.Count(v => v.Status == InvoiceStatus.Approved);

        // شمارهٔ بعدی و راهنماییِ زیرش — همان ‎renderInvoices()‎
        var next = await _host.Invoices.NextNumberAsync();
        if (FNumber.Trim().Length == 0) FNumber = next.ToString();
        NumberHint = next > 1
            ? "خودکار — فاکتور قبلی: شماره " + Shamsi.Money(next - 1) + " (قابل تغییر)"
            : "(اولین فاکتور — قابل تغییر)";
        if (FDate.Trim().Length == 0) FDate = Shamsi.Today();
        if (FPrice.Trim().Length == 0)
            FPrice = Shamsi.Money(_host.Settings.UnionRate(FIsDiesel ? FuelType.Diesel : FuelType.Petrol));

        OnPropertyChanged(nameof(PendingText));
        OnPropertyChanged(nameof(ApprovedText));
        if (IsPaged) TotalsTask = CrashGuard.RunAsync("جمع فاکتورها", ReadTotalsAsync);
        else RefreshRateCard();
        ApplyFilter();
        if (IsPaged) await Pager.Current;
    }

    private async Task ReadTotalsAsync()
    {
        using var cancel = _totalsRead = new CancellationTokenSource();
        var ledger = _host.DbPath;
        var service = _host.Invoices;
        RateNetText = "…";
        try
        {
            await Task.Delay(350, cancel.Token);
            var totals = await Task.Run(() => InvoiceRateTotals.Read(service, cancel.Token), cancel.Token);
            if (cancel.IsCancellationRequested || ledger != _host.DbPath) return;
            _pendingTotals = false;
            PendingCount = totals.Pending;
            ApprovedCount = totals.Approved;
            RateNetText = Shamsi.Money(Math.Round(totals.Loss - totals.Gain, 0, MidpointRounding.AwayFromZero));
            OnPropertyChanged(nameof(PendingText));
            OnPropertyChanged(nameof(ApprovedText));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally { if (_totalsRead == cancel) _totalsRead = null; }
    }

    protected override void OnVisibilityChanged(bool shown)
    {
        if (!shown) _totalsRead?.Cancel();
        else if (_pendingTotals && IsPaged)
            TotalsTask = CrashGuard.RunAsync("جمع فاکتورها", ReadTotalsAsync);
    }

    /// <summary>
    /// ⛔ فعال‌سازیِ این بخش فقط دفترِ دیتابیس را دوباره می‌خواند، پس با
    /// <c>PumpDbContext.Version</c>ِ دست‌نخورده اصلاً صدا زده نمی‌شود —
    /// ریشهٔ «هر بخش رو باز می‌کنم جدول‌ها یک ثانیه بعد میان» (۱۴۰۵/۰۷/۰۵).
    /// شرحش بالای <see cref="SectionViewModel.ActivationOnlyReadsDb"/>.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;
    public override bool ActivationRepeatsLoad => true;

    public override Task OnActivatedAsync() => ReloadAsync();

    /// <summary>عددِ کارتِ «مقایسهٔ نرخ» از خودِ زیربخشِ همان صفحه می‌آید.</summary>
    private void RefreshRateCard()
    {
        if (SubSections.OfType<InvRateSectionViewModel>().FirstOrDefault() is not { } rate) return;
        _ = CrashGuard.RunAsync("مقایسهٔ نرخ", async () =>
        {
            await rate.RefreshAsync();
            RateNetText = Shamsi.Money(Math.Round(rate.Net, 0, MidpointRounding.AwayFromZero));
        });
    }

    /// <summary>فهرستِ همان صفحه‌ای که باز است، با جست‌وجوی خودش.</summary>
    private void ApplyFilter()
    {
        var q = Search.Trim();
        if (IsPaged)
        {
            Pager.Clear();
            Rows.Clear();
            if (!IsList) return;
            InvoiceStatus? status = IsApprovedPane ? InvoiceStatus.Approved :
                IsPendingPane ? InvoiceStatus.Pending : null;
            _ = CrashGuard.RunAsync("فهرست فاکتورها", () => Pager.Filter(status,
                q.Length == 0 ? null : v => new InvoiceRowViewModel(v, this).Matches(q),
                items =>
                {
                    Rows.ResetTo(items.Select(v => new InvoiceRowViewModel(v, this)));
                    OnPropertyChanged(nameof(ListCountText));
                }));
            return;
        }
        using (Rows.Batch())
        {
            Rows.Clear();
            foreach (var r in _all)
            {
                var okPane = Pane switch
                {
                    InvoicePane.Pending => r.IsPending,
                    InvoicePane.Approved => r.IsApproved,
                    _ => true,
                };
                if (!okPane) continue;
                if (q.Length > 0 && !r.Matches(q)) continue;
                Rows.Add(r);
            }
        }
        OnPropertyChanged(nameof(ListCountText));
    }

    public Task SaveAsync(Invoice v) => _host.Invoices.UpdateAsync(v);

    // ══ فرمان‌های برگهٔ فاکتور ══════════════════════════════════════════════

    /// <summary>«✅ ثبت فاکتور» — ‎invSubmit()‎.</summary>
    [RelayCommand]
    private Task SubmitAsync() => CrashGuard.RunAsync("ثبت فاکتور", async () =>
    {
        var name = FCustomer.Trim();
        if (name.Length == 0) { _host.Toast("نام مشتری را بنویسید", ToastKind.Error); return; }

        if (Shamsi.FirstUnreadable(("فی", FPrice), ("لیتر", FLiters), ("مبلغ", FAmount), ("شمارهٔ فاکتور", FNumber)) is { } bad) { _host.Toast("«" + bad + "» عدد نیست — ذخیره نشد.", ToastKind.Warn); return; }
        var price = Shamsi.Num(FPrice);
        var liters = Shamsi.Num(FLiters);
        var amount = Shamsi.Num(FAmount);
        //  ⛔ هیچ عددِ منفی‌ای (۱۴۰۵/۰۷/۱۶) — لیترِ منفی با مبلغِ مثبت پذیرفته می‌شد
        if (price < 0m || liters < 0m || amount < 0m)
        {
            _host.Toast("لیتر، فی و مبلغ منفی نمی‌شوند", ToastKind.Error);
            return;
        }
        if (liters <= 0m && amount <= 0m)
        {
            _host.Toast("یا لیتر و فی را بنویسید، یا «مبلغ بدون تیل» را", ToastKind.Error);
            return;
        }

        var number = (int)Shamsi.Num(FNumber);
        var v = await _host.Invoices.AddAsync(new Invoice
        {
            InvoiceNumber = number,
            DateShamsi = FDate.Trim().Length > 0 ? FDate.Trim() : Shamsi.Today(),
            CustomerName = name,
            DebtAlias = FAlias.Trim(),
            VehicleType = FVehicle.Trim(),
            Phone = FPhone.Trim(),
            Fuel = FIsDiesel ? FuelType.Diesel : FuelType.Petrol,
            PricePerLiter = price,
            Liters = liters,
            Amount = amount,
        });

        ResetForm();
        await ReloadAsync();
        _host.Toast("✅ فاکتور شماره " + Shamsi.Money(v.InvoiceNumber) + " ثبت شد", ToastKind.Ok);
    });

    /// <summary>«🔄 پاک کردن فرم» — ‎invResetForm()‎.</summary>
    [RelayCommand]
    private void ResetForm()
    {
        FCustomer = ""; FAlias = ""; FVehicle = ""; FPhone = "";
        FLiters = ""; FAmount = "";
        FNumber = ""; FDate = Shamsi.Today();
        FPrice = Shamsi.Money(_host.Settings.UnionRate(FIsDiesel ? FuelType.Diesel : FuelType.Petrol));
        CalcTotal();
    }

    /// <summary>نوعِ تیل عوض شد ⇒ فیِ پیشنهادی هم همان نرخِ اتحادیهٔ خودش.</summary>
    [RelayCommand]
    private void SetFuel(string? which)
    {
        FIsDiesel = which == "diesel";
        FPrice = Shamsi.Money(_host.Settings.UnionRate(FIsDiesel ? FuelType.Diesel : FuelType.Petrol));
    }

    // ══ صفحه‌ها ═════════════════════════════════════════════════════════════

    [RelayCommand]
    private void OpenList(string? which)
    {
        Search = "";
        Pane = which switch
        {
            "approved" => InvoicePane.Approved,
            "all" => InvoicePane.All,
            _ => InvoicePane.Pending,
        };
    }

    /// <summary>همان صافی، بی پاک کردنِ جست‌وجو — کلیدهای بالای فهرست.</summary>
    [RelayCommand]
    private void Filter(string? which) => Pane = which switch
    {
        "approved" => InvoicePane.Approved,
        "all" => InvoicePane.All,
        _ => InvoicePane.Pending,
    };

    [RelayCommand]
    private void CloseList() { Pane = InvoicePane.Form; Detail = null; }

    [RelayCommand]
    private void OpenDetail(InvoiceRowViewModel? row)
    {
        if (row is null) return;
        _returnTo = null;
        _cameFrom = IsList ? Pane : InvoicePane.Form;
        Detail = row;
        Pane = InvoicePane.Detail;
    }

    /// <summary>فهرستی که فاکتورِ باز از آن آمد — «‹ برگشت» همان‌جا می‌رود.</summary>
    private InvoicePane _cameFrom = InvoicePane.Form;

    /// <summary>فاکتور از حسابِ قرض‌دار باز شد ⇒ «‹ برگشت» به همان حساب.</summary>
    private Func<Task>? _returnTo;
    public bool CameFromAccount => _returnTo is not null;

    /// <summary>
    /// همان فاکتور (همان رکورد) از حسابِ قرض‌دار — ‎AccountViewModel.OpenInvoiceAsync‎.
    /// </summary>
    public async Task OpenByIdAsync(long id, Func<Task>? back = null)
    {
        await ReloadAsync();
        var row = await FindRowAsync(id);
        if (row is null) { _host.Toast("این فاکتور دیگر نیست", ToastKind.Warn); if (back is not null) await back(); return; }
        _cameFrom = InvoicePane.Form;
        _returnTo = back;
        OnPropertyChanged(nameof(CameFromAccount));
        Detail = row;
        Pane = InvoicePane.Detail;
    }

    /// <summary>
    /// «‹ برگشت» (۱۴۰۵/۰۷/۱۳) — از فاکتور به همان فهرست، از فهرست به برگه.
    /// پیش از این صفحهٔ «در صف» و «تایید شده» هیچ برگشتی نداشتند و «بستن»ِ
    /// فاکتور هم به برگه می‌رفت، نه به فهرستی که کاربر از آن آمده بود.
    /// </summary>
    [RelayCommand]
    private void Back()
    {
        if (IsDetail && _returnTo is { } r)
        {
            _returnTo = null;
            OnPropertyChanged(nameof(CameFromAccount));
            Detail = null; Pane = InvoicePane.Form;
            SaveGuard.Watch(r(), "برگشت به حسابِ قرض‌دار");
            return;
        }
        if (IsDetail) { Detail = null; Pane = _cameFrom; return; }
        CloseList();
    }

    // ══ کارهای هر فاکتور ════════════════════════════════════════════════════

    [RelayCommand]
    private Task ApproveAsync(InvoiceRowViewModel? row) =>
        CrashGuard.RunAsync("تایید فاکتور", async () =>
        {
            if (row is null || row.IsApproved) return;
            await row.FlushAsync();
            var rate = _host.Settings.UnionRate(row.Entity.Fuel);
            await _host.Invoices.ApproveAsync(row.Entity.Id, rate);
            await ReloadAsync();
            await RepickDetailAsync(row);
            _host.Toast("✅ فاکتور تایید شد", ToastKind.Ok);
        });

    [RelayCommand]
    private Task RevertAsync(InvoiceRowViewModel? row) =>
        CrashGuard.RunAsync("برگشت فاکتور", async () =>
        {
            if (row is null || !row.IsApproved) return;
            //  ⛔ ذخیرهٔ در صفِ همین فاکتور اگر پس از برگشت می‌نشست، کلِ ردیفِ
            //  کهنه (با «تایید شده») را دوباره می‌نوشت و برگشت بی‌صدا پس می‌رفت.
            await row.FlushAsync();
            await _host.Invoices.RevertAsync(row.Entity.Id);
            await ReloadAsync();
            await RepickDetailAsync(row);
            _host.Toast("↩️ به صف برگشت", ToastKind.Warn);
        });

    /// <summary>
    /// ⛔ پس از خواندنِ دوباره، صفحهٔ بازِ فاکتور همان شیءِ کهنه را نشان می‌داد:
    /// پس از «✅ تایید» هنوز «در صف» و دکمهٔ تایید، و زدنِ دوباره پیامِ «تایید
    /// شد» بی هیچ کاری. نمونهٔ تازهٔ همان فاکتور جایش می‌نشیند.
    /// </summary>
    private async Task<InvoiceRowViewModel?> FindRowAsync(long id)
    {
        if (!IsPaged) return _all.FirstOrDefault(r => r.Entity.Id == id);
        var entity = await _host.Invoices.FindAsync(id);
        return entity is null ? null : new InvoiceRowViewModel(entity, this);
    }

    private async Task RepickDetailAsync(InvoiceRowViewModel row)
    {
        if (!ReferenceEquals(Detail, row)) return;
        Detail = await FindRowAsync(row.Entity.Id) ?? Detail;
    }

    [RelayCommand]
    private Task DeleteInvoiceAsync(InvoiceRowViewModel? row) =>
        CrashGuard.RunAsync("حذف فاکتور", async () =>
        {
            if (row is null) return;
            if (!await Dialogs.ConfirmAsync("حذف فاکتور",
                    "فاکتور شماره " + Shamsi.Money(row.Number) + " حذف شود؟")) return;
            //  ⛔ نوشتنِ دیررسِ همین فاکتور آن را از سطل برنگرداند (قاعدهٔ ‎RowViewModel‎)
            await row.RetireWhileAsync(() => _host.Invoices.DeleteAsync(row.Entity.Id));
            if (ReferenceEquals(Detail, row)) { Detail = null; Pane = InvoicePane.Form; }
            await ReloadAsync();
            _host.Toast("🗑️ حذف شد", ToastKind.Warn);
        });
}
