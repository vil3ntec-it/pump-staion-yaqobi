using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>
/// یک ردیفِ «مقایسهٔ نرخ» — رونوشتِ ‎_plInvView(v)‎ی نسخهٔ وب، خط به خط.
///
/// ⚠️ این‌جا هیچ عددی ساخته نمی‌شود: هر دو نرخ از قبل روی خودِ فاکتور قفل
/// شده‌اند (‎RateOnCreate‎ و ‎RateOnApprove‎) و همان‌ها خوانده می‌شوند. پس عددِ
/// این صفحه با گزارشِ «زیان افزایش قیمت» همیشه یکی است.
/// </summary>
public sealed partial class InvRateRowViewModel : ObservableObject
{
    private readonly Action<InvRateRowViewModel, bool>? _onReceived;

    public InvRateRowViewModel(Invoice v, int index, decimal nowRate, Action<InvRateRowViewModel, bool>? onReceived = null)
    {
        Id = v.Id;
        _received = v.RateDiffReceived;
        _onReceived = onReceived;
        Index = index;
        Number = v.InvoiceNumber;
        DateShamsi = v.DateShamsi ?? "";
        Customer = (v.CustomerName ?? "").Trim();
        IsDiesel = v.Fuel == FuelType.Diesel;
        Liters = v.Liters;

        // فاکتورهای کهنه ‎RateOnCreate‎ ندارند — همان فیِ خودشان مبناست
        Rc = v.RateOnCreate ?? v.PricePerLiter;
        Approved = v.Status == InvoiceStatus.Approved;
        Ra = Approved ? v.RateOnApprove ?? 0m : 0m;

        HasDiff = Approved && Rc > 0m && Ra > 0m;
        Dpl = HasDiff ? Ra - Rc : 0m;
        Diff = Dpl * Liters;

        // فاکتورِ در صف: نرخِ اتحادیهٔ همین لحظه — فقط پیش‌نمایش، در هیچ جمعی نیست
        NowRate = Approved ? 0m : nowRate;
        Pdpl = !Approved && Rc > 0m && NowRate > 0m ? NowRate - Rc : 0m;
        PendDiff = Pdpl * Liters;
    }

    public long Id { get; }

    /// <summary>
    /// ══ «ضرر دریافت شد» (۱۴۰۵/۰۷/۲۰) ════════════════════════════════════
    /// صاحب ریپو: «یک کادر هم بزار که ضررها دریافت شد.» فقط برای فاکتورِ در صف
    /// (همان‌هایی که در مفاد و ضرر شمرده می‌شوند)؛ تیک‌خورده دیگر ضرر نیست.
    /// </summary>
    [ObservableProperty] private bool _received;

    public bool CanReceive => !Approved;

    partial void OnReceivedChanged(bool value)
    {
        OnPropertyChanged(nameof(NoteText));
        _onReceived?.Invoke(this, value);
    }

    public int Index { get; }
    public int Number { get; }
    public string DateShamsi { get; }
    public string Customer { get; }
    public bool IsDiesel { get; }
    public decimal Liters { get; }
    public decimal Rc { get; }
    public decimal Ra { get; }
    public bool Approved { get; }
    public bool HasDiff { get; }
    public decimal Dpl { get; }
    public decimal Diff { get; }
    public decimal NowRate { get; }
    public decimal Pdpl { get; }
    public decimal PendDiff { get; }

    public decimal Loss => Diff > 0m ? Diff : 0m;
    public decimal Gain => Diff < 0m ? -Diff : 0m;

    // ── ستون‌های نمایشی، مو‌به‌مو مثلِ جدولِ سایت ────────────────────────────
    public string IndexText => Shamsi.Money(Index);
    public string NumberText => Shamsi.Money(Number);
    public string DateText => DateShamsi.Length > 0 ? DateShamsi : "—";
    public string CustomerText => Customer.Length > 0 ? Customer : "—";
    public string FuelText => IsDiesel ? "🟤 دیزل" : "⛽ پطرول";
    public string LitersText => Liters != 0m ? Shamsi.Money(Math.Round(Liters, 2), 2) : "—";
    public string RcText => Rc != 0m ? Shamsi.Money(Math.Round(Rc, 2), 2) : "—";

    public string RaText =>
        HasDiff ? Shamsi.Money(Math.Round(Ra, 2), 2)
        : !Approved && NowRate > 0m ? Shamsi.Money(Math.Round(NowRate, 2), 2)
        : "—";

    public string DplText =>
        HasDiff ? Sign(Dpl) + Shamsi.Money(Math.Round(Dpl, 2), 2)
        : !Approved && Pdpl != 0m ? Sign(Pdpl) + Shamsi.Money(Math.Round(Pdpl, 2), 2)
        : "—";

