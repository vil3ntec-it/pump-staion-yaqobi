using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.Views;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;
using PumpYaqobi.Services.Vision;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>یک کارتِ قرض‌دار در فهرست — با نشانِ حالِ هر سه دفتر.</summary>
public sealed partial class DebtorCardViewModel : ObservableObject
{
    /// <summary>
    /// بخشی که این کارت مالِ آن است — دکمه‌های کارت (باز کردن، ✕، کیو‌آر) فرمانشان
    /// را از همین می‌گیرند.
    ///
    /// ⛔ ۱۴۰۵/۰۷/۱۶ («توی حسابِ قرض‌دار نمی‌ره»): از ۳.۱.۲۰۷ که کارت‌ها با
    /// ‎CardGrid‎ چیده شدند، اتصالِ ‎$parent[c:CardGrid]‎ هیچ‌وقت نمی‌نشست و فرمانِ
    /// هر سه دکمه <b>خالی</b> بود (سنجهٔ ‎round16‎ با کلیکِ واقعیِ ماوس گرفتش: زیرِ
    /// ماوس خودِ کارت بود و فرمان ‎null‎). ارجاعِ مستقیم به هیچ جست‌وجوی درخت
    /// بند نیست.
    /// </summary>
    public DebtSectionViewModel? Owner { get; set; }

    public DebtorCardViewModel(Debtor d, IReadOnlyList<DebtAccount> accounts, DebtCalculationService calc,
                               bool pending = false)
    {
        Entity = d;
        Name = d.Name ?? "";
        Phone = d.Phone ?? "";
        Muted = d.NoAlerts;
        Accounts = accounts;
        AccountCount = accounts.Count;
        if (pending)
        {
            TotalsPending = true;
            MoneyText = "در حال محاسبه…";
            PetrolText = DieselText = "…";
            Status = DebtStatus.None;
            return;
        }
        Calculate(accounts, calc);
    }

    public bool TotalsPending { get; private set; }
    internal bool AlertPending { get; set; }

    internal void CompleteTotals(IReadOnlyList<DebtAccount> accounts, DebtCalculationService calc)
    {
        Accounts = accounts;
        AccountCount = accounts.Count;
        Calculate(accounts, calc);
        TotalsPending = false;
        OnPropertyChanged(string.Empty);
    }

    private void Calculate(IReadOnlyList<DebtAccount> accounts, DebtCalculationService calc)
    {
        var st = calc.Status(accounts, out var b, out var totals);
        MoneyText = Shamsi.Money(b.Money);
        PetrolText = Shamsi.Money(b.Petrol);
        DieselText = Shamsi.Money(b.Diesel);

        Status = st.Worst;
        // ⚠️ سه نشانِ جدا، دقیقاً مثلِ کارتِ نسخهٔ وب: «اتمام تیل» از حالِ پطرول
        // و دیزل می‌آید و «اتمام پول» از حالِ دفترِ پول. یکی‌شان می‌تواند قرمز
        // باشد و دیگری نه — با یک نشانِ واحد این تفکیک از دست می‌رفت.
        var fuelSt = st.Petrol >= st.Diesel ? st.Petrol : st.Diesel;
        FuelBadge = BadgeOf(fuelSt, "تیل");
        MoneyBadge = BadgeOf(st.Money, "پول");
        //  ⛔ «بی‌هشدار» (حسابِ خودِ صاحبِ پمپ) ⇒ نه نشانِ اتمام، نه چراغ — عددها همان
        HasFuelBadge = !Muted && (fuelSt is DebtStatus.Out or DebtStatus.Low);
        HasMoneyBadge = !Muted && (st.Money is DebtStatus.Out or DebtStatus.Low);
        FuelBadgeIsOut = fuelSt == DebtStatus.Out;
        MoneyBadgeIsOut = st.Money == DebtStatus.Out;

        // ══ نوارِ زندهٔ بالای کارت ══════════════════════════════════════════
        // خواستهٔ صریحِ صاحب ریپو: «این خط‌ها باید زنده باشند و به اندازهٔ همان
        // رسیدی که برد می‌شود جلو بروند و پر یا خالی شوند … تا ۶۰ زرد، ۸۵ به
        // بعد نارنجی، ۹۰ سرخ می‌شود و چراغ می‌زند.»
        //
        // ⚠️ هیچ محاسبهٔ تازه‌ای این‌جا نیست: هر دو عدد از همان
        // ‎DebtCalculationService‎ می‌آیند که کلِ برنامه از آن می‌خواند.
        // نوار = «چقدر از آنچه برده، هنوز نداده» — یعنی الباقی ÷ بردگی:
        // حسابِ تسویه‌شده خالی و سبز است، و هرچه پرتر، پرخطرتر.
        var sum = totals.All;
        Meter = sum.Bardagi > 0m
            ? Math.Clamp((double)(sum.Albaqi / sum.Bardagi) * 100d, 0d, 100d)
            : 0d;
    }

    /// <summary>🔴 یک حوالهٔ این قرض‌دار ۷۰٪ رفته، تمام یا سوخته — نقطهٔ گوشهٔ کارت.</summary>
    [ObservableProperty] private bool _hawalaAlert;

    /// <summary>پرشدنِ نوارِ بالای کارت، ۰ تا ۱۰۰.</summary>
    public double Meter { get; private set; }

    /// <summary>عددِ کنارِ نوار — «۷۲٪».</summary>
    public string MeterText => TotalsPending ? "…" : Shamsi.Money(Math.Round((decimal)Meter)) + "٪";

    /// <summary>
    /// رنگِ نوار — همان چهار پله‌ای که صاحب ریپو گفت.
    /// ‎Pump.Orange‎ی تازه فقط برای همین پله است؛ سه‌تای دیگر رنگ‌های همیشگیِ تم‌اند.
    /// </summary>
    public string MeterBrushKey => Meter switch
    {
        >= 90d => "Pump.Danger",
        >= 85d => "Pump.Orange",
        >= 60d => "Pump.Warn",
        _ => "Pump.Ok",
    };

    /// <summary>۹۰٪ به بالا: نوار چراغ می‌زند و کارت نشانِ هشدار می‌گیرد.</summary>
    public bool IsAlarm => !Muted && Meter >= 90d;

    /// <summary>«بی‌هشدار» — حسابِ خودِ صاحبِ پمپ (🔕 روی کارت).</summary>
    public bool Muted { get; }

