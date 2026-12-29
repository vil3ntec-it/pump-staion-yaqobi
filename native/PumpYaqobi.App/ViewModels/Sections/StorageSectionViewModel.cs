using System.Collections.ObjectModel;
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

/// <summary>یک خریدِ تیل روی جدول.</summary>
public sealed partial class PurchaseRowViewModel : RowViewModel
{
    private readonly FuelPurchase _p;
    private readonly StorageSectionViewModel _owner;

    public PurchaseRowViewModel(FuelPurchase p, StorageSectionViewModel owner)
    {
        _p = p; _owner = owner;
        Loading = true;
        _dateShamsi = p.DateShamsi ?? ""; _seller = p.Seller ?? "";
        _kg = p.Kg; _density = p.Density; _priceTon = p.PriceTon; _usdRate = p.UsdRate;
        _note = p.Note ?? "";
        Loading = false;
    }

    public FuelPurchase Entity => _p;

    /// <summary>
    /// پس از ✏️: کارت همان خرید را از ‎Entity‎ دوباره می‌خواند — بی ذخیرهٔ دوباره
    /// (پشتِ ‎Loading‎) و بی خواندنِ دوبارهٔ کلِ فهرست، تا پنجرهٔ «خریدِ قدیمی‌تر»
    /// که کاربر باز کرده سرِ جایش بماند.
    /// </summary>
    public void Resync()
    {
        Loading = true;
        DateShamsi = _p.DateShamsi ?? ""; Seller = _p.Seller ?? "";
        Kg = _p.Kg; Density = _p.Density; PriceTon = _p.PriceTon; UsdRate = _p.UsdRate;
        Note = _p.Note ?? "";
        Loading = false;
        Refresh();
        OnPropertyChanged(nameof(MissingPrice));
    }

    /// <summary>قیمت یا نرخ هنوز نوشته نشده — روی کارت گفته می‌شود و ✏️ پیدا.</summary>
    public bool MissingPrice => PriceTon <= 0m || UsdRate <= 0m;

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private string _seller = "";
    [ObservableProperty] private decimal _kg;
    [ObservableProperty] private decimal _density;
    [ObservableProperty] private decimal _priceTon;
    [ObservableProperty] private decimal _usdRate;
    [ObservableProperty] private string _note = "";

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnSellerChanged(string v) => Touch();
    partial void OnKgChanged(decimal v) { Touch(); Refresh(); }
    partial void OnDensityChanged(decimal v) { Touch(); Refresh(); }
    partial void OnPriceTonChanged(decimal v) { Touch(); Refresh(); }
    partial void OnUsdRateChanged(decimal v) { Touch(); Refresh(); }
    partial void OnNoteChanged(string v) => Touch();

    private void Refresh()
    {
        foreach (var n in new[] { nameof(KgText), nameof(DensityText), nameof(PriceTonText),
                                  nameof(UsdRateText), nameof(TonText), nameof(KgShowText), nameof(Implausible), nameof(LitersText),
                                  nameof(TotalUsdText), nameof(TotalAfnText), nameof(PerLiterText) })
            OnPropertyChanged(n);
    }

    public string KgText { get => Shown(nameof(KgText), Shamsi.MoneyOrBlank(Kg)); set { if (!Typed(nameof(KgText), value)) return; Kg = Shamsi.Num(value); } }
    public string DensityText { get => Shown(nameof(DensityText), Shamsi.MoneyOrBlank(Density)); set { if (!Typed(nameof(DensityText), value)) return; Density = DensityInput.Parse(value); } }
    public string PriceTonText { get => Shown(nameof(PriceTonText), Shamsi.MoneyOrBlank(PriceTon)); set { if (!Typed(nameof(PriceTonText), value)) return; PriceTon = Shamsi.Num(value); } }
    public string UsdRateText { get => Shown(nameof(UsdRateText), Shamsi.MoneyOrBlank(UsdRate)); set { if (!Typed(nameof(UsdRateText), value)) return; UsdRate = Shamsi.Num(value); } }

    private PurchaseNumbers N => _owner.Calc.Compute(Kg, Density, PriceTon, UsdRate);

    /// <summary>«⛽ خرید #۱» — شمارهٔ کارت در فهرست.</summary>
    public int Index { get; set; }
    public string HeadText => $"خرید #{Index}";

    // ══ گِردکردنِ نمایشی — مو‌به‌مو مثلِ ‎_renderFuelSection‎ ═══════════════
    //
    //   تن ‎toFixed(3)‎ · لیتر ‎Math.round‎ · دالر ‎toFixed(2)‎ ·
    //   افغانی ‎Math.round‎ · فی‌لیتر ‎toFixed(1)‎
    //
    // ⚠️ شمارِ اعشار **ثابت** است، نه «تا دو رقم»: سایت «۰» را هم «0.0»
    // می‌نویسد. پیش از این فی‌لیتر با دو رقم و بی‌صفرِ انتهایی نوشته می‌شد و
    // عددِ همان خرید در سایت و برنامه یکی دیده نمی‌شد.
    //  ⛔ تن بی صفرهای بی‌مصرف: «۱٬۰۰۰٫۰۰۰» در چشمِ کاربر یک میلیون خوانده
    //  می‌شد (گزارشِ ۱۴۰۵/۰۷/۱۳). وزن اول به کیلو، همان عددی که تایپ شده.
    public string TonText => Shamsi.Money(Math.Round(N.Ton, 3));
    public string KgShowText => Shamsi.Money(Math.Round(Kg, 3)) + " کیلو";

    /// <summary>بیش از ۳۰۰ تن در یک خرید — در یک پمپ ممکن نیست؛ یعنی کیلو در کادرِ تن نوشته شده بود.</summary>
    public bool Implausible => Kg >= 300_000m;
    public string LitersText => Shamsi.Money(Math.Round(N.Liters, 0, MidpointRounding.AwayFromZero));
    public string TotalUsdText => Shamsi.Money(Math.Round(N.TotalUsd, 2), 2);
    public string TotalAfnText => Shamsi.Money(Math.Round(N.TotalAfn, 0, MidpointRounding.AwayFromZero));
    public string PerLiterText => Shamsi.Money(Math.Round(N.PerLiter, 1), 1);

    protected override void Apply()
    {
        _p.DateShamsi = EditedText(_p.DateShamsi, DateShamsi); _p.Seller = EditedText(_p.Seller, Seller); _p.Kg = Kg; _p.Density = Density;
        _p.PriceTon = PriceTon; _p.UsdRate = UsdRate; _p.Note = EditedText(_p.Note, Note);
    }

    protected override Task SaveAsync() => _owner.SavePurchaseAsync(_p);
}

/// <summary>یک میله‌زنیِ مخزن.</summary>
public sealed partial class DipRowViewModel : RowViewModel
{
    private readonly TankDip _d;
    private readonly StorageSectionViewModel _owner;

    public DipRowViewModel(TankDip d, StorageSectionViewModel owner)
    {
        _d = d; _owner = owner;
        Loading = true;
        _dateShamsi = d.DateShamsi ?? ""; _measured = d.Measured; _expected = d.Expected;
        _note = d.Note ?? ""; _applyToBook = d.BookAdjust != 0m;
        Loading = false;
    }

    public TankDip Entity => _d;

    /// <summary>آبِ تهِ مخزن در همین میله‌زنی — فقط خواندنی؛ خالی یعنی آب نبود.</summary>
    public string WaterText => _d.Water > 0m ? Shamsi.Money(_d.Water) : "";

    /// <summary>«حجم در ۱۵ درجه» — خالی اگر دما ثبت نشده.</summary>
    public string At15Text => _d.Temperature is { } t
        ? Shamsi.Money(TankDipService.At15(_d.Measured, t, _d.Fuel)) + " (" + Shamsi.Money(t) + "°)"
        : "";

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private decimal _measured;
    [ObservableProperty] private decimal _expected;
    [ObservableProperty] private string _note = "";