    public string TotalText =>
        HasDiff ? Sign(Diff) + Shamsi.Money(Math.Round(Diff, 0, MidpointRounding.AwayFromZero))
        : !Approved && PendDiff != 0m
            ? Sign(PendDiff) + Shamsi.Money(Math.Round(PendDiff, 0, MidpointRounding.AwayFromZero))
        : "—";

    /// <summary>
    /// ستونِ «حال» — کوتاه، به خواستهٔ صاحب ریپو (۱۴۰۵/۰۶/۲۷): «این کادر به
    /// اسمِ حال جا اضافه می‌گیرد؛ یا بردار یا نوشته‌هایش کم شود — این مدل:
    /// «در صف ــ با نرخ امروز».» پس جمله‌های بلند رفتند و خودِ ستون هم سقفِ
    /// پهنا گرفت.
    /// </summary>
    public string NoteText =>
        HasDiff ? (Diff > 0m ? "🔴 زیان" : Diff < 0m ? "🟢 مفاد" : "⚪ بی‌تفاوت")
        : !Approved && Received ? "✅ ضرر دریافت شد"
        : !Approved ? "🟡 در صف — با نرخ امروز"
        : "⚪ بی‌نرخ";

    /// <summary>سرخ برای زیان، سبز برای مفاد، خاکستری برای پیش‌نمایش.</summary>
    public string DiffBrushKey =>
        !HasDiff ? "Pump.Muted" : Diff > 0m ? "Pump.Danger" : Diff < 0m ? "Pump.Ok" : "Pump.Muted";

    private static string Sign(decimal v) => v > 0m ? "+" : "";
}

/// <summary>
/// ══ 📉 مقایسهٔ نرخ فاکتورها ═════════════════════════════════════════════════
///
/// خواستهٔ صاحب ریپو (همان که در سایت هم نوشته شده): «کسی با نرخ ۶۰ از من
/// فاکتور می‌گیرد و پولش را دیر می‌آورد؛ وقتِ تایید با نرخِ اتحادیهٔ همان روز
/// مقایسه شود که چقدر فرق کرده.»
///
/// در سایت این یک صفحهٔ جداست که از کارتِ سومِ بخشِ فاکتورها باز می‌شود
/// (‎showSection('invrate')‎) — پس این‌جا هم زیربخشِ همان بخش است، نه دکمهٔ نوار.
/// </summary>
public sealed partial class InvRateSectionViewModel : SectionViewModel
{
    private readonly AppHost _host;
    private List<InvRateRowViewModel> _all = new();

    public InvRateSectionViewModel(AppHost host)
        : base("invrate", "invoices", "مقایسهٔ نرخ فاکتورها")
    {
        _host = host;
        Pager = new(host);
    }

    public InvoicePager Pager { get; }
    [ObservableProperty] private bool _isPaged;
    private InvoiceRateTotals? _totals;
    private CancellationTokenSource? _totalsRead;
    public Task TotalsTask { get; private set; } = Task.CompletedTask;
    private decimal _petrol, _diesel;

    /// <summary>⚠️ ‎BulkRows‎: پر شدنِ جدول یک خبر می‌دهد نه ‎n‎ خبر
    /// — وگرنه جدول به ازای هر ردیف یک‌بار از نو چیده می‌شود و بخش می‌ایستد.</summary>
    public BulkRows<InvRateRowViewModel> Rows { get; } = new();

    /// <summary>۰ همه · ۱ فقط زیان · ۲ فقط مفاد — همان ‎_invRateFilter‎.</summary>
    [ObservableProperty] private int _filterIndex;

    public bool IsAll => FilterIndex == 0;
    public bool IsLoss => FilterIndex == 1;
    public bool IsGain => FilterIndex == 2;

    [ObservableProperty] private string _countText = "0 فاکتور";
    [ObservableProperty] private string _litersText = "0 لیتر";
    [ObservableProperty] private string _lossText = "0";
    [ObservableProperty] private string _gainText = "0";
    [ObservableProperty] private string _netText = "0";
    [ObservableProperty] private string _pendingText = "0 فاکتور";
    [ObservableProperty] private bool _isEmpty = true;

    /// <summary>
    /// ══ جست‌وجو: «شماره فاکتور را بیرون کن، یا با اسم پیدا شود» ════════════
    /// خواستهٔ صاحب ریپو (۱۴۰۵/۰۶/۲۷). هم شمارهٔ فاکتور و هم نامِ مشتری، و
    /// رقمِ فارسی هم می‌گیرد (‎Shamsi.Fold‎ در ‎Match‎).
    /// </summary>
    [ObservableProperty] private string _search = "";

    partial void OnSearchChanged(string v) => ApplyFilter();