    /// <summary>نوشتهٔ منوی راست‌کلیکِ کارت — همان کلیدِ «بی‌هشدار».</summary>
    public string MuteMenuText => Muted
        ? "🔔 هشدارهای این حساب دوباره روشن شود"
        : "🔕 بی‌هشدار — از این حساب هیچ هشداری نیاید";

    /// <summary>
    /// ⛔ «چراغ زدنِ» کارتِ ۹۰٪ یک انیمیشنِ بی‌پایان است؛ فقط وقتی فهرستِ
    /// کارت‌ها واقعاً جلوی چشم است (‎Owner.CardsLive‎). پیش از این در هر بخشِ
    /// دیگر و زیرِ صفحهٔ حساب هم می‌تپید — CPUِ دائمی (قاعدهٔ ‎INFINITE‎).
    /// </summary>
    public bool AlarmLive => IsAlarm && Owner is { CardsLive: true };

    internal void NotifyAlarmLive() { if (IsAlarm) OnPropertyChanged(nameof(AlarmLive)); }

    private static string BadgeOf(DebtStatus s, string what) => s switch
    {
        DebtStatus.Out => "⛔ اتمام " + what,
        DebtStatus.Low => "⚠️ کمِ " + what,
        _ => "",
    };

    public Debtor Entity { get; }
    public string Name { get; }
    public string Phone { get; }

    /// <summary>حسابِ اصلی و زیرحساب‌ها — کلیدِ صدای هر کدام از همین می‌آید.</summary>
    public IReadOnlyList<DebtAccount> Accounts { get; private set; }

    public int AccountCount { get; private set; }
    public string MoneyText { get; private set; } = "";
    public string PetrolText { get; private set; } = "";
    public string DieselText { get; private set; } = "";
    public DebtStatus Status { get; private set; }
    public string FuelBadge { get; private set; } = "";
    public string MoneyBadge { get; private set; } = "";
    public bool HasFuelBadge { get; private set; }
    public bool HasMoneyBadge { get; private set; }
    public bool FuelBadgeIsOut { get; private set; }
    public bool MoneyBadgeIsOut { get; private set; }

    /// <summary>شمارهٔ کارت در فهرست — همان عددِ پایینِ کارتِ نسخهٔ وب.</summary>
    public int Index { get; set; }

    public bool IsOut => Status == DebtStatus.Out;
    public bool IsLow => Status == DebtStatus.Low;
    public bool IsOk => Status == DebtStatus.Ok;
    public bool HasStatus => Status != DebtStatus.None;

    /// <summary>کلیدِ رنگِ نشان — همان سه رنگی که کارت‌های نسخهٔ وب داشتند.</summary>
    public string StatusBrushKey => Status switch
    {
        DebtStatus.Out => "Pump.Danger",
        DebtStatus.Low => "Pump.Warn",
        DebtStatus.Ok => "Pump.Ok",
        _ => "Pump.Muted",
    };
}

/// <summary>
/// ══ بخشِ قرض‌داران ══════════════════════════════════════════════════════════
/// فهرستِ کارت‌ها، و با کلیک روی هر کارت، صفحهٔ حسابِ همان شخص.
///
/// همهٔ عددها از <see cref="DebtCalculationService"/> می‌آیند — همان سرویسی که
/// با ۲۰۰ حالتِ گرفته‌شده از خودِ نسخهٔ وب آزموده شده. هیچ جمعی این‌جا دستی
/// زده نمی‌شود.
/// </summary>
public sealed partial class DebtSectionViewModel : SectionViewModel, ICardGridHost
{
    /// <summary>کارت‌های زیربخش در کشوییِ «☰ کارها»، نه کنارِ نوار (۱۴۰۵/۰۷/۱۶ — «شلوغ نکند»).</summary>
    protected override bool SubLinksInMenu => true;

    private readonly AppHost _host;
    private readonly bool _noInvoice;
    private List<DebtorCardViewModel> _all = new();
    private int _refreshRequest;
    private CancellationTokenSource? _opening;

    public DebtSectionViewModel(AppHost host, bool noInvoice = false)
        : base(noInvoice ? "noinv" : "debt",
               noInvoice ? "noinv" : "debt",
               noInvoice ? "شرکت‌ها تیل" : "قرض‌داران")
    {
        _host = host; _noInvoice = noInvoice;
        // درِ «🕘 تاریخچه»ی همین بخش — شرحش بالای ‎SectionViewModel.HistoryKind‎
        HistoryKind = noInvoice ? "company" : "debt";
    }

    /// <summary>
    /// ⚠️ ‎BulkRows‎ است نه ‎ObservableCollection‎ی ساده: با ده هزار قرض‌دار،
    /// افزودنِ تک‌تکِ کارت‌ها ده هزار خبر به فهرست می‌داد و هر خبر یک چیدمانِ
    /// تازه — آن هم با هر حرفی که در کادرِ جست‌وجو تایپ می‌شود.
    /// </summary>
    public BulkRows<DebtorCardViewModel> Cards { get; } = new();

    [ObservableProperty] private string _search = "";

    /// <summary>در حالِ شنیدن — دکمهٔ 🎤 قرمز می‌شود.</summary>
    [ObservableProperty] private bool _listening;
    [ObservableProperty] private string _voiceStatus = "";

    /// <summary>
    /// صدایی که تازه شنیده شده ولی هنوز به حسابی نچسبیده.
    ///
    /// ⚠️ همان ‎_vxPendingTeach‎ی نسخهٔ وب و قلبِ «یادگیریِ بی‌زحمت»: اگر موتور
    /// نشناخت و خودِ کاربر روی نامی زد، همین صدا برای همان حساب ثبت می‌شود.
    /// پس برنامه بدونِ هیچ «حالتِ آموزش» یاد می‌گیرد.
    /// </summary>
    private VoiceFeatures? _pendingTeach;
    [ObservableProperty] private PersonViewModel? _person;
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _newPhone = "";

    /// <summary>
    /// صفحهٔ رویی — «🗂️ جدول‌های آرشیو»ِ یک حساب (‎personArchiveModal‎ی سایت).
    /// روی صفحهٔ شخص می‌نشیند و با «✕» به همان حساب برمی‌گردد.
    /// </summary>
    [ObservableProperty] private object? _overlay;