    /// <summary>
    /// «دفتر برابر شود» — تیکِ همان کادرِ ‎dip-apply‎ی نسخهٔ وب. با زدنش،
    /// اختلافِ همین میله‌زنی در موجودیِ مخزن شمرده می‌شود.
    /// </summary>
    [ObservableProperty] private bool _applyToBook;

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnMeasuredChanged(decimal v) { Touch(); Refresh(); }
    partial void OnExpectedChanged(decimal v) { Touch(); Refresh(); }
    partial void OnNoteChanged(string v) => Touch();
    partial void OnApplyToBookChanged(bool v) { Touch(); Refresh(); }

    private void Refresh()
    {
        OnPropertyChanged(nameof(MeasuredText));
        OnPropertyChanged(nameof(ExpectedText));
        OnPropertyChanged(nameof(DiffText));
        OnPropertyChanged(nameof(BookAdjustText));
    }

    /// <summary>چقدر از این میله‌زنی واقعاً به دفتر رفت — صفر یعنی هیچ.</summary>
    public string BookAdjustText => ApplyToBook ? Shamsi.Money(Measured - Expected) : "—";

    public string MeasuredText { get => Shown(nameof(MeasuredText), Shamsi.MoneyOrBlank(Measured)); set { if (!Typed(nameof(MeasuredText), value)) return; Measured = Shamsi.Num(value); } }
    public string ExpectedText { get => Shown(nameof(ExpectedText), Shamsi.MoneyOrBlank(Expected)); set { if (!Typed(nameof(ExpectedText), value)) return; Expected = Shamsi.Num(value); } }

    /// <summary>مثبت یعنی مخزن بیشتر از دفتر دارد.</summary>
    public string DiffText => Shamsi.Money(Measured - Expected);

    protected override void Apply()
    {
        _d.DateShamsi = EditedText(_d.DateShamsi, DateShamsi); _d.Measured = Measured; _d.Expected = Expected; _d.Note = EditedText(_d.Note, Note);
        _d.BookAdjust = ApplyToBook ? Measured - Expected : 0m;
    }

    protected override Task SaveAsync() => _owner.SaveDipAsync(_d);
}

/// <summary>
/// ══ بخشِ مخزن ══════════════════════════════════════════════════════════════
/// موجودیِ مخزن، خریدهای تیل و میله‌زنی — برای پطرول و دیزل، هر کدام جدا.
/// موجودی = مجموعِ لیترِ خریدها − مجموعِ فروشِ پارچه‌های همان سوخت.
/// </summary>
public sealed partial class StorageSectionViewModel : SectionViewModel
{
    private readonly AppHost _host;

    public StorageSectionViewModel(AppHost host) : base("storage", "storage", "مخزن")

    {
        // ↓ درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = "storage";

        _host = host;
        // «📝 یادداشت این بخش» — همتای ‎.sec-note-box‎ی سایت. کلیدش همان
        // کلیدِ نسخهٔ وب است تا نوت‌های واردشده سرِ جای خودشان بنشینند.
        Notes = new SectionNotesViewModel(Id, host.SectionNotes,
            (m, ok) => host.Toast(m, ok ? ToastKind.Ok : ToastKind.Warn));
    }

    internal StorageService Calc => _host.Storage;

    public ObservableCollection<PurchaseRowViewModel> Purchases { get; } = new();
    public ObservableCollection<DipRowViewModel> Dips { get; } = new();

    // ══ پنجرهٔ کارت‌های خرید — «بی‌نهایت خرید هم باشد نباید افتی داشته باشد» ═════
    //
    //  گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۳): «مخزن‌ها هم لگ داره هم باگِ اسکرول.»
    //  ریشه ساختاری بود، نه سلیقه: هر خرید یک کارت با **هشت** کادرِ ‎.stat‎
    //  است، و فهرست با ‎ItemsControl‎ **همهٔ** خریدها را می‌ساخت. با یک خرید در
    //  هفته، پنج سال یعنی ~۱۳۰ کارت برای هر تیل — بیش از هزار کادرِ زنده با
    //  سایه، همه در درختِ دیداری، همه با هر فریمِ اسکرول. همان چاله‌ای که
    //  ‎ExcelGrid.StickyRowLimit‎ برای جدول‌ها بست، این‌جا برای کارت‌ها باز بود.
    //
    //  موجودی از جمع دقیق خریدهای قدیمی و ردیف‌های خوانده‌شده به دست می‌آید.
    //  چاپ همهٔ خریدها را از همان دفتر می‌خواند. فقط
    //     **کارت‌ها** پنجره دارند: تازه‌ترین ‎PurchasePage‎ تا، و دکمهٔ
    //     «خریدهای قدیمی‌تر» هر بار همان‌قدر دیگر می‌آورد (همان الگوی
    //     ‎ShowOlder‎ِ بک‌اپ و سطلِ زباله).
    //  ⛔ عددِ ساختاری‌اش در ‎scrollperf‎ سنجیده می‌شود: کارتِ زنده ≤ ‎PurchasePage‎
    //     در حالی که خودِ فهرست بزرگ‌تر است.
    /// <summary>چند کارتِ خرید یک‌جا ساخته می‌شود.</summary>
    public const int PurchasePage = 12;

    /// <summary>کارت‌هایی که واقعاً روی صفحه‌اند — پیشوندی از <see cref="Purchases"/>.</summary>
    public ObservableCollection<PurchaseRowViewModel> PurchaseCards { get; } = new();

    private int _purchaseLimit = PurchasePage;
    private PumpYaqobi.Services.Data.PurchaseTail _tail;
    private CancellationTokenSource? _purchaseRead;
    [ObservableProperty] private bool _readingBook;
    private (int Date, long Id) _purchaseAnchor;
    private long _bookRevision;

    /// <summary>چند خرید پشتِ دکمهٔ «قدیمی‌تر» مانده.</summary>
    public int HiddenPurchaseCount => Math.Max(0, Purchases.Count + _tail.Count - PurchaseCards.Count);
    public bool HasHiddenPurchases => HiddenPurchaseCount > 0;
    public string MorePurchasesText =>
        "⬇️ " + Shamsi.Money(Math.Min(PurchasePage, HiddenPurchaseCount)) + " خریدِ قدیمی‌تر (" +
        Shamsi.Money(HiddenPurchaseCount) + " مانده)";

    /// <summary>
    /// ‎PurchaseCards‎ را با ‎Purchases‎ هم‌گام می‌کند، بی دور ریختنِ کارت‌هایی
    /// که سرِ جایشان‌اند — ‎Reset‎ یعنی ساختنِ دوبارهٔ همهٔ کارت‌ها از صفر.
    /// </summary>
    private void SyncPurchaseCards()
    {
        var want = Purchases.Take(_purchaseLimit).ToList();
        for (var i = 0; i < want.Count; i++)
        {
            if (i < PurchaseCards.Count && ReferenceEquals(PurchaseCards[i], want[i])) continue;
            var at = PurchaseCards.IndexOf(want[i]);
            if (at >= 0) PurchaseCards.Move(at, i);
            else PurchaseCards.Insert(i, want[i]);
        }
        while (PurchaseCards.Count > want.Count) PurchaseCards.RemoveAt(PurchaseCards.Count - 1);
        OnPropertyChanged(nameof(HiddenPurchaseCount));
        OnPropertyChanged(nameof(HasHiddenPurchases));
        OnPropertyChanged(nameof(MorePurchasesText));
    }