    /// <summary>
    /// ══ یک ردیف که انتخاب شد، سربرگ همان را نشان بدهد ══════════════════════
    ///
    /// خواستهٔ صاحب ریپو: «روی یکی از کادرها که زدم همه‌شان انتخاب شوند —
    /// یعنی همه یک کادر باشند — و سربرگ اطلاعاتِ همان را بالا نشان بدهد؛
    /// جای دیگر که کلیک کردم، از همه را نشان بدهد.»
    ///
    /// پس ‎DataGrid‎ کلِ ردیف را یک واحد انتخاب می‌کند (‎SelectionUnit‎ی
    /// ردیفی) و شش کارتِ بالا با همین یکی از نو حساب می‌شوند. کلیکِ بیرونِ
    /// جدول انتخاب را برمی‌دارد (‎InvRateSectionView‎) و کارت‌ها به همهٔ
    /// فاکتورها برمی‌گردند.
    /// </summary>
    [ObservableProperty] private InvRateRowViewModel? _selected;

    partial void OnSelectedChanged(InvRateRowViewModel? v) => Sum();

    /// <summary>سربرگِ کارت‌ها: همه، یا همان فاکتوری که انتخاب شده.</summary>
    public string ScopeText => Selected is { } r
        ? "فاکتور شمارهٔ " + r.NumberText + (r.Customer.Length > 0 ? " · " + r.Customer : "")
        : "همهٔ فاکتورها";

    /// <summary>خالصِ تفاوت — همان عددی که روی کارتِ بخشِ فاکتورها می‌نشیند.</summary>
    public decimal Net { get; private set; }

    public string NetBrushKey => Net > 0m ? "Pump.Danger" : "Pump.Ok";

    /// <summary>ردیفِ «جمله»ی ته جدول — همان ‎_invRateTotals()‎ی سایت.</summary>
    public IReadOnlyList<TotalCell> TotalCells => new[]
    {
        new TotalCell("فاکتورها", CountText),
        new TotalCell("لیتر", LitersText),
        new TotalCell("زیان", LossText, "Pump.Danger"),
        new TotalCell("مفاد", GainText, "Pump.Ok"),
        new TotalCell("خالص", NetText, NetBrushKey),
        new TotalCell("در صف", PendingText, "Pump.Muted"),
    };

    partial void OnNetTextChanged(string v) => OnPropertyChanged(nameof(TotalCells));

    partial void OnFilterIndexChanged(int v)
    {
        foreach (var n in new[] { nameof(IsAll), nameof(IsLoss), nameof(IsGain) })
            OnPropertyChanged(n);
        ApplyFilter();
    }

    [RelayCommand]
    private void SetFilter(string? which) =>
        FilterIndex = which switch { "loss" => 1, "gain" => 2, _ => 0 };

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

    public async Task RefreshAsync()
    {
        Pager.Clear();
        _totalsRead?.Cancel();
        _totals = null;
        IsPaged = _host.Invoices.IsLarge();
        var list = IsPaged ? new List<Invoice>() : await _host.Invoices.ListAsync();
        var petrol = _host.Settings.UnionRate(FuelType.Petrol);
        var diesel = _host.Settings.UnionRate(FuelType.Diesel);

        _all = list.OrderByDescending(v => v.InvoiceNumber)
                   .Select((v, i) => new InvRateRowViewModel(
                       v, i + 1, v.Fuel == FuelType.Diesel ? diesel : petrol, OnReceived))
                   .ToList();

        (_petrol, _diesel) = (petrol, diesel);
        Sum();
        ApplyFilter();
        if (IsPaged)
        {
            TotalsTask = CrashGuard.RunAsync("جمع نرخ فاکتورها", ReadTotalsAsync);
            await Pager.Current;
        }
    }

    protected override void OnVisibilityChanged(bool shown)
    {
        if (!shown) _totalsRead?.Cancel();
        else if (IsPaged && _totals == null)
            TotalsTask = CrashGuard.RunAsync("جمع نرخ فاکتورها", ReadTotalsAsync);
    }