    /// <summary>
    /// ══ صفحهٔ شخص باز است؟ — جانشینِ «‎Person is null‎»ی قدیم ═══════════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۶/۲۷): «داخل رفتنِ حسابِ قرض‌داران کند بود.»
    /// سنجشِ ‎enterperf‎ نشان داد خواندنِ داده ۱۰ میلی‌ثانیه است و ساختنِ
    /// ویومدل ۷ — ولی **یک پاسِ چیدمان ۶۵۰ میلی‌ثانیه**. نمونه‌بردار ریشه را
    /// گفت: با هر باز کردن، ‎Person‎ یک شیءِ تازه بود، پس قالب کلِ
    /// ‎PersonView‎ را از نو می‌ساخت و ‎DataGrid‎ هر خانهٔ هر ردیف را از صفر
    /// (سبک‌ها و ‎PropertyStore‎، ۱۳٫۸ ثانیه CPUِ چیدمان در نمونه).
    ///
    /// بخشِ «ورق‌ها» سالِ پیش همین را حل کرده بود و هشت میلی‌ثانیه باز می‌شود:
    /// صفحه **یکی** است و دور انداخته نمی‌شود؛ فقط دیده/ندیده می‌شود و
    /// دادهٔ تازه در همان می‌نشیند، پس ‎DataGrid‎ ردیف‌هایش را بازیافت می‌کند.
    /// همان الگو حالا برای حسابِ قرض‌دار هم هست.
    ///
    /// ⚠️ صفحهٔ بسته هزینه‌ای ندارد: جدولِ نامرئی فهرستش را پارک می‌کند
    /// (‎ExcelGrid.OnShownChanged‎) و سنجشِ ‎idle‎ همین را قفل کرده.
    /// </summary>
    [ObservableProperty] private bool _personOpen;

    public bool IsListVisible => !PersonOpen && Overlay is null;

    /// <summary>فهرستِ کارت‌ها همین حالا دیده می‌شود (بخش باز و هیچ صفحه‌ای رویش نیست).</summary>
    public bool CardsLive => IsShown && IsListVisible;