    [RelayCommand]
    private void ShowMorePurchases()
    {
        if (_tail.Count != 0 && _purchaseLimit + PurchasePage > Purchases.Count)
        {
            if (_bookRevision != PumpYaqobi.Services.Data.DataVersion.Purchases)
            {
                _ = CrashGuard.RunAsync("خواندن دوبارهٔ خریدها", LoadAsync);
                return;
            }
            var rows = _host.StorageData.OlderPurchases(Fuel, _purchaseAnchor.Date, _purchaseAnchor.Id,
                Math.Min(_tail.Count, PurchasePage));
            if (rows.Count != Math.Min(_tail.Count, PurchasePage) ||
                _bookRevision != PumpYaqobi.Services.Data.DataVersion.Purchases)
            {
                _ = CrashGuard.RunAsync("خواندن دوبارهٔ خریدها", LoadAsync);
                return;
            }
            foreach (var p in rows)
            {
                var card = Track(new PurchaseRowViewModel(p, this));
                card.Index = _tail.Count;
                _tail = _tail.Remove(p);
                _purchaseAnchor = (p.DateKey, p.Id);
                Purchases.Add(card);
            }
        }
        _purchaseLimit += PurchasePage;
        SyncPurchaseCards();
    }

    /// <summary>
    /// ══ میله‌زنی صفحهٔ خودش را دارد ══════════════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو: «اون میله‌زنی چرا تو لیستِ خریدهای دیزل و پطرول است؟
    /// اون باید یک کادر و یک صفحهٔ جداگانه داشته باشد و این‌جا دیده نشود.»
    ///
    /// حق داشت: میله‌زنی و خرید دو کارِ جدا هستند و چسبیده به هم یک صفحهٔ بلندِ
    /// درهم می‌ساختند. حالا با دکمهٔ «📏 میله‌زنی» باز می‌شود، فهرستِ خریدها
    /// کنار می‌رود و با «بازگشت» برمی‌گردد.
    ///
    /// ⚠️ ویومدل و ویوِ جدا نساختیم: کارتِ میله‌زنی از قبل یک تکهٔ مستقل بود و
    /// همهٔ داده‌اش (‎Dips‎، ‎DipMeasured‎، ‎DipTotalCells‎…) همین‌جاست. یک
    /// صفحهٔ جدا فقط همان‌ها را از این‌جا می‌خواند — کدِ بیشتر، سودِ صفر.
    /// </summary>
    [ObservableProperty] private bool _isDipOpen;

    partial void OnIsDipOpenChanged(bool v)
    {
        OnPropertyChanged(nameof(IsBuyListVisible));
        ResumeDipTotals();
    }

    [ObservableProperty] private bool _olderDipsVisible;
    [ObservableProperty] private bool _newerDipsVisible;
    private bool PagedDips => OlderDipsVisible || NewerDipsVisible;
    private decimal _bookAdjustment;
    private (long Count, decimal Difference, decimal Applied)? _dipTotals;
    private List<double> _latestTrend = new();
    private CancellationTokenSource? _countingDips;
    private bool _away;
    private long _dipRevision;

    protected override void OnVisibilityChanged(bool shown)
    {
        _away = !shown;
        ResumeDipTotals();
    }

    private void ResumeDipTotals()
    {
        if (_away || !IsDipOpen || !PagedDips)
        {
            _countingDips?.Cancel();
            _countingDips = null;
            return;
        }
        if (_dipTotals.HasValue || _countingDips != null) return;
        var (data, fuel, ledger) = (_host.StorageData, Fuel, _host.DbPath);
        _ = CrashGuard.RunAsync("جمع میله‌زنی", async () =>
        {
            using var read = _countingDips = new CancellationTokenSource();
            try
            {
                var totals = await Task.Run(() => data.ReadDipTotals(fuel, read.Token), read.Token);
                if (read.IsCancellationRequested || fuel != Fuel || ledger != _host.DbPath) return;
                _dipTotals = totals;
                OnPropertyChanged(nameof(DipTotalCells));
            }
            catch (OperationCanceledException) when (read.IsCancellationRequested) { }
            finally { if (_countingDips == read) _countingDips = null; }
        });
    }

    private void ResetDipSummary()
    {
        _countingDips?.Cancel();
        _countingDips = null;
        _dipTotals = null;
        if (!NewerDipsVisible)
            _latestTrend = Dips.Take(30).Reverse().Select(d => (double)(d.Measured - d.Expected)).ToList();
        else
            _latestTrend = _host.StorageData.ReadDipPage(Fuel).Rows.Take(30).Reverse()
                .Select(d => (double)(d.Measured - d.Expected)).ToList();
        ResumeDipTotals();
        RefreshDipTotals();
    }

    private void SetDips(List<TankDip> rows, bool older, bool newer)
    {
        OlderDipsVisible = older;
        NewerDipsVisible = newer;
        Dips.Clear();
        foreach (var d in rows) Dips.Add(new DipRowViewModel(d, this));
    }