    private async Task ReadTotalsAsync()
    {
        using var cancel = _totalsRead = new CancellationTokenSource();
        var ledger = _host.DbPath;
        var service = _host.Invoices;
        try
        {
            await Task.Delay(350, cancel.Token);
            var totals = await Task.Run(() => InvoiceRateTotals.Read(service, cancel.Token), cancel.Token);
            if (cancel.IsCancellationRequested || ledger != _host.DbPath) return;
            _totals = totals;
            Sum();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally { if (_totalsRead == cancel) _totalsRead = null; }
    }

    /// <summary>تیکِ «ضرر دریافت شد» — همان لحظه روی دیسک؛ نشد ⇒ تیک برمی‌گردد و گفته می‌شود.</summary>
    private void OnReceived(InvRateRowViewModel row, bool value) =>
        _ = Services.CrashGuard.RunAsync("ضرر دریافت شد", async () =>
        {
            try { await _host.Invoices.SetRateDiffReceivedAsync(row.Id, value); }
            catch (Exception ex)
            {
                _host.Toast("ذخیره نشد: " + ex.Message, ToastKind.Warn);
                await RefreshAsync();
            }
        });

    /// <summary>
    /// شش کارتِ بالا — مو‌به‌مو ‎_invRateTotals()‎، ولی روی «دامنه»: همهٔ
    /// فاکتورها، یا فقط همانی که کاربر انتخاب کرده.
    /// </summary>
    private void Sum()
    {
        var value = new InvoiceRateTotals();
        if (Selected is { } one) value.Add(one);
        else if (!IsPaged) { foreach (var item in _all) value.Add(item); }
        else if (_totals != null) value = _totals;
        else
        {
            CountText = LitersText = LossText = GainText = NetText = PendingText = "…";
            OnPropertyChanged(nameof(ScopeText));
            OnPropertyChanged(nameof(TotalCells));
            return;
        }
        var (loss, gain, liters, n, pend) = (value.Loss, value.Gain, value.Liters, value.Count, value.Pending);
        Net = loss - gain;

        CountText = Shamsi.Money(n) + " فاکتور";
        LitersText = Shamsi.Money(Math.Round(liters, 2), 2) + " لیتر";
        LossText = Shamsi.Money(Math.Round(loss, 0, MidpointRounding.AwayFromZero)) + " افغانی";
        GainText = Shamsi.Money(Math.Round(gain, 0, MidpointRounding.AwayFromZero)) + " افغانی";
        NetText = Shamsi.Money(Math.Round(Net, 0, MidpointRounding.AwayFromZero)) + " افغانی";
        PendingText = Shamsi.Money(pend) + " فاکتور";
        OnPropertyChanged(nameof(NetBrushKey));
        OnPropertyChanged(nameof(ScopeText));
    }

    private void ApplyFilter()
    {
        if (IsPaged)
        {
            var (index, search) = (FilterIndex, Search);
            InvRateRowViewModel Model(Invoice v, int i) =>
                new(v, i, v.Fuel == FuelType.Diesel ? _diesel : _petrol, OnReceived);
            bool MatchInvoice(Invoice v)
            {
                if (!Matches(search, v.InvoiceNumber, (v.CustomerName ?? "").Trim(), v.DateShamsi ?? "")) return false;
                if (index == 0) return true;
                var row = Model(v, 0);
                return row.Approved && row.HasDiff && (index == 1 ? row.Diff > 0m : row.Diff < 0m);
            }
            Selected = null;
            Rows.Clear();
            _ = CrashGuard.RunAsync("مقایسهٔ نرخ", () => Pager.Filter(null,
                index == 0 && string.IsNullOrWhiteSpace(search) ? null : MatchInvoice, items =>
                {
                    Selected = null;
                    Rows.ResetTo(items.Select((v, i) => Model(v, i+1)));
                    IsEmpty = Rows.Count == 0;
                }));
            return;
        }
        using (Rows.Batch())
        {
            Rows.Clear();
            foreach (var r in _all)
            {
                var keep = FilterIndex switch
                {
                    1 => r.Approved && r.HasDiff && r.Diff > 0m,
                    2 => r.Approved && r.HasDiff && r.Diff < 0m,
                    _ => true,
                };
                if (keep && Match(r)) Rows.Add(r);
            }
        }
        IsEmpty = Rows.Count == 0;
        // ردیفی که با جست‌وجو از فهرست افتاد، انتخاب هم نمی‌ماند
        if (Selected is { } sel && !Rows.Contains(sel)) Selected = null;
    }

    /// <summary>جست‌وجو روی شمارهٔ فاکتور و نامِ مشتری — خالی یعنی همه.</summary>
    private bool Match(InvRateRowViewModel r) => Matches(Search, r.Number, r.Customer, r.DateShamsi);

    /// <summary>
    /// ⛔ تاریخ فقط وقتی سنجیده می‌شود که جست‌وجو خودش تاریخ‌وار است (‎/‎ دارد) —
    /// ۱۴۰۵/۰۸/۰۲: «۸» در ماهِ ۰۸ همهٔ فاکتورها را بیرون می‌کشید، و «۱»، «۴»، «۰»، «۵» در
    /// هر روزِ سالِ ۱۴۰۵؛ جست‌وجوی شمارهٔ فاکتور (خواستهٔ صاحب ریپو) عملاً کار نمی‌کرد.
    /// </summary>
    public static bool Matches(string search, int number, string customer, string date)
    {
        var q = Shamsi.ToEnDigits(search ?? "").Trim();
        if (q.Length == 0) return true;
        return Shamsi.ToEnDigits(customer ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
            || number.ToString().Contains(q, StringComparison.Ordinal)
            || (q.Contains('/') && Shamsi.ToEnDigits(date ?? "").Contains(q, StringComparison.Ordinal));
    }
}