    private void RaiseCardsLive()
    {
        OnPropertyChanged(nameof(CardsLive));
        foreach (var c in _all) c.NotifyAlarmLive();
        if (!CardsLive) _totalsRead?.Cancel();
        else if (!ReadingCards && _all.Any(c => c.TotalsPending || c.AlertPending)) BeginCardTotals();
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsShown)) RaiseCardsLive();
    }
    public bool IsPersonVisible => PersonOpen && Overlay is null;
    public bool IsOverlayVisible => Overlay is not null;

    /// <summary>حسابِ شخص — تا باز است، میانبرهای ردیف به آن می‌روند نه به فهرست.</summary>
    public override object? ActivePage => PersonOpen ? Person : null;

    /// <summary>دفتر عوض شد ⇒ حسابِ بازِ قرض‌دارِ دفترِ قبلی بسته شود.</summary>
    public override void CloseOpenPage()
    {
        _opening?.Cancel();
        PersonOpen = false;
        Overlay = null;
    }

    public override void OnDeactivated() => _opening?.Cancel();

    partial void OnPersonOpenChanged(bool v)
    {
        RaiseCardsLive();
        OnPropertyChanged(nameof(IsListVisible));
        OnPropertyChanged(nameof(IsPersonVisible));
        // صفحهٔ حساب تمام‌عرض است، مثلِ مودالِ تمام‌صفحهٔ نسخهٔ وب
        IsPageOpen = v || Overlay is not null;
    }

    partial void OnOverlayChanged(object? v)
    {
        RaiseCardsLive();
        OnPropertyChanged(nameof(IsListVisible));
        OnPropertyChanged(nameof(IsPersonVisible));
        OnPropertyChanged(nameof(IsOverlayVisible));
        IsPageOpen = PersonOpen || v is not null;
    }

    public async Task OpenArchivesAsync(PersonViewModel person, AccountViewModel acct)
    {
        var (service, ledger) = (_host.Debtors, _host.DbPath);
        var page = await Task.Run(() => service.ReadArchives(acct.Entity.Id));
        if (ledger != _host.DbPath || !ReferenceEquals(Person, person) || !PersonOpen) return;
        Overlay = new DebtArchivePageViewModel(_host, person, acct, page.Items, this,
            page.FirstNumber, page.Newer, page.Older);
    }

    /// <summary>⛽ تیل چکنهٔ حواله — صفحهٔ جداگانه، همان جای آرشیو.</summary>
    public async Task OpenHawalasAsync(PersonViewModel person, AccountViewModel acct)
    {
        var (ledger, entity, previous) = (_host.DbPath, acct.Entity, Overlay);
        var page = new HawalaPageViewModel(_host, person, acct, this);
        await page.LoadAsync();
        if (ledger != _host.DbPath || !ReferenceEquals(Person, person) || !PersonOpen ||
            !ReferenceEquals(acct, person.Current) || !ReferenceEquals(acct.Entity, entity) ||
            !ReferenceEquals(Overlay, previous)) return;
        Overlay = page;
    }

    public async Task CloseOverlayAsync()
    {
        if (Overlay is DebtArchivePageViewModel p) await p.FlushAsync();
        Overlay = null;
        if (Person?.Current is { } cur) await cur.LoadArchiveCountAsync();
    }



    protected override async Task LoadAsync() => await RefreshAsync();

    /// <summary>
    /// هر بار که کاربر واردِ بخش می‌شود، فهرست از دیتابیس تازه می‌شود.
    ///
    /// ⚠️ بی این، ردیفی که همین حالا از ورق به حسابِ کسی رفته تا بازِ بعدیِ
    /// خودِ برنامه دیده نمی‌شد و کاربر فکر می‌کرد اصلاً ثبت نشده. سایت هم با
    /// هر ‎showSection‎ دوباره ‎renderPersons‎ را صدا می‌زد.
    ///
    /// وقتی صفحهٔ یک حساب باز است دست نمی‌خورد، تا چیزی که کاربر همان لحظه
    /// تایپ کرده گم نشود.
    /// </summary>
    /// <summary>
    /// ⛔ فعال‌سازیِ این بخش فقط دفترِ دیتابیس را دوباره می‌خواند، پس با
    /// <c>PumpDbContext.Version</c>ِ دست‌نخورده اصلاً صدا زده نمی‌شود —
    /// ریشهٔ «هر بخش رو باز می‌کنم جدول‌ها یک ثانیه بعد میان» (۱۴۰۵/۰۷/۰۵).
    /// شرحش بالای <see cref="SectionViewModel.ActivationOnlyReadsDb"/>.
    /// </summary>
    public override bool ActivationOnlyReadsDb => true;
    public override bool ActivationRepeatsLoad => !PersonOpen;

    public override async Task OnActivatedAsync()
    {
        if (!IsLoaded) return;
        if (!PersonOpen) { await RefreshAsync(); return; }
        //  ⛔ حسابِ باز هم از نو خوانده می‌شود (۱۴۰۵/۰۷/۱۶) — تنها وقتی دفتر جای دیگری
        //  عوض شده (ترمزِ ‎Version‎). ورقی که در همین فاصله در ردیفِ خالیِ این حساب
        //  نشست، در عکسِ کهنهٔ صفحه هنوز «خالی» دیده می‌شد؛ رسیدِ سربرگ یا تایپ در همان
        //  ردیف کلِ ردیف را می‌نوشت و قرضِ ورق پاک می‌شد. اول نوشته‌های در صفِ خودِ صفحه.
        if (Overlay is not null || Person is not { } p) return;
        await p.FlushAsync();
        await AfterUndoAsync();
    }

    private DebtorService.Cursor? _next;
    private readonly List<DebtorService.Cursor?> _pages = new() { null };
    private CancellationTokenSource? _reading, _indexing, _jump;
    private string? _directoryPath;
    private bool _large;
    [ObservableProperty] private bool _canGoBack;
    [ObservableProperty] private bool _canGoForward;
    [ObservableProperty] private bool _readingCards;
    [ObservableProperty] private int _pageNumber = 1;
    public bool ShowPager => CanGoBack || CanGoForward;

    partial void OnSearchChanged(string v)
    {
        if (!_large) { ApplyFilter(); return; }
        _pages.Clear();
        _pages.Add(null);
        Cards.ResetTo(Array.Empty<DebtorCardViewModel>());
        _ = CrashGuard.RunAsync("جست‌وجو", () => ReadCardsAsync(true));
    }

    [RelayCommand]
    private async Task TurnPageAsync(string direction)
    {
        if (ReadingCards) return;
        if (direction == "+" && _next != null) _pages.Add(_next);
        else if (direction == "-" && _pages.Count > 1) _pages.RemoveAt(_pages.Count - 1);
        else return;
        await RefreshAsync();
    }

    public Task RefreshAsync() => ReadCardsAsync(false);

    private async Task ReadCardsAsync(bool changed)
    {
        _jump?.Cancel();
        _totalsRead?.Cancel();
        var request = ++_refreshRequest;
        var ledger = _host.DbPath;
        if (_directoryPath != ledger)
        {
            _indexing?.Cancel();
            _directoryPath = ledger;
            _pages.Clear();
            _pages.Add(null);
            _large = false;
        }
        _reading?.Cancel();
        using var read = _reading = new CancellationTokenSource();
        var ct = read.Token;
        var query = _large ? Search.Trim() : "";
        var cursor = _pages[^1];
        ReadingCards = true;
        try
        {
            // One- and two-character terms have no trigram. Coalesce only
            // those scans, and start a selective lookup without a timer.
            if (changed && query.Length is 1 or 2) await Task.Delay(45, ct);
            var (cards, page) = await Task.Run(async () =>
            {
                var slice = await _host.Debtors.DirectoryCardsAsync(_noInvoice, query, cursor, ct);
                var result = new List<DebtorCardViewModel>(slice.People.Count);
                foreach (var debtor in slice.People)
                {
                    slice.Accounts.TryGetValue(debtor.Id, out var rows);
                    result.Add(new DebtorCardViewModel(debtor, (IReadOnlyList<DebtAccount>?)rows
                        ?? Array.Empty<DebtAccount>(), _host.Debt, slice.TotalsPending));
                }
                return (result, slice);
            }, ct);
            if (ct.IsCancellationRequested || request != _refreshRequest || ledger != _host.DbPath) return;
            if (cards.Count == 0 && _pages.Count > 1)
            {
                _pages.Clear();
                _pages.Add(null);
                await RefreshAsync();
                return;
            }
            _large |= page.Next != null;
            if (_large && !changed && cursor == null && _indexing == null) _ = PrepareAsync();
            if (_large && Search.Trim() != query) { await RefreshAsync(); return; }
            _next = page.Next;
            PageNumber = _pages.Count;
            CanGoBack = PageNumber > 1;
            CanGoForward = _next != null;
            OnPropertyChanged(nameof(ShowPager));
            _all = cards;
            for (var i = 0; i < _all.Count; i++)
            {
                _all[i].Index = (PageNumber - 1) * DebtorService.DirectorySize + i + 1;
                _all[i].Owner = this;
            }
            ApplyFilter();
            ReadingCards = false;
            if (page.TotalsPending)
            {
                if (CardsLive) BeginCardTotals();
            }
            else await LoadHawalaDotsAsync(cards, page.Accounts, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_reading, read))
            {
                _reading = null;
                ReadingCards = false;
            }
        }
    }

    private CancellationTokenSource? _totalsRead;

    private void BeginCardTotals()
    {
        if (_directoryPath != _host.DbPath) return;
        _totalsRead?.Cancel();
        _ = CrashGuard.RunAsync("جمع حساب‌ها", ReadTotalsAsync);
    }

    private async Task ReadTotalsAsync()
    {
        using var read = _totalsRead = new CancellationTokenSource();
        var token = read.Token;
        var (request, ledger, service) = (_refreshRequest, _host.DbPath, _host.Debtors);
        try
        {
            // Keep the displayed card instances and keyboard positions. Never substitute
            // a zero balance while the exact, existing SQL rollup is still pending.
            // A navigation can interrupt the alert query after the amount was displayed.
            var interrupted = _all.Where(c => c.AlertPending && !c.TotalsPending).ToList();
            if (interrupted.Count != 0)
                await LoadHawalaDotsAsync(interrupted,
                    interrupted.ToDictionary(c => c.Entity.Id, c => c.Accounts.ToList()), token);
            foreach (var block in _all.Where(c => c.TotalsPending).Chunk(8))
            {
                token.ThrowIfCancellationRequested();
                var ids = block.Select(c => c.Entity.Id).ToList();
                var accounts = await Task.Run(() => service.CardTotalsAsync(ids, token), token);
                if (token.IsCancellationRequested || request != _refreshRequest || ledger != _host.DbPath || !CardsLive) return;
                foreach (var card in block)
                    card.CompleteTotals(accounts[card.Entity.Id], _host.Debt);
                await LoadHawalaDotsAsync(block.ToList(), accounts, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (ReferenceEquals(_totalsRead, read)) _totalsRead = null; }
    }

    private async Task PrepareAsync()
    {
        using var build = _indexing = new CancellationTokenSource();
        try
        {
            await Task.Run(() => _host.Debtors.PrepareSearchAsync(build.Token), build.Token);
        }
        catch (OperationCanceledException) when (build.IsCancellationRequested) { }
        catch (Exception ex)
        {
            // A locked database or a SQLite build without FTS still supports direct search.
            System.Diagnostics.Trace.TraceWarning("Search index unavailable ({0})", ex.GetType().Name);
        }
        finally { if (ReferenceEquals(_indexing, build)) _indexing = null; }
    }

    protected override void OnVisibilityChanged(bool shown)
    {
        if (!shown)
        {
            _jump?.Cancel();
            _reading?.Cancel();
            _indexing?.Cancel();
        }
    }

    private async Task<DebtorCardViewModel?> LookupAsync(long id, bool filter)
    {
        var ledger = _host.DbPath;
        var person = await Task.Run(() => _host.Debtors.FindPersonAsync(_noInvoice, id));
        if (ledger != _host.DbPath || person is null) return null;
        var card = new DebtorCardViewModel(person, Array.Empty<DebtAccount>(), _host.Debt) { Owner = this };
        if (filter && !card.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)
            && !card.Phone.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)) return null;
        return card;
    }

    /// <summary>
    /// ══ 🔴 نقطهٔ سرخِ حواله روی کارتِ قرض‌دار (۱۴۰۵/۰۷/۲۸) ══════════════════════════
    /// «وقتی ۷۰ تا ۱۰۰ تیلش رفت… بیرون، سرِ کادرِ قرض‌دار هم، مثلِ کشویی‌های ماه و سال.»
    /// پس از نشستنِ کارت‌ها و روی نخِ دیگر؛ «بی‌هشدار» هیچ نقطه‌ای نمی‌گیرد.
    /// </summary>
    private async Task LoadHawalaDotsAsync(List<DebtorCardViewModel> cards, Dictionary<long, List<DebtAccount>> accounts,
                                           CancellationToken ct)
    {
        try
        {
            foreach (var card in cards) card.AlertPending = true;
            var byId = new Dictionary<long, DebtAccount>();
            foreach (var a in accounts.Values.SelectMany(l => l)) byId[a.Id] = a;
            var hit = await Task.Run(() => _host.Hawalas.AlertAccountsAsync(id =>
                byId.TryGetValue(id, out var a) ? HawalaCalc.ForMode(_host.Debt.Status(new[] { a }), a.Mode) : null,
                ct, visible: byId.Keys.ToArray()), ct);
            if (ct.IsCancellationRequested) return;
            foreach (var c in cards)
            {
                c.HawalaAlert = !c.Muted && c.Accounts.Any(a => hit.Contains(a.Id));
                c.AlertPending = false;
            }
        }
        catch { /* نقطهٔ سرخ نباید فهرست را بشکند */ }
    }

    private void ApplyFilter()
    {
        var s = Search.Trim();
        Cards.ResetTo(_all.Where(c =>
            s.Length == 0 || c.Name.Contains(s, StringComparison.OrdinalIgnoreCase)
                          || c.Phone.Contains(s, StringComparison.OrdinalIgnoreCase)));
    }


    /// <summary>
    /// ‎Alt+عدد‎ — کارتِ شمارهٔ ‎n‎ همان عددی است که زیرِ کارت نوشته شده، و
    /// چون از روی فهرستِ <b>نمایش‌داده‌شده</b> شمرده می‌شود، با جست‌وجو هم
    /// خودکار جابه‌جا می‌گردد.
    /// </summary>
    public async Task OpenByNumberAsync(int number)
    {
        _jump?.Cancel();
        if (number < 1 || ReadingCards) return;
        var index = number - 1 - (PageNumber - 1) * DebtorService.DirectorySize;
        if ((uint)index < (uint)Cards.Count)
        {
            await OpenAsync(Cards[index]);
            return;
        }
        if (!_large || (index >= Cards.Count && !CanGoForward)) return;
        _opening?.Cancel();
        var ledger = _host.DbPath;
        var term = Search.Trim();
        using var jump = _jump = new CancellationTokenSource();
        var ct = jump.Token;
        try
        {
            var person = await Task.Run(() => _host.Debtors.AtNumberAsync(_noInvoice, term, number, ct), ct);
            if (ct.IsCancellationRequested || person is null || ledger != _host.DbPath ||
                term != Search.Trim() || PersonOpen) return;
            _jump = null;
            await OpenAsync(new DebtorCardViewModel(person, Array.Empty<DebtAccount>(), _host.Debt)
                { Owner = this, Index = number });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { if (ReferenceEquals(_jump, jump)) _jump = null; }
    }

    /// <summary>
    /// ══ «🔍 اسکنِ کیو‌آر» ═══════════════════════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو: «اسکنر که اصلاً وجود ندارد، آن باید باشد — ببین کجاها
    /// اسکنِ هر حساب را جدا داشت در سایت، در این هم باشد.»
    ///
    /// رمزگشا (<c>QrReader</c>) از اول در برنامه بود ولی فقط بخشِ دوربین از آن
    /// استفاده می‌کرد و نتیجه‌اش «دوربینِ تازه» می‌شد. حالا همان رمزگشا این‌جا
    /// هم هست و نتیجه‌اش <b>باز کردنِ همان حساب</b> است — همان کاری که اسکنِ
    /// کیو‌آر در سایت می‌کند.
    ///
    /// ⚠️ عکس از خودِ دستگاه گرفته می‌شود، نه از دوربینِ زنده: پویشِ زنده
    /// کارِ بخشِ «دوربین‌ها» است و همان‌جا سرِ جایش هست. این‌جا همتای
    /// ‎camAddByQRImage‎ است — کیو‌آری که چاپ شده یا از آن عکس گرفته‌اید.
    /// </summary>
    /// <summary>
    /// «📱 کیو‌آر کد»ِ روی خودِ کارت — تا امروز دکمه‌اش بود و <b>هیچ فرمانی
    /// نداشت</b>: زده می‌شد و هیچ اتفاقی نمی‌افتاد.
    ///
    /// همان کیو‌آری که از داخلِ حساب ساخته می‌شود، ولی بی‌آن‌که لازم باشد اول
    /// حساب را باز کنی — دقیقاً مثلِ کارت‌های سایت که دکمهٔ کیو‌آرِ خودشان را
    /// دارند.
    /// </summary>
    [RelayCommand]
    private Task ShowCardQrAsync(DebtorCardViewModel? card) =>
        CrashGuard.RunAsync("کیو‌آر", async () =>
        {
            if (card is null) return;
            if (!Entitlements.Gate(_host, Entitlements.QrLive)) return;

            // ══ تمامِ حساب داخلِ خودِ کیو‌آر ══════════════════════════════
            // مثلِ کیو‌آرِ صفحهٔ شخص: عکسِ حساب فشرده می‌شود و در تکهٔ ‎#d=…‎ی
            // نشانی می‌نشیند؛ صفحهٔ ‎view/‎ آن را نشان می‌دهد. نه رمز، نه سرور.
            //
            // ⚠️ کارت فقط جمع‌ها را دارد، پس ردیف‌ها همین‌جا از دیتابیس خوانده
            // می‌شوند — وگرنه مشتری جدولی خالی می‌دید.
            //
            // ⚠️ و فقط دفترِ <b>خودِ حساب</b> خوانده می‌شود، نه هر دو. پیش از
            // این ‎FuelRows.Concat(MoneyRows)‎ بود، یعنی لیترِ دفترِ تیل با
            // افغانیِ دفترِ پول در یک جدول و یک جمع می‌افتاد و عددِ کیو‌آر با
            // عددِ داخلِ همان حساب فرق می‌کرد — همان «چیزِ اشتباه»ی که گزارش شد.
            var full = await _host.Debtors.LoadFullAsync(card.Entity.Id);
            var main = full?.MainAccount;
            var snap = main is null
                ? new AcctSnapshot { Name = card.Name, Kind = "قرض‌دار", Date = Shamsi.Today() }
                : AcctSnapshots.ForDebtAccount(card.Name, null, main, _host.Debt);

            var live = main is null ? "" : await AcctLive.EnsureAsync(_host, main);

            var link = AcctLive.LinkFor(_host, snap, AcctLink.Build(card.Entity.Id), live);

            var png = await Task.Run(() => QrWriter.EncodePng(link));
            var hint = AcctLive.Hint(_host, live);

            await Dialogs.ShowQrAsync("📲 " + card.Name, link, png, hint);
        });

    /// <summary>
    /// «⏳ مدت عضویت همه» — همتای ‎openMembershipList()‎ی سایت.
    /// ⚠️ این دکمه تا امروز **هیچ فرمانی نداشت**؛ زده می‌شد و هیچ اتفاقی
    /// نمی‌افتاد.
    /// </summary>
    [RelayCommand]
    private void ShowMembership() =>
        ShowSub(SubSections.FirstOrDefault(s => s.Id == "membership"));

    /// <summary>
    /// حسابِ یک شخص را با شناسه‌اش باز کن — راهی که بخش‌های دیگر («قرض‌های
    /// دسته‌جمعی») با آن می‌گویند «این خط را باز کن».
    /// ⚠️ جست‌وجو ممکن است فهرست را باریک کرده باشد؛ پس اول تازه می‌شود.
    /// </summary>
    public async Task OpenPersonAsync(long id)
    {
        var card = Cards.FirstOrDefault(c => c.Entity.Id == id);
        if (card is null && _large && Search.Length == 0 && _directoryPath == _host.DbPath)
        {
            // A linked account can be anywhere in the ledger. Reloading the
            // visible page cannot resolve an ID outside it.
            await OpenIdAsync(id);
            return;
        }
        if (card is null)
        {
            Search = "";
            await RefreshAsync();
            card = Cards.FirstOrDefault(c => c.Entity.Id == id);
        }
        if (card is null && _large) card = await LookupAsync(id, false);
        if (card is not null) await OpenAsync(card);
    }

    [RelayCommand]
    private Task ScanQrAsync() => CrashGuard.RunAsync("اسکن کیو‌آر", async () =>
    {
        var path = await Dialogs.PickImageAsync("عکسِ کیو‌آرِ حساب را انتخاب کنید");
        if (string.IsNullOrWhiteSpace(path)) return;

        var text = await Task.Run(() => QrReader.DecodeFile(path));
        if (string.IsNullOrWhiteSpace(text))
        {
            _host.Toast("در این عکس کیو‌آری پیدا نشد", ToastKind.Warn);
            return;
        }

        var link = AcctLink.Parse(text);
        if (link is null)
        {
            _host.Toast("این کیو‌آر نشانیِ حساب نیست", ToastKind.Warn);
            return;
        }

        var card = Cards.FirstOrDefault(c => c.Entity.Id == link.Value.PersonId);
        if (card is null && _large) card = await LookupAsync(link.Value.PersonId, true);
        if (card is null)
        {
            // ممکن است جست‌وجو فهرست را باریک کرده باشد، یا حساب مالِ همین
            // بخش نباشد (قرض‌دار ⇄ بی‌فاکتور).
            _host.Toast("حسابی با این کیو‌آر در این فهرست نیست", ToastKind.Warn);
            return;
        }

        await OpenAsync(card);

        // اگر کیو‌آر مالِ یک حسابِ فرعی بود، همان حساب باز شود، نه حسابِ اصلی.
        if (link.Value.SubId is { } sid && Person?.Entity.Id == card.Entity.Id && PersonOpen)
        {
            var acct = Person.Accounts.FirstOrDefault(a => a.Entity.LegacySubId == sid);
            if (acct is not null) Person.Current = acct;
        }
    });

    /// <summary>
    /// «→ قبلی» و «بعدی ←»ی سربرگ — همتای ‎navigatePerson(±1)‎ی سایت.
    ///
    /// روی همان فهرستِ <b>نمایش‌داده‌شده</b> راه می‌رود (پس با جست‌وجو هم
    /// جابه‌جا می‌شود) و در دو سرِ فهرست می‌ایستد، نه این‌که دور بزند —
    /// همان رفتاری که سایت دارد.
    /// </summary>
    public async Task NavigatePersonAsync(int delta)
    {
        var id = Person?.Entity.Id;
        if (id is null || Cards.Count == 0) return;

        var at = -1;
        for (var i = 0; i < Cards.Count; i++)
            if (Cards[i].Entity.Id == id) { at = i; break; }
        if (at < 0) return;

        var next = at + delta;
        if (next < 0 || next >= Cards.Count) return;

        if (Person is not null) await Person.FlushAsync();
        await OpenAsync(Cards[next]);
    }

        /// ⚠️ ‎AllowConcurrentExecutions‎ لازم است: ‎AsyncRelayCommand‎ی پیش‌فرض تا
    /// پایانِ یک اجرا ‎CanExecute‎ را ‎false‎ می‌کند و کلیکِ بعدی بلعیده می‌شود —
    /// همان «کلیکِ اول هیچ کاری نمی‌کند».
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OpenAsync(DebtorCardViewModel? card) =>
        card is null ? Task.CompletedTask : OpenIdAsync(card.Entity.Id);

    private async Task OpenIdAsync(long id)
    {
        _jump?.Cancel();
        _opening?.Cancel();
        using var opening = new CancellationTokenSource();
        _opening = opening;
        var ledger = _host.DbPath;
        Debtor? full;
        try
        {
            // SQLite reads synchronously even through its async provider.
            var (debtors, calc) = (_host.Debtors, _host.Debt);
            full = await Task.Run(() => debtors.LoadForOpenAsync(id, _noInvoice, calc, opening.Token), opening.Token);
        }
        catch (OperationCanceledException) when (opening.IsCancellationRequested) { return; }
        finally
        {
            if (ReferenceEquals(_opening, opening)) _opening = null;
        }
        if (full is null || full.IsNoInvoice != _noInvoice || full.DeletedAt != null
            || opening.IsCancellationRequested || ledger != _host.DbPath) return;
        // همان صفحه، دادهٔ تازه — چرایی‌اش بالای ‎PersonOpen‎
        if (Person is null) Person = new PersonViewModel(_host, full, this);
        else Person.Load(full);
        PersonOpen = true;

        // ══ یادگیری، خاموش و بی‌سروصدا ══════════════════════════════════════
        // خواستهٔ صریحِ صاحب ریپو: «آموزش صدا را از همه جا حذف کن — آموزش چیه،
        // باید خودش بفهمه.» پس صفحهٔ آموزش و دکمه‌اش رفتند و هیچ توستی هم
        // نمی‌گوید «یادم دادی».
        //
        // ولی خودِ یادگیری ماند و عمداً: موتورِ صدا اثرِ صداست، نه تشخیصِ گفتار.
        // اگر هیچ صدایی ثبت نشود، دکمهٔ مایکروفون برای همیشه هیچ‌کس را
        // نمی‌شناسد. حالا همان کارِ همیشگیِ کاربر — گفتنِ نام و بعد باز کردنِ
        // حساب — خودش برنامه را یاد می‌دهد، بی آن‌که کاربر چیزی ببیند یا
        // کاری کند.
        var teach = _pendingTeach;
        _pendingTeach = null;
        if (teach is not null)
            await _host.Voice.EnrollAsync(AccountKey(full.Id), full.Name ?? "", teach);
    }

    /// <summary>کلیدِ صدا برای حسابِ اصلیِ یک شخص — همان ‎p&lt;id&gt;‎ی نسخهٔ وب.</summary>
    private static string AccountKey(long debtorId) => VoiceKeys.Of(debtorId);

    /// <summary>
    /// بازکردنِ حسابی که صدا آن را شناخت — ‎_vxOpenKey‎.
    ///
    /// ⚠️ اگر کلید به یک **زیرحساب** اشاره کند، همان زیرحساب انتخاب می‌شود نه
    /// حسابِ اصلی: صدای «موترِ دومِ کریم» باید دفترِ همان موتر را باز کند،
    /// وگرنه کاربر باز هم باید دستی بگردد.
    /// </summary>
    private async Task<bool> OpenByVoiceKeyAsync(string key)
    {
        var parsed = VoiceKeys.Parse(key);
        if (parsed is null) return false;

        var card = _all.FirstOrDefault(c => c.Entity.Id == parsed.Value.Debtor);
        if (card is null && _large) card = await LookupAsync(parsed.Value.Debtor, false);
        if (card is null) return false;

        await OpenAsync(card);

        if (!PersonOpen || Person?.Entity.Id != card.Entity.Id) return false;
        if (parsed.Value.Account is { } acctId)
        {
            var acct = Person.Accounts.FirstOrDefault(a => a.Entity.Id == acctId);
            if (acct is not null) Person.Current = acct;
        }
        return true;
    }

    /// <summary>
    /// ‎_vxOfflineSearch‎ — بگو، بشنو، حساب باز شود.
    ///
    /// هیچ سروری در کار نیست: صدا روی همین دستگاه به ویژگی تبدیل می‌شود و با
    /// صداهای ثبت‌شده مقایسه می‌گردد. پس بی‌اینترنت هم کار می‌کند.
    /// </summary>
    [RelayCommand]
    private async Task VoiceSearchAsync()
    {
        if (Listening) return;
        Listening = true;
        VoiceStatus = "🎤 نام را بگویید…";
        try
        {
            var pcm = await new MicRecorder().RecordAsync();
            if (pcm is null)
            {
                _host.Toast("🎤 مایکروفون باز نشد — دسترسیِ ویندوز را بررسی کنید", ToastKind.Error);
                return;
            }

            var feat = VoiceEngine.Features(pcm);
            if (feat is null)
            {
                _host.Toast("🎤 چیزی شنیده نشد — نزدیک‌تر و بلندتر بگویید", ToastKind.Error);
                return;
            }

            _pendingTeach = feat;

            // حساب‌های پاک‌شده کنار می‌روند (‎_vxLiveKey‎): کلیدِ صدا می‌ماند ولی
            // حسابش دیگر نیست، و بازکردنِ حسابِ نبوده هیچ معنایی ندارد.
            // کلیدهای زندهٔ هر شخص: حسابِ اصلی و همهٔ زیرحساب‌هایش. صدایی که
            // به حسابِ پاک‌شده اشاره کند کنار می‌رود (‎_vxLiveKey‎).
            var alive = new HashSet<string>();
            foreach (var c in _all)
            {
                alive.Add(VoiceKeys.Of(c.Entity.Id));
                foreach (var a in c.Accounts)
                    if (a.MainOfDebtorId is null) alive.Add(VoiceKeys.Of(c.Entity.Id, a.Id));
            }
            var candidates = await _host.Voice.MatchAsync(feat);
            if (_large)
            {
                var ledger = _host.DbPath;
                foreach (var m in candidates)
                {
                    if (alive.Contains(m.Key) || VoiceKeys.Parse(m.Key) is not { } key) continue;
                    if (await Task.Run(() => _host.Debtors.LiveKeyAsync(_noInvoice, key.Debtor, key.Account)))
                        alive.Add(m.Key);
                    if (ledger != _host.DbPath) return;
                }
            }
            var matches = candidates.Where(m => alive.Contains(m.Key)).ToList();

            if (matches.Count == 0)
            {
                _host.Toast("🎤 نشناختم — نام را بنویسید", ToastKind.Warn);
                return;
            }

            if (!VoiceDataService.IsSure(matches))
            {
                // مطمئن نیست: به‌جای حدس زدن، فهرست را روی نامزدها می‌بندد تا
                // کاربر با یک زدن هم کارش راه بیفتد هم به برنامه یاد بدهد.
                var names = matches.Take(3).Select(m => m.Name).Where(x => x.Length > 0).ToList();
                Search = names.Count == 1 ? names[0] : "";
                _host.Toast("🎤 مطمئن نیستم — " + (names.Count > 0
                    ? "کدام‌شان بود؟ " + string.Join(" · ", names)
                    : "نام را بنویسید"), ToastKind.Warn);
                return;
            }

            var best = matches[0];
            _pendingTeach = null;                    // شناخت؛ چیزی برای یاد دادن نمانده
            if (!await OpenByVoiceKeyAsync(best.Key)) return;
            _host.Toast("🎤 " + best.Name, ToastKind.Ok);
        }
        finally
        {
            Listening = false;
            VoiceStatus = "";
        }
    }

    [RelayCommand]
    private async Task BackAsync()
    {
        _opening?.Cancel();
        if (Person is not null) await Person.FlushAsync();
        PersonOpen = false;
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task AddDebtorAsync()
    {
        // ══ «افزودن قرض‌دار» — همان کادرِ کوچکِ سایت ═════════════════════════
        //
        // خواستهٔ صریحِ صاحب ریپو (با عکسِ خودِ سایت): «تا قرض‌دار اسمش را
        // نوشت» — یعنی زدنِ دکمه یک کادرِ نام باز کند، نه این‌که نام لای
        // کادرهای بالای صفحه تایپ شود. در سایت هم ‎addPersonModal‎ فقط یک
        // کادرِ «نام» دارد؛ شماره بعداً داخلِ خودِ حساب نوشته می‌شود.
        var name = NewName.Trim();
        if (name.Length == 0)
            name = (await Dialogs.PromptAsync("افزودن قرض‌دار", "نام:", "", "✔ افزودن") ?? "").Trim();
        if (name.Length == 0) { _host.Toast("نام را وارد کنید", ToastKind.Error); return; }

        // ⚠️ حسابِ تکراری ساخته نمی‌شود — عینِ ‎confirmAddPerson‎ی سایت: همان
        // حسابِ قبلی باز می‌شود و کاربر خبردار می‌شود.
        var norm = CompanyDataService.NormalizeName(name);
        // ⛔ از ‎_all‎ (همهٔ قرض‌داران)، نه ‎Cards‎ که پس از جست‌وجو فقط بخشی را دارد.
        var twin = _all.FirstOrDefault(c => CompanyDataService.NormalizeName(c.Name) == norm);
        if (_large)
        {
            var ledger = _host.DbPath;
            var existing = await Task.Run(() => _host.Debtors.FindDuplicate(_noInvoice, norm));
            if (ledger != _host.DbPath) return;
            if (existing != null) twin = new(existing, Array.Empty<DebtAccount>(), _host.Debt) { Owner = this };
        }
        if (twin is not null)
        {
            NewName = ""; NewPhone = "";
            _host.Toast("این حساب از قبل وجود دارد — همان حساب باز شد", ToastKind.Warn);
            await OpenAsync(twin);
            return;
        }

        await _host.Debtors.AddDebtorAsync(name, NewPhone.Trim(), _noInvoice);
        NewName = ""; NewPhone = "";
        await RefreshAsync();
        _host.Toast("✅ شخص افزوده شد", ToastKind.Ok);
    }

    public override async Task AfterUndoAsync()
    {
        if (PersonOpen && Person is { } p)
        {
            var full = await _host.Debtors.LoadFullAsync(p.Entity.Id);
            if (full is not null) { p.Load(full); return; }
            PersonOpen = false;               // خودِ حساب رفت ⇒ برگرد سرِ فهرست
        }
        await RefreshAsync();
    }

    /// <summary>
    /// ══ 🔕 «بی‌هشدار» از منوی راست‌کلیکِ کارت (۱۴۰۵/۰۷/۱۸) ══════════════════
    /// خواستهٔ صاحب ریپو: «بیرون از حساب، روی هدرِ قرض‌دار راست‌کلیک کنیم بیاد».
    /// کلید از نوارِ داخلِ حساب برداشته شد؛ این تنها درِ آن است. هیچ عددی عوض
    /// نمی‌شود — فقط هشدارها (زنگ، توست، سرور، تلگرام) از همان
    /// ‎StationSnapshot.Alerts‎ ساکت می‌شوند.
    /// </summary>
    [RelayCommand]
    private async Task ToggleMuteAsync(DebtorCardViewModel? card)
    {
        if (card is null) return;
        var on = !card.Muted;
        await _host.Debtors.SetNoAlertsAsync(card.Entity.Id, on);
        _host.Toast(on
            ? "🔕 «" + card.Name + "» بی‌هشدار شد — از این حساب هیچ هشداری نمی‌آید."
            : "🔔 هشدارهای «" + card.Name + "» دوباره روشن شد.");
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task DeleteDebtorAsync(DebtorCardViewModel? card)
    {
        if (card is null) return;
        // ⛔ «✕»ی کارت کلِ حساب را با همهٔ فرعی‌ها و ردیف‌ها می‌برد؛ یک کلیکِ
        // اشتباه نباید بی پرسش همه‌اش را به سطل بفرستد (شرکت و ورق هم می‌پرسند).
        if (!await Dialogs.ConfirmAsync("حذفِ قرض‌دار",
                "حسابِ «" + card.Name + "» با همهٔ حساب‌های فرعی و ردیف‌هایش حذف شود؟\n"
                + "تا ۱۵ روز از «تنظیمات ← سطل زباله» (یا ‎Ctrl+Z‎) برمی‌گردد.", "🗑 حذف", "نه"))
            return;
        await _host.Debtors.DeleteDebtorAsync(card.Entity.Id);
        await RefreshAsync();
    }
}