    [RelayCommand] private Task OlderDipsAsync() => MoveDipsAsync(false);
    [RelayCommand] private Task NewerDipsAsync() => MoveDipsAsync(true);
    private async Task MoveDipsAsync(bool newer)
    {
        if (Dips.Count == 0 || (newer ? !NewerDipsVisible : !OlderDipsVisible)) return;
        var (data, fuel, ledger) = (_host.StorageData, Fuel, _host.DbPath);
        var revision = ++_dipRevision;
        foreach (var row in Dips.ToArray()) await row.FlushAsync();
        if (revision != _dipRevision || fuel != Fuel || ledger != _host.DbPath || Dips.Count == 0) return;
        var anchor = (newer ? Dips[0] : Dips[^1]).Entity;
        var key = (anchor.DateKey, anchor.Id);
        // Do not queue a bounded interactive seek behind a full ledger scan.
        var page = await Task.Factory.StartNew(() => data.ReadDipPage(fuel, key, newer),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        if (revision != _dipRevision || fuel != Fuel || ledger != _host.DbPath || Dips.Any(d => d.IsDirty)) return;
        if (page.Rows.Count == 0) return;
        SetDips(page.Rows, newer || page.More, !newer || page.More);
        RefreshDipTotals();
    }

    /// <summary>فهرستِ خریدها فقط وقتی که میله‌زنی باز نباشد.</summary>
    public bool IsBuyListVisible => !IsDipOpen;

    [RelayCommand] private void OpenDip() => IsDipOpen = true;
    [RelayCommand] private void CloseDip() => IsDipOpen = false;

    /// <summary>
    /// ردیفِ «جمله»ی جدولِ اندازه‌گیری‌ها — شمار، جمعِ اختلاف، و آن بخشی که
    /// «دفتر برابر شود» خورده و واقعاً به دفتر رفته است.
    /// </summary>
    public IReadOnlyList<TotalCell> DipTotalCells
    {
        get
        {
            if (PagedDips && !_dipTotals.HasValue)
                return new[] { new TotalCell("اندازه‌گیری‌ها", "…", column: TotalCell.NoColumn) };
            var diff = _dipTotals?.Difference ?? Dips.Sum(d => d.Measured - d.Expected);
            var applied = _dipTotals?.Applied ?? Dips.Where(d => d.ApplyToBook).Sum(d => d.Measured - d.Expected);
            return new[]
            {
                new TotalCell("اندازه‌گیری‌ها", Shamsi.Money(_dipTotals?.Count ?? Dips.Count), column: TotalCell.NoColumn),
                new TotalCell("جمعِ اختلاف", Shamsi.Money(diff), diff < 0m ? "Pump.Danger" : "Pump.Ok", "اختلاف"),
                new TotalCell("رفته به دفتر", Shamsi.Money(applied), "Pump.Info"),
            };
        }
    }

    public void RefreshDipTotals()
    {
        OnPropertyChanged(nameof(DipTotalCells));
        OnPropertyChanged(nameof(DipTrend));
        OnPropertyChanged(nameof(HasDipTrend));
    }

    /// <summary>
    /// روندِ کسر و اضافه: اختلافِ میله با دفتر در آخرین ۳۰ میله‌زنی، از کهنه به تازه (۳.۱.۲۶۸).
    /// کمبودِ کم‌کمِ هر روز (نشت، دزدی، تبخیر) فقط در همین روند دیده می‌شود. ⚠️ فقط نمایش.
    /// </summary>
    public IReadOnlyList<double> DipTrend =>
        NewerDipsVisible ? _latestTrend : Dips.Take(30).Reverse().Select(d => (double)(d.Measured - d.Expected)).ToList();

    public bool HasDipTrend => NewerDipsVisible ? _latestTrend.Count >= 2 : Dips.Count >= 2;

    /// <summary>آبِ تهِ مخزن (لیتر) — کادرِ کنارِ لیترِ میله‌زنی؛ خالی یعنی آب نبود.</summary>
    [ObservableProperty] private string _dipWater = "";

    /// <summary>دمای تیل (°C) — اختیاری؛ فقط برای «حجم در ۱۵ درجه».</summary>
    [ObservableProperty] private string _dipTemp = "";

    public string DipAt15Text =>
        Shamsi.Num(DipMeasured) is var m && m > 0m && DipTemp.Trim().Length > 0 && Shamsi.IsReadable(DipTemp)
            ? "🌡️ در ۱۵ درجه: " + Shamsi.Money(TankDipService.At15(m, Shamsi.Num(DipTemp), Fuel)) + " لیتر"
            : "";

    partial void OnDipTempChanged(string v) => OnPropertyChanged(nameof(DipAt15Text));

    [ObservableProperty] private bool _isDiesel;
    [ObservableProperty] private string _current = "";
    [ObservableProperty] private string _totalIn = "";
    [ObservableProperty] private string _totalOut = "";
    [ObservableProperty] private string _totalAfn = "";
    [ObservableProperty] private string _totalUsd = "";
    [ObservableProperty] private string _perLiter = "";
    [ObservableProperty] private string _lastBuyDate = "—";
    [ObservableProperty] private bool _isLow;

    /// <summary>«موجودی حدودِ N روز بس است» — خالی یعنی دادهٔ کافی نیست (۳.۱.۲۶۸).</summary>
    [ObservableProperty] private string _forecastText = "";

    /// <summary>
    /// پیش‌بینیِ تمام شدن از میانگینِ فروشِ آخرین ۱۴ روزِ پارچه‌دار. ⚠️ فقط نمایش —
    /// هیچ عددِ مخزن یا هشدارِ آستانه عوض نمی‌شود.
    /// </summary>
    public static string Forecast(decimal stock, decimal avgDaily)
    {
        if (avgDaily <= 0m || stock <= 0m) return "";
        var days = stock / avgDaily;
        var avg = Shamsi.Money(Math.Round(avgDaily, 0, MidpointRounding.AwayFromZero));
        var d = days < 1m ? "کمتر از یک روز" : $"حدودِ {Shamsi.Money(Math.Floor(days))} روز";
        var order = days <= 3m ? " — ⚠️ وقتِ سفارش است" : "";
        return $"📈 میانگینِ فروشِ روزانه {avg} لیتر ⇐ موجودی {d} بس است{order}";
    }
    [ObservableProperty] private string _capacity = "";

    /// <summary>
    /// آستانهٔ هشدارِ کمبودِ مخزن (لیتر) — از «تنظیمات» به این‌جا آمد
    /// (خواستهٔ ۱۴۰۵/۰۶/۲۸: تنظیمات فقط سه صفحه). همان کلیدِ همیشگی
    /// (‎lowStockThreshold‎) است و داشبورد و عکسِ ایستگاه هم از همان
    /// می‌خوانند، پس جایش عوض شد نه معنایش.
    /// </summary>
    [ObservableProperty] private string _lowStock = "";
    [ObservableProperty] private double _fillPercent;
    [ObservableProperty] private string _fillText = "0%";
    [ObservableProperty] private string _thresholdText = "";
    /// <summary>آستانهٔ هشدار به درصدِ ظرفیت — خطِ سرخِ نقطه‌چینِ روی نقشهٔ مخزن (‎TankGauge‎).</summary>
    [ObservableProperty] private double _thresholdPercent;

    // ── میله‌زنی: محاسبهٔ زنده ─────────────────────────────────────────────
    /// <summary>لیترِ میله‌زنیِ در حالِ تایپ — هنوز ثبت نشده.</summary>
    [ObservableProperty] private string _dipMeasured = "";

    /// <summary>«دفتر برابرِ عددِ واقعی شود» — تیکِ ‎dip-apply‎ی نسخهٔ وب.</summary>
    [ObservableProperty] private bool _dipApplyToBook;

    [ObservableProperty] private string _tankBookText = "—";
    [ObservableProperty] private string _tankCapacityText = "—";
    [ObservableProperty] private string _dipPercentText = "—";
    [ObservableProperty] private string _dipEmptyText = "—";
    [ObservableProperty] private string _dipDiffText = "—";
    [ObservableProperty] private string _dipDiffBrushKey = "Pump.Text";
    [ObservableProperty] private string _dipWarnText = "";
    [ObservableProperty] private bool _dipWarnVisible;
    [ObservableProperty] private bool _dipHasValue;

    /// <summary>موجودیِ دفتریِ همین لحظه — پایهٔ «اختلاف با دفتر».</summary>
    private decimal _bookNow;

    /// <summary>آخرین حسابِ مخزن — ورقِ PDF از همین برداشته می‌شود تا عددهای
    /// ورق مو‌به‌مو همان چیزی باشند که همان لحظه روی صفحه است.</summary>
    private TankState _tank;

    public FuelType Fuel => IsDiesel ? FuelType.Diesel : FuelType.Petrol;
    public string FuelLabel => IsDiesel ? "دیزل" : "پطرول";
    public string TankTitle => (IsDiesel ? "🟤 مخزن " : "⛽ مخزن ") + FuelLabel;
    public string CurrentTitle => "موجودی فعلی مخزن (" + FuelLabel + ")";
    public string MoneyTitle => "💰 خلاصه پول‌ها — " + FuelLabel;
    public string AddBuyText => "➕ ثبت خرید " + FuelLabel;
    public string PdfText => "📄 PDF مخزن " + FuelLabel;
    public string FuelToggleText => IsDiesel ? "⛽ رفتن به مخزن پطرول" : "🟤 رفتن به مخزن دیزل";
    public string StateText => IsLow ? "کمبودِ موجودی" : "موجودی کافی";

    // ══ پنجرهٔ «ثبت خرید» — ‎#addPurchaseModal‎ ══════════════════════════════
    //
    // گزارشِ صاحب ریپو: «خریدهای دیزل و پطرول این مدلی صفحهٔ نسبتاً کوچک
    // می‌آید و ثبت می‌کند، نه آن مدل.»
    //
    // تا دیروز دکمهٔ «ثبت خرید» یک ردیفِ خالی به فهرست می‌افزود و کاربر باید
    // همان‌جا میانِ نُه کادر پرش می‌کرد — یعنی خریدِ نصفه‌کاره هم ذخیره شده
    // بود. حالا مثلِ سایت یک پنجرهٔ کوچک باز می‌شود، همان‌جا زنده حساب
    // می‌کند؛ وزن و ثقلت لازم‌اند و قیمت و نرخ از ۱۴۰۵/۰۷/۱۶ اختیاری (بعداً با ✏️).
    [ObservableProperty] private bool _buyOpen;
    [ObservableProperty] private string _buyDate = "";
    [ObservableProperty] private string _buySeller = "";
    /// <summary>
    /// وزن به <b>کیلو</b> — همان ‎pu-kg‎ی سایت و همان چیزی که کاربر واقعاً
    /// می‌نویسد. ⛔ از ۳.۱.۱۰۶ تا ۳.۱.۱۶۳ این کادر «وزن (تن)» بود و عدد را
    /// × ۱۰۰۰ می‌کرد؛ کاربر کیلو می‌نوشت و هر خرید هزار برابر ثبت می‌شد
    /// (گزارشِ صاحب ریپو، ۱۴۰۵/۰۷/۱۳: «وزن ۱۰۰۰ ⇒ ۱٬۰۰۰٫۰۰۰ تن»). تن همان
    /// لحظه زیرِ فرم نوشته می‌شود.
    /// </summary>
    [ObservableProperty] private string _buyKg = "";
    [ObservableProperty] private string _buyDensity = "";
    [ObservableProperty] private string _buyPriceTon = "";
    [ObservableProperty] private string _buyUsdRate = "";
    [ObservableProperty] private string _buyNote = "";

    [ObservableProperty] private string _buyTonText = "—";
    [ObservableProperty] private string _buyLitersText = "—";
    [ObservableProperty] private string _buyUsdText = "—";
    [ObservableProperty] private string _buyAfnText = "—";
    [ObservableProperty] private string _buyPerLiterText = "—";

    /// <summary>
    /// خریدی که همین حالا در فرم ویرایش می‌شود (✏️)؛ ‎null‎ ⇒ خریدِ تازه.
    ///
    /// خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۶): «بعد از ثبت هم بشه ویرایشش کرد… شاید
    /// همون موقع یادشون نباشه یا شرکت نگفته باشه… پایینش که لیست است یک قلم
    /// بزار». ⛔ همان فرم، همان حساب — نه فرمِ دوم.
    /// </summary>
    private PurchaseRowViewModel? _editing;
    public bool BuyEditing => _editing is not null;

    public string BuyTitle => _editing is { } e
        ? "✏️ ویرایش " + e.HeadText + (IsDiesel ? " — دیزل" : " — پطرول")
        : IsDiesel ? "🟤 ثبت خرید دیزل" : "🛢️ ثبت خرید پطرول";

    /// <summary>کادرهای اختیاری — تا قیمت نوشته نشده، دیده شود که بعداً هم می‌شود.</summary>
    public const string OptionalHint = "اختیاری — بعداً هم با ✏️ نوشته می‌شود";

    partial void OnBuyKgChanged(string v) => CalcBuy();
    partial void OnBuyDensityChanged(string v) => CalcBuy();
    partial void OnBuyPriceTonChanged(string v) => CalcBuy();
    partial void OnBuyUsdRateChanged(string v) => CalcBuy();

    /// <summary>
    /// ‎calcPurchase()‎ — مو‌به‌مو، بی یک ذره تفاوت:
    ///
    ///     تن     = کیلو ÷ ۱۰۰۰
    ///     لیتر   = کیلو ÷ ثقلت
    ///     دالر   = تن × فیِ تن
    ///     افغانی = دالر × نرخِ دالر
    ///     فی‌لیتر = افغانی ÷ لیتر
    ///
    /// و همان گِردکردن‌های نمایشیِ سایت: تن سه رقم، لیتر گِرد، دالر دو رقم،
    /// افغانی گِرد، فی‌لیتر یک رقم.
    /// </summary>
    private void CalcBuy()
    {
        var n = Calc.Compute(KgOf(BuyKg), DensityInput.Parse(BuyDensity),
                             Shamsi.Num(BuyPriceTon), Shamsi.Num(BuyUsdRate));

        BuyTonText = n.Ton == 0m ? "—" : Shamsi.Money(Math.Round(n.Ton, 3)) + " تن";
        BuyLitersText = n.Liters == 0m ? "—"
            : Shamsi.Money(Math.Round(n.Liters, 0, MidpointRounding.AwayFromZero)) + " لیتر";
        BuyUsdText = n.TotalUsd == 0m ? "—" : Shamsi.Money(Math.Round(n.TotalUsd, 2), 2) + " $";
        BuyAfnText = n.TotalAfn == 0m ? "—"
            : Shamsi.Money(Math.Round(n.TotalAfn, 0, MidpointRounding.AwayFromZero)) + " افغانی";
        BuyPerLiterText = n.PerLiter == 0m ? "—"
            : Shamsi.Money(Math.Round(n.PerLiter, 1), 1) + " افغانی";
    }

    /// <summary>کادرِ وزن ⇒ کیلو. ⛔ ضربی در کار نیست — کادر خودش کیلوست.</summary>
    public static decimal KgOf(string kg) => Math.Round(Shamsi.Num(kg), 3);

    /// <summary>«➕ ثبت خرید …» — ‎openAddPurchase(fuelType)‎: فرم خالی، تاریخِ امروز.</summary>
    [RelayCommand]
    private void OpenBuy()
    {
        _editing = null;
        BuyDate = Shamsi.Today();
        BuySeller = ""; BuyKg = ""; BuyDensity = ""; BuyPriceTon = ""; BuyUsdRate = ""; BuyNote = "";
        CalcBuy();
        OnPropertyChanged(nameof(BuyTitle));
        OnPropertyChanged(nameof(BuyEditing));
        BuyOpen = true;
    }

    /// <summary>
    /// ✏️ روی کارتِ یک خرید ⇒ همان فرم، پر از عددهای همان خرید. خانهٔ صفر
    /// (قیمت یا نرخی که ننوشته بودند) خالی نشان داده می‌شود تا همان‌جا نوشته شود.
    /// </summary>
    [RelayCommand]
    private void EditPurchase(PurchaseRowViewModel? row)
    {
        if (row is null) return;
        _editing = row;
        var p = row.Entity;
        BuyDate = p.DateShamsi ?? "";
        BuySeller = p.Seller ?? "";
        BuyKg = Plain(p.Kg); BuyDensity = Plain(p.Density);
        BuyPriceTon = Plain(p.PriceTon); BuyUsdRate = Plain(p.UsdRate);
        BuyNote = p.Note ?? "";
        CalcBuy();
        OnPropertyChanged(nameof(BuyTitle));
        OnPropertyChanged(nameof(BuyEditing));
        BuyOpen = true;
    }

    /// <summary>عدد برای کادرِ تایپ: بی جداکنندهٔ هزار، صفر ⇒ خالی.</summary>
    private static string Plain(decimal v) =>
        v == 0m ? "" : v.ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture);

    [RelayCommand]
    private void CancelBuy()
    {
        BuyOpen = false;
        _editing = null;
    }

    /// <summary>
    /// «✔ ذخیره» — ‎confirmAddPurchase()‎، و همان برای ویرایش (✏️).
    ///
    /// ⛔ از ۱۴۰۵/۰۷/۱۶ فقط <b>وزن و ثقلت</b> لازم‌اند — همان دو عددی که لیتر و
    /// موجودیِ مخزن از آن‌ها می‌آید. قیمتِ هر تن و نرخِ دالر اختیاری‌اند (خواستهٔ
    /// صاحب ریپو: «اگه کسی نرخ دالر یا قیمت هر تن رو نزد اجباری نباشه… شاید
    /// شرکت نگفته باشه») و بعداً با ✏️ نوشته می‌شوند؛ ردیفِ حسابِ شرکت همان
    /// لحظه با آن‌ها به‌روز می‌شود (‎UpdatePurchaseAsync‎).
    ///
    /// ⚠️ خریدِ بی‌ثقلت «لیتر»ش صفر است و موجودی را خراب می‌کند؛ برای همین آن
    /// یکی اختیاری نشد.
    /// </summary>
    [RelayCommand]
    private Task SaveBuyAsync() => CrashGuard.RunAsync("ثبت خرید", async () =>
    {
        //  ⛔ عددِ ناخوانا صفر نشود (شورا، بندِ ۱)
        if (Shamsi.FirstUnreadable(("وزن", BuyKg), ("ثقلت", BuyDensity), ("قیمت هر تن", BuyPriceTon), ("نرخ دالر", BuyUsdRate)) is { } bad) { _host.Toast("«" + bad + "» عدد نیست — ذخیره نشد.", ToastKind.Warn); return; }
        var kg = KgOf(BuyKg);
        var density = DensityInput.Parse(BuyDensity);   //  «0730» ⇐ ۰٫۷۳۰ (۱۴۰۵/۰۷/۱۷)
        var priceTon = Math.Max(0m, Shamsi.Num(BuyPriceTon));
        var usdRate = Math.Max(0m, Shamsi.Num(BuyUsdRate));

        if (kg <= 0m || density <= 0m)
        {
            _host.Toast(kg <= 0m ? "وزن (کیلو) را بنویسید — قیمت و نرخ اختیاری‌اند"
                                 : "ثقلت را بنویسید — قیمت و نرخ اختیاری‌اند", ToastKind.Error);
            return;
        }

        var seller = BuySeller.Trim();
        var date = BuyDate.Trim().Length > 0 ? BuyDate.Trim() : Shamsi.Today();
        var missing = priceTon <= 0m || usdRate <= 0m;

        if (_editing is { } row)
        {
            var e = row.Entity;
            e.DateShamsi = date; e.Seller = seller;
            e.Kg = kg; e.Density = density; e.PriceTon = priceTon; e.UsdRate = usdRate;
            e.Note = BuyNote.Trim();
            await _host.StorageData.UpdatePurchaseAsync(e);
            BuyOpen = false;
            _editing = null;
            row.Resync();
            await RecalcAsync();
            _host.Toast("✅ خرید ویرایش شد" + (seller.Length > 0 ? " — حسابِ شرکت هم به‌روز شد" : "")
                        + (missing ? " · قیمت یا نرخ هنوز خالی است" : ""), ToastKind.Ok);
            return;
        }

        var p = new FuelPurchase
        {
            Fuel = Fuel,
            DateShamsi = date,
            Seller = seller,
            Kg = kg, Density = density, PriceTon = priceTon, UsdRate = usdRate,
            Note = BuyNote.Trim(),
        };
        await _host.StorageData.AddPurchaseAsync(p);

        BuyOpen = false;
        await ReloadAsync();
        _host.Toast("✅ خرید ثبت شد"
            + (seller.Length > 0 ? " — در حساب شرکت هم اضافه شد"
               : missing ? "" : " — فایده فی لیتر آپدیت شد")
            + (missing ? " · قیمت یا نرخ را بعداً با ✏️ بنویسید" : ""), ToastKind.Ok);
    });

    /// <summary>ظرفیتِ مخزن — تنظیمی است و روی نوارِ پرشدگی اثر می‌گذارد.</summary>
    /// <summary>تا خواندنِ اولِ تنظیمات تمام نشده، تایپِ ساختگی ذخیره نشود.</summary>
    private bool _ready;

    private string CapacityKey => IsDiesel ? "tankCapacity_diesel" : "tankCapacity_petrol";

    partial void OnIsDieselChanged(bool v)
    {
        foreach (var n in new[] { nameof(FuelLabel), nameof(TankTitle), nameof(CurrentTitle),
                                  nameof(MoneyTitle), nameof(AddBuyText), nameof(PdfText),
                                  nameof(FuelToggleText), nameof(BuyTitle) })
            OnPropertyChanged(n);
        _ = Services.CrashGuard.RunAsync("خواندنِ مخزن", LoadAsync);
    }

    partial void OnCapacityChanged(string v)
    {
        if (!_ready) return;
        _host.Settings.Set(CapacityKey, Shamsi.Num(v));
        _ = RecalcAsync();
    }

    partial void OnLowStockChanged(string v)
    {
        if (!_ready) return;
        _host.Settings.Set(PumpYaqobi.Services.Data.SettingsService.LowStockThreshold, Shamsi.Num(v));
        _ = RecalcAsync();
    }

    partial void OnIsLowChanged(bool v) => OnPropertyChanged(nameof(StateText));

    partial void OnDipMeasuredChanged(string v) { RefreshDip(); OnPropertyChanged(nameof(DipAt15Text)); }

    /// <summary>
    /// ‎dipLiveCalc‎ — همان چهار عددی که نسخهٔ وب هنگام تایپ نشان می‌داد:
    /// درصدِ پر بودن، فضای خالی (= چقدر از تانکر می‌شود گرفت)، اختلاف با دفتر،
    /// و هشدارِ «از حدِ مجاز گذشت».
    ///
    /// ⚠️ این‌جا هیچ چیزی ذخیره نمی‌شود؛ فقط حساب می‌شود. ثبت با دکمهٔ
    /// «میله‌زنیِ تازه» است.
    /// </summary>
    private void RefreshDip()
    {
        var t = _host.TankDip.Info(Fuel, _bookNow, Shamsi.Num(Capacity),
            _host.Settings.GetDecimal(
                PumpYaqobi.Services.Data.SettingsService.LowStockThreshold, 1000m));

        TankBookText = Shamsi.Money(Math.Round(t.Book, 0, MidpointRounding.AwayFromZero)) + " لیتر";
        TankCapacityText = Shamsi.Money(Math.Round(t.Capacity, 0, MidpointRounding.AwayFromZero))
                         + " لیتر" + (t.CapacityDefined ? "" : " (پیش‌فرض)");

        var measured = Shamsi.Num(DipMeasured);
        DipHasValue = measured > 0m;
        if (!DipHasValue)
        {
            DipPercentText = DipEmptyText = DipDiffText = "—";
            DipDiffBrushKey = "Pump.Text";
            DipWarnVisible = false;
            return;
        }

        var c = _host.TankDip.Calc(t, measured);
        DipPercentText = Shamsi.Money(Math.Round(c.Percent, 0, MidpointRounding.AwayFromZero)) + "٪";
        DipEmptyText = Shamsi.Money(Math.Round(c.Empty, 0, MidpointRounding.AwayFromZero)) + " لیتر";
        DipDiffText = (c.Diff > 0m ? "+" : "") + Shamsi.Money(c.Diff) + " لیتر";
        DipDiffBrushKey = c.Diff < 0m ? "Pump.Danger" : "Pump.Ok";
        DipWarnVisible = c.Over;
        DipWarnText = c.Over
            ? "🚨 اختلافِ " + Shamsi.Money(Math.Abs(c.Diff)) + " لیتر از حدِ مجاز ("
              + Shamsi.Money(c.Allowed) + " لیتر) بیشتر است — احتمالِ نشتی، دزدی یا خطای ثبت."
            : "";
    }

    [RelayCommand]
    private void ToggleFuel() => IsDiesel = !IsDiesel;

    /// <summary>‎pdfStorage(fuelType)‎ — ورقِ همان مخزنی که باز است.</summary>
    [RelayCommand]
    private async Task PdfAsync()
    {
        if (_purchaseRead != null) return;
        if (_tail.Count != 0 && _bookRevision != PumpYaqobi.Services.Data.DataVersion.Purchases)
        {
            var ledger = _host.DbPath;
            var fuel = Fuel;
            await LoadAsync();
            if (ledger != _host.DbPath || fuel != Fuel || _purchaseRead != null ||
                _bookRevision != PumpYaqobi.Services.Data.DataVersion.Purchases) return;
        }
        IReadOnlyCollection<FuelPurchase> buys = _tail.Count == 0
            ? Purchases.Select(p => p.Entity).ToList()
            : _host.StorageData.ReportPurchases(Fuel, Purchases.Count + _tail.Count, _bookRevision);
        var input = new StorageReportInput(Fuel, buys, _tank, DocDates.Line());
        await Documents.ShowAsync(() => new StorageReport(input, Calc), "مخزن " + FuelLabel);
    }

    protected override async Task LoadAsync()
    {
        _soldCache = null;   // تیلِ دیگر ⇒ فروشِ دیگر؛ تا حسابِ کاملِ بعدی از دیتابیس
        ++_dipRevision;
        _countingDips?.Cancel();
        _purchaseRead?.Cancel();
        using var read = _purchaseRead = new CancellationTokenSource();
        ReadingBook = true;
        var (service, fuel, ledger) = (_host.StorageData, Fuel, _host.DbPath);
        var revision = PumpYaqobi.Services.Data.DataVersion.Purchases;
        PumpYaqobi.Services.Data.PurchaseBook book;
        try
        {
            book = new System.IO.FileInfo(ledger).Length >= 32L * 1024 * 1024
                ? await Task.Run(() => service.ReadPurchaseBook(fuel, read.Token), read.Token)
                : service.ReadPurchaseBook(fuel, read.Token);
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested) { return; }
        finally
        {
            if (_purchaseRead == read) { _purchaseRead = null; ReadingBook = false; }
        }
        if (read.IsCancellationRequested || ledger != _host.DbPath || fuel != Fuel) return;
        var buys = book.Head;
        _bookRevision = revision;
        _tail = book.Tail;
        _purchaseAnchor = buys.Count == 0 ? default : (buys[^1].DateKey, buys[^1].Id);
        Purchases.Clear();
        foreach (var p in buys) Purchases.Add(Track(new PurchaseRowViewModel(p, this)));

        for (var i = 0; i < Purchases.Count; i++) Purchases[i].Index = Purchases.Count + _tail.Count - i;
        //  تیلِ دیگر یا خواندنِ دوباره ⇒ پنجره از سر: تازه‌ترین‌ها
        _purchaseLimit = PurchasePage;
        SyncPurchaseCards();

        var dips = service.ReadDipPage(fuel);
        SetDips(dips.Rows, dips.More, false);
        ResetDipSummary();

        //  ⛔ پر کردنِ کادرها چیزی روی تنظیمات نمی‌نویسد (۱۴۰۵/۰۷/۱۶) — پیش از این
        //  نخستین باز شدنِ «مخزن» ظرفیتِ پیش‌فرضِ ۱۰٬۰۰۰ را ذخیره می‌کرد (و اجازهٔ
        //  تنظیمات می‌خواست)، پس ظرفیتی که داشبورد از موجودی می‌سازد دیگر هرگز به کار نمی‌رفت.
        _ready = false;
        Capacity = Shamsi.Money(DashboardService.TankCapacity(_host.Settings.GetDecimal(CapacityKey, 0m)));
        LowStock = Shamsi.Money(_host.Settings.GetDecimal(
            PumpYaqobi.Services.Data.SettingsService.LowStockThreshold, 1000m));
        _ready = true;
        await RecalcAsync();
    }

    /// <summary>
    /// ⛔ پارچهٔ تازه موجودیِ مخزن را کم می‌کند؛ بی این، مخزن تا عوض شدنِ تیل
    /// موجودیِ پیشین را نشان می‌داد. فقط همان جمعِ فروش خوانده می‌شود
    /// (‎RecalcAsync‎)، با ترمزِ ‎Version‎.
    /// </summary>
    public override bool ActivationRepeatsLoad => true;

    public override bool ActivationOnlyReadsDb => true;

    public override Task OnActivatedAsync() => IsLoaded ? RecalcAsync() : Task.CompletedTask;

    private PurchaseRowViewModel Track(PurchaseRowViewModel r)
    {
        r.Recalculated += RecalcTyping;
        return r;
    }

    //  ══ تایپ در جدولِ خرید کند بود (۱۴۰۵/۰۷/۲۰) ════════════════════════════
    //  گزارشِ صاحب ریپو: «نوشتن توی ستون‌های جدول در یک بخش کند بود.» ریشه:
    //  هر کلید در خانهٔ خرید ‎RecalcAsync‎ی کامل می‌زد — جمعِ فروشِ همهٔ
    //  پارچه‌ها، میانگینِ فروش (دو دستور)، فیِ لیتر و مخزن‌های شماره‌دار، یعنی
    //  چند دستورِ SQLite روی نخِ رابط **برای هر حرف**. همان حسابِ کامل پس از
    //  ذخیرهٔ ردیف (‎SavePurchaseAsync‎، ۱۵۰ میلی‌ثانیه پس از آخرین کلید) دوباره
    //  می‌دود، پس این‌جا فقط حسابِ حافظه‌ای می‌ماند: همان ‎Calc.Tank‎ با همان
    //  فروشِ پارچه‌ها که آخرین حسابِ کامل خوانده بود — عددها همان لحظه درست‌اند.
    //  ⛔ هیچ حسابی عوض نشد؛ فقط خواندنِ تکراریِ دیتابیس در میانهٔ تایپ رفت.
    private decimal? _soldCache;
    private decimal _avgCache;

    private void RecalcTyping()
    {
        if (_soldCache is not { } sold) { _ = RecalcAsync(); return; }
        ShowTank(sold, _avgCache);
    }

    private int _tankRequest;

    private async Task RecalcAsync()
    {
        var request = ++_tankRequest;
        var storage = _host.StorageData;
        var selected = Fuel;
        var path = _host.DbPath;
        bool Stale() => request != _tankRequest || selected != Fuel || path != _host.DbPath ||
                        !ReferenceEquals(storage, _host.StorageData);
        // ⛔ فقط ستونِ ‎Sale‎ — نه کلِ پارچه‌های پنج سال با هر دو شیفت (۱۴۰۵/۰۷/۱۳).
        //  این تابع با هر باز شدنِ بخش **و هر ویرایشِ هر خرید** می‌دود.
        if (PagedDips)
        {
            var adjustment = await Task.Run(() => storage.DipAdjustment(selected));
            if (Stale()) return;
            _bookAdjustment = adjustment;
        }
        var (sold, avg) = await Task.Run(async () =>
            (storage.SoldLiters(selected), await storage.AvgDailySaleAsync(selected)));
        if (Stale()) return;
        _soldCache = sold;
        _avgCache = avg;
        ShowTank(sold, avg);

        // فیِ لیترِ خرید و تاریخِ آخرین خرید — همان دو عددِ «خلاصه پول‌ها». فی = همان خریدی
        // که الان از مخزن کشیده می‌شود (‎RefreshBuyPerLiterAsync‎، ۱۴۰۵/۰۷/۲۲)
        await storage.RefreshBuyPerLiterAsync(selected);
        if (Stale()) return;
        PerLiter = Shamsi.Money(Math.Round(
            _host.Settings.GetDecimal(Fuel == FuelType.Diesel
                ? PumpYaqobi.Services.Data.SettingsService.BuyPerLiterDiesel
                : PumpYaqobi.Services.Data.SettingsService.BuyPerLiterPetrol), 1));

        //  مخزن‌های شماره‌دار همان موجودی را تقسیم می‌کنند — پس با هر بار حساب، آن‌ها هم
        await LoadTanksAsync();
    }

    /// <summary>بخشِ حافظه‌ایِ حساب — بی هیچ دستورِ دیتابیس (‎RecalcTyping‎).</summary>
    private void ShowTank(decimal sold, decimal avg)
    {
        var threshold = _host.Settings.GetDecimal(
            PumpYaqobi.Services.Data.SettingsService.LowStockThreshold, 1000m);
        // میله‌زنی‌ها هم به موجودی می‌رسند: «برابر کردنِ دفتر با عددِ واقعی»
        IEnumerable<TankDip> adjustments = PagedDips
            ? new[] { new TankDip { BookAdjust = _bookAdjustment } }
            : Dips.Select(d => d.Entity);
        var t = _tail.Count == 0
            ? Calc.Tank(Purchases.Select(p => p.Entity), sold, threshold, adjustments)
            : Calc.Tank(_tail.WithHead(Purchases.Select(p => p.Entity)), sold, threshold, adjustments);

        Current = Shamsi.Money(Math.Round(t.Display, 0, MidpointRounding.AwayFromZero));
        TotalIn = Shamsi.Money(Math.Round(t.In, 0, MidpointRounding.AwayFromZero));
        TotalOut = Shamsi.Money(Math.Round(t.Out, 0, MidpointRounding.AwayFromZero));
        TotalAfn = Shamsi.Money(Math.Round(t.TotalAfn, 0, MidpointRounding.AwayFromZero));
        TotalUsd = Shamsi.Money(Math.Round(t.TotalUsd, 2));
        IsLow = t.IsLow;
        ThresholdText = "حد هشدار: " + Shamsi.Money(threshold) + " لیتر";
        ForecastText = Forecast(t.Display, avg);
        var last = Purchases.FirstOrDefault();
        LastBuyDate = last?.DateShamsi ?? "—";

        // نقشهٔ مخزن: نسبتِ موجودی به ظرفیت، سقفِ صد درصد — و آستانه روی همان محور
        var cap = Shamsi.Num(Capacity);
        FillPercent = cap > 0m ? (double)Math.Min(100m, Math.Max(0m, t.Display / cap * 100m)) : 0;
        ThresholdPercent = cap > 0m ? (double)Math.Min(100m, Math.Max(0m, threshold / cap * 100m)) : 0;
        //  یک رقمِ اعشار، مثلِ تصویرِ مرجع («58.9%»)؛ صدِ کامل همان «100%» می‌ماند
        FillText = FillPercent.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";

        // موجودیِ دفتری برای میله‌زنی — همان ‎book‎ی ‎__tankInfo‎ که از
        // ‎_fuelStock‎ می‌آید (خرید − فروش + اصلاحِ میله‌زنی‌های پیشین).
        _bookNow = t.Current;
        _tank = t;
        RefreshDip();
    }

    public async Task SavePurchaseAsync(FuelPurchase p)
    {
        await _host.StorageData.UpdatePurchaseAsync(p);
        await RecalcAsync();
    }

    /// <summary>
    /// ⛔ ویرایشِ میله‌زنیِ ثبت‌شده («دفتر برابر شود» یا لیترِ اندازه‌گیری) موجودیِ دفتر را
    /// عوض می‌کند — همان‌جا از نو، وگرنه میله‌زنیِ بعدی اختلافش را با دفترِ کهنه می‌سنجید
    /// و کم‌آمدِ دروغ برای همیشه ذخیره می‌شد (۱۴۰۵/۰۷/۲۸).
    /// </summary>
    public async Task SaveDipAsync(TankDip d)
    {
        await _host.StorageData.SaveDipAsync(d);
        ResetDipSummary();
        await RecalcAsync();
    }

    // دکمهٔ «ثبت خرید» حالا ‎OpenBuy‎ است (پنجرهٔ کوچک)، نه ساختنِ ردیفِ خالی.

    

    /// <summary>
    /// ‎deletePurchase(id)‎ — با همان پرسشِ «مطمئنی؟»ی سایت.
    ///
    /// ⚠️ حذفِ خرید، ردیفِ حسابِ شرکت را دست نمی‌زند (خواستهٔ صریحِ صاحب ریپو:
    /// این دو حذف از هم جدا شدند) — همان کاری که ‎DeleteRowAsync‎ توضیح داده.
    /// </summary>
    [RelayCommand]
    private Task DeletePurchaseAsync(PurchaseRowViewModel? row) =>
        CrashGuard.RunAsync("حذف خرید", async () =>
        {
            if (row is null) return;
            if (!await Dialogs.ConfirmAsync("حذف خرید",
                    "این خرید از مخزن حذف شود؟ (ردیفِ حسابِ شرکت دست نمی‌خورد)")) return;
            await row.RetireWhileAsync(() => _host.StorageData.DeletePurchaseAsync(row.Entity.Id));
            Purchases.Remove(row);
            SyncPurchaseCards();
            await RecalcAsync();
            _host.Toast("🗑️ خرید حذف شد", ToastKind.Warn);
        });

    /// <summary>
    /// ‎confirmTankDip‎ — ثبتِ میله‌زنی با همان عددی که کاربر تایپ کرده.
    ///
    /// ⚠️ «دفتری» از خودِ برنامه پر می‌شود، نه دستِ کاربر: اختلاف فقط وقتی
    /// معنی دارد که با موجودیِ همان لحظه سنجیده شود. پیش از این ستونِ دفتری
    /// صفر می‌ماند و هر میله‌زنی «اختلافِ کلِ مخزن» نشان می‌داد.
    /// </summary>
    [RelayCommand]
    private async Task AddDipAsync()
    {
        var measured = Shamsi.Num(DipMeasured);
        if (measured <= 0m) { _host.Toast("لیتر میله‌زنی را بنویسید", ToastKind.Error); return; }

        var expected = Math.Round(_bookNow, 0, MidpointRounding.AwayFromZero);
        var diff = TankDipService.JsRound(measured - _bookNow);

        var water = Math.Max(0m, Shamsi.Num(DipWater));
        var d = new TankDip
        {
            Fuel = Fuel, DateShamsi = Shamsi.Today(),
            Measured = measured, Expected = expected,
            BookAdjust = DipApplyToBook ? diff : 0m,
            Water = water,
            Temperature = DipTemp.Trim().Length > 0 && Shamsi.IsReadable(DipTemp) ? Shamsi.Num(DipTemp) : null,
        };
        await _host.StorageData.SaveDipAsync(d);
        ++_dipRevision;
        if (PagedDips || Dips.Count >= PumpYaqobi.Services.Data.StorageDataService.DipPageSize)
        {
            foreach (var row in Dips.ToArray()) await row.FlushAsync();
            var page = _host.StorageData.ReadDipPage(Fuel);
            SetDips(page.Rows, page.More, false);
        }
        else Dips.Insert(0, new DipRowViewModel(d, this));

        _host.Toast(diff < 0m
            ? "⚠️ " + Shamsi.Money(-diff) + " لیتر کم‌آمد نسبت به دفتر"
              + (DipApplyToBook ? " — دفتر برابر شد" : "")
            : "✅ ثبت شد — فرق: " + Shamsi.Money(diff) + " لیتر"
              + (DipApplyToBook ? " — دفتر برابر شد" : ""),
            diff < 0m ? ToastKind.Warn : ToastKind.Ok);

        if (water > 0m)
            _host.Toast("💧 " + Shamsi.Money(water) + " لیتر آب تهِ مخزن — پیش از فروش تخلیه کنید", ToastKind.Warn);
        DipMeasured = "";
        DipWater = "";
        DipTemp = "";
        ResetDipSummary();
        await RecalcAsync();
    }

    /// <summary>حذفِ میله‌زنی — اصلاحِ دفترش هم با خودش برمی‌گردد.</summary>
    [RelayCommand]
    private async Task DeleteDipAsync(DipRowViewModel? row)
    {
        if (row is null) return;
        await row.RetireWhileAsync(() => _host.Tools.DeleteDipAsync(row.Entity.Id));
        ++_dipRevision;
        Dips.Remove(row);
        if (PagedDips && Dips.Count == 0)
        {
            var page = _host.StorageData.ReadDipPage(Fuel);
            SetDips(page.Rows, page.More, false);
        }
        ResetDipSummary();
        await RecalcAsync();
    }
}
