using PumpYaqobi.App.Services;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.ViewModels;

/// <summary>
/// ══ بخش‌های «دفتری» ════════════════════════════════════════════════════════
/// هر بخشی که یک فهرستِ ردیفِ تاریخ‌دار است و با ماه فیلتر می‌شود:
/// گاوصندوق، صرافی، مصارف، چکنه، درآمدِ اضافی، میله‌زنی، تخلیهٔ تانکر…
///
/// یک‌جا نوشته می‌شود تا همهٔ این بخش‌ها مو‌به‌مو یک رفتار داشته باشند و
/// اصلاحِ یک نکته در همه‌شان با هم اعمال شود.
/// </summary>
public abstract partial class LedgerSectionViewModel<TRow, TEntity> : SectionViewModel, IRowBatchHost
    where TRow : RowViewModel
    where TEntity : EntityBase, ILedgerRow, new()
{
    protected LedgerSectionViewModel(string id, string iconKey, string title, LedgerService<TEntity> svc)
        : base(id, iconKey, title)
    {
        Service = svc;
        _month = _autoMonth = Shamsi.ThisMonth();
        // کشوی ماه فقط چیزی را که بخش با آن رندر می‌کند عوض می‌کند؛ خودِ منطق
        // دست‌نخورده می‌ماند — همان چیزی که سایت هم صریح نوشته.
        // ⚠️ «همهٔ ماه‌ها» هم یک گزینه است، مثلِ سایت — پس کلیدِ خالی/«1405/*»
        // هم باید بنشیند، نه این‌که نادیده گرفته شود.
        Picker = new YearMonthPicker(k => { if (k != Month) Month = k; }, "همهٔ ماه‌ها");
        //  «وقتی رفت رویشان آن نقطه‌ها بروند و دیگر دیده نشوند، مگر این‌که
        //  ماهِ دیگر عوض شود» — شرحش بالای ‎MonthDot‎.
        Picker.DotSeen += () =>
        {
            MonthDotStore.Ack(Id, Shamsi.ThisMonth());
            Picker.SetDot("");
        };
    }

    protected LedgerService<TEntity> Service { get; }

    /// <summary>
    /// ⚠️ ‎BulkRows‎ است، نه ‎ObservableCollection‎ی ساده: پر
    /// کردنِ ردیف‌ها یک خبر می‌دهد نه ‎n‎ خبر. همان چیزی که «یک ثانیه گیر
    /// کردنِ» بخش‌های پرجدول را می‌ساخت.
    /// </summary>
    public BulkRows<TRow> Rows { get; } = new();
    public ObservableCollection<string> Months { get; } = new();

    /// <summary>
    /// کشویِ «سال» + «ماه» — همتای ‎_ymSelectsHtml‎ی سایت.
    /// گزارشِ صاحب ریپو: «کادرِ کشویی سال هم نیست.» هیچ بخشی نداشت.
    /// ⚠️ ‎Months‎ی رشته‌ای هم مانده چون چند آزمون و چند بخشِ دیگر به آن بندند.
    /// </summary>
    public YearMonthPicker Picker { get; }

    [ObservableProperty] private string _month;
    [ObservableProperty] private string _search = "";

    private bool _restoringSelection;
    private string? _loadedKey;

    partial void OnMonthChanged(string value)
    {
        if (!_restoringSelection)
            _ = CrashGuard.RunAsync("خواندن ماه", ReloadRowsAsync);
    }

    // ══ نیمه‌شبِ آخرِ ماه: خودِ بخش به ماهِ تازه می‌رود ═══════════════════════
    //
    // پرسشِ صاحب ریپو (۱۴۰۵/۰۷/۰۷): «اتومات ماه که عوض بشه، ماه هم جدید
    // می‌شود با حساب‌های ماهِ جدید می‌آید یا نه؟»
    //
    // ⛔ تا امروز **نه**: ‎_month‎ یک بار در سازنده از ‎Shamsi.ThisMonth()‎
    // پر می‌شد (یعنی لحظهٔ باز شدنِ برنامه) و ‎DayChanged‎ فقط تاریخِ سربرگ و
    // نوار را از نو می‌ساخت. پس برنامه‌ای که شبِ آخرِ ماه باز مانده بود، فردا
    // هنوز جدولِ ماهِ گذشته را نشان می‌داد — و ردیفِ تازه (که تاریخش امروز
    // است) در آن نما نمی‌گنجید.
    //
    // ⚠️ **و ماهِ انتخابیِ خودِ کاربر دست نمی‌خورد.** ‎_autoMonth‎ همان ماهی
    // است که *برنامه* خودش گذاشته؛ اگر کاربر ماهِ دیگری (یا «همهٔ ماه‌ها») را
    // برگزیده باشد، ‎Month != _autoMonth‎ است و این‌جا هیچ کاری نمی‌شود. یک
    // جدولِ سه‌سال‌پیش که وسطِ کار زیرِ دستِ کاربر بپرد، باگ است نه راحتی.

    /// <summary>ماهی که خودِ برنامه گذاشته — نه چیزی که کاربر برگزیده.</summary>
    private string _autoMonth;

    public override void OnDayChanged()
    {
        var now = Shamsi.ThisMonth();
        var roll = MonthRoll.Decide(Month, _autoMonth, now);
        _autoMonth = now;
        if (roll)
        {
            if (!Months.Contains(now)) Months.Insert(0, now);
            Picker.Adopt(now);
            Month = now;                            // خودش ‎ReloadRowsAsync‎ را می‌زند
        }
        //  ⚠️ حتی بی جابه‌جایی (کاربر ماهِ دیگری را برگزیده بود): ماه عوض شد،
        //  پس نقطه هم باید بیاید.
        RefreshDot();
    }

    /// <summary>
    /// نقطهٔ سرخِ کشوی ماه — از ماه‌هایی که داده دارند و آن‌چه کاربر دیده
    /// (<see cref="MonthDot.MarkOf"/>). فقط در حافظه و یک فایلِ کوچکِ خوانده‌شده؛
    /// هیچ دستورِ دیتابیسی نمی‌زند.
    /// </summary>
    private void RefreshDot() =>
        Picker.SetDot(MonthDot.MarkOf(_dataMonths, Shamsi.ThisMonth(), MonthDotStore.SeenOf(Id)));
    partial void OnSearchChanged(string value) => ApplyFilter();

    /// <summary>ردیفِ دیتابیس ← ردیفِ جدول.</summary>
    protected abstract TRow Wrap(TEntity e);

    /// <summary>ردیفِ خالیِ تازه‌ای که دکمهٔ «ردیفِ تازه» می‌سازد.</summary>
    protected virtual TEntity NewEntity() => new() { DateShamsi = Shamsi.Today() };

    /// <summary>جمع‌های بالای صفحه — هر بخش خودش می‌داند.</summary>
    protected virtual void Recalc() { }

    /// <summary>
    /// ══ ردیفِ «جمله»ی ته جدول ═══════════════════════════════════════════════
    /// همتای ‎&lt;tfoot class="xls-foot"&gt;‎ی سایت. هر بخش خانه‌های خودش را
    /// می‌دهد؛ بخشی که جمع معنا ندارد (فهرست‌های فقط‌خواندنی) چیزی نمی‌دهد و
    /// نوار اصلاً دیده نمی‌شود.
    /// </summary>
    protected virtual IReadOnlyList<TotalCell> BuildTotals() => Array.Empty<TotalCell>();

    public IReadOnlyList<TotalCell> TotalCells => BuildTotals();
    public bool HasTotals => TotalsReady && TotalCells.Count > 0;

    /// <summary>جمع‌های بالای صفحه + ردیفِ «جمله»، با هم و همیشه هم‌زمان.</summary>
    private bool _hidden;
    private bool _resumeTotals;

    protected override void OnVisibilityChanged(bool shown)
    {
        _hidden = !shown;
        if (!shown && _summing is not null)
        {
            _resumeTotals = true;
            _summing.Cancel();
        }
        if (shown && _resumeTotals) RecalcAll();
    }

    private void RecalcAll()
    {
        _resumeTotals = _hidden;
        if (_hidden) return;
        _summing?.Cancel();
        _summing = null;
        if (IsPaged)
        {
            TotalsStatus = "محاسبهٔ جمع کل…";
            _summaryVersion = DataVersion.Current;
            _summing = new CancellationTokenSource();
            TotalsTask = UpdateFullAsync(_summing);
            return;
        }
        TotalsStatus = "";
        Recalc();
        NotifyTotals();
    }

    private void NotifyTotals()
    {
        OnPropertyChanged(nameof(TotalCells));
        OnPropertyChanged(nameof(HasTotals));
    }

    /// <summary>فیلترِ جست‌وجو — بخش‌هایی که ستونِ نام دارند بازنویسی‌اش می‌کنند.</summary>
    protected virtual void ApplyFilter() { }

    protected override async Task LoadAsync()
    {
        _totalsByFilter.Clear();
        Months.Clear();
        _dataMonths = await Service.MonthsAsync();
        foreach (var m in _dataMonths) Months.Add(m);
        if (!Months.Contains(Month)) Months.Insert(0, Month);
        Picker.Load(Months, Month);
        RefreshDot();
        await ReloadRowsAsync();
    }

    /// <summary>
    /// ══ بازگشت به بخش: فهرستِ ماه‌ها هم، نه فقط ردیف‌ها ══════════════════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۶): «داخلِ پارچه‌ها تاریخ‌های گذشته رو زدم و
    /// حساب‌های قدیم رو می‌رسوندم… اما مصارف، گاوصندوق و بخش‌های دیگه اون ماه رو
    /// توی لیستِ ماه‌هاشون نمیاره.»
    ///
    /// ⛔ ریشه: فهرستِ ماه‌ها فقط سرِ نخستین بار شدن ساخته می‌شد و بازگشت فقط
    /// ردیف‌ها را دوباره می‌خواند. ماهی که بخشِ **دیگری** (پارچه ⇒ ورق ⇒ این دفتر)
    /// با تاریخِ گذشته ساخت، هرگز در کشویی نمی‌آمد. حالا بازگشت همان
    /// <see cref="LoadAsync"/> است: ماه‌های تازه می‌آیند و ⚠️ ماهِ جلوی چشمِ
    /// کاربر دست نمی‌خورد (‎Month‎ خوانده و همان نگه داشته می‌شود).
    /// ⚡ فقط با دادهٔ عوض‌شده صدا زده می‌شود (ترمزِ ‎Version‎ی ‎ActivationOnlyReadsDb‎).
    /// </summary>
    protected Task ReloadWithMonthsAsync() => LoadAsync();

    /// <summary>
    /// کلیدی که به دیتابیس می‌رود: «1405/07» یک ماه، «1405/*» همهٔ ماه‌های آن
    /// سال، و خالی یعنی همهٔ سال‌ها — همان سه حالتِ کشویِ سایت.
    /// </summary>
    protected string MonthFilter => YearMonthPicker.IsAll(Month)
        ? YearMonthPicker.AllOfYear(Month) is { Length: > 0 } y ? y + "/" : ""
        : Month;

    protected Task ReloadRowsAsync() => LoadWindowAsync(null, false, false);

    [ObservableProperty] private bool _isPaged;
    [ObservableProperty] private bool _hasPreviousPage;
    [ObservableProperty] private bool _hasNextPage;
    [ObservableProperty] private bool _readingPage;
    [ObservableProperty] private string _totalsStatus = "";
    public bool TotalsReady => TotalsStatus.Length == 0;
    public Task TotalsTask { get; private set; } = Task.CompletedTask;
    private CancellationTokenSource? _summing;
    private int _request;
    private string _selected = "";
    private LedgerCursor? _first;
    private LedgerCursor? _last;
    private long _summaryVersion = -1;
    private readonly Dictionary<string, Action> _totalsByFilter = new();
    private (long Version, int Generation, string Today) _cacheKey;

    partial void OnTotalsStatusChanged(string value)
    {
        OnPropertyChanged(nameof(TotalsReady));
        OnPropertyChanged(nameof(HasTotals));
    }

    [RelayCommand] private Task FirstPageAsync() => LoadWindowAsync(null, false, true);
    [RelayCommand] private Task LastPageAsync() => LoadWindowAsync(null, true, true);
    [RelayCommand] private Task PreviousPageAsync() => HasPreviousPage ? LoadWindowAsync(_first, true, true) : Task.CompletedTask;
    [RelayCommand] private Task NextPageAsync() => HasNextPage ? LoadWindowAsync(_last, false, true) : Task.CompletedTask;

    private async Task FlushPageAsync()
    {
        if (!Rows.Any(row => row.IsDirty)) return;
        foreach (var row in Rows.Where(r => r.IsDirty).ToArray())
            await row.FlushAsync();
        if (Rows.Any(row => row.IsDirty))
            throw new InvalidOperationException("ذخیرهٔ ردیف کامل نشد. دوباره تلاش کنید.");
    }

    private async Task LoadWindowAsync(LedgerCursor? cursor, bool backwards, bool paging)
    {
        if (paging && ReadingPage) return;
        var request = ++_request;
        var generation = RowViewModel.LedgerGeneration;
        var filter = MonthFilter;
        try
        {
            // Do not restyle all grid cells twice for a synchronous read.
            var flush = FlushPageAsync();
            if (!flush.IsCompleted) ReadingPage = true;
            await flush;
            if (request != _request || generation != RowViewModel.LedgerGeneration) return;
            var pending = Service.ReadPageAsync(filter, cursor, backwards);
            if (!pending.IsCompleted) ReadingPage = true;
            var page = await pending;
            if (request != _request || generation != RowViewModel.LedgerGeneration) return;
            if (cursor != null && page.Items.Count == 0)
            {
                // Another operator removed the rest of the range. Refresh from the start.
                await ReloadRowsAsync();
                return;
            }
            var items = page.Items.Select(e => Track(Wrap(e))).ToArray();
            var same = paging && IsPaged && page.Paged && _selected == filter &&
                       _summaryVersion == DataVersion.Current;
            _loadedKey = Month;
            _selected = filter;
            HasPreviousPage = page.HasPrevious;
            HasNextPage = page.HasNext;
            IsPaged = page.Paged;
            _first = page.Items.Count == 0 ? null : new(page.Items[0].DateKey, page.Items[0].Id);
            _last = page.Items.Count == 0 ? null : new(page.Items[^1].DateKey, page.Items[^1].Id);
            Rows.ResetTo(items);
            ApplyFilter();
            if (same) return;
            if (IsPaged && _cacheKey == (DataVersion.Current, generation, Shamsi.Today()) &&
                _totalsByFilter.TryGetValue(filter, out var repeat))
            {
                _summing?.Cancel();
                _summing = null;
                _summaryVersion = DataVersion.Current;
                repeat();
                TotalsStatus = "";
                TotalsTask = Task.CompletedTask;
                NotifyTotals();
            }
            else RecalcAll();
        }
        catch
        {
            // A failed flush/read must not label the old rows with a different month.
            if (request == _request && generation == RowViewModel.LedgerGeneration &&
                _loadedKey is { } previous && previous != Month)
            {
                _restoringSelection = true;
                try { Month = previous; Picker.Adopt(previous); }
                finally { _restoringSelection = false; }
            }
            throw;
        }
        finally { if (request == _request) ReadingPage = false; }
    }

    // The worker runs the original decimal calculators on every matching row.
    // The UI only receives the completed result, never a page subtotal.
    protected abstract Action CalculateFull(IEnumerable<TEntity> source);

    private async Task UpdateFullAsync(CancellationTokenSource owner)
    {
        var token = owner.Token;
        var generation = RowViewModel.LedgerGeneration;
        var selected = _selected;
        var key = (DataVersion.Current, generation, Shamsi.Today());
        try
        {
            // Avoid starting a multi-million-row scan during navigation or typing.
            // SaveEntityAsync schedules a fresh calculation after a successful edit.
            await Task.Delay(RowViewModel.SaveDelayMs + 100, token);
            if (generation != RowViewModel.LedgerGeneration || token.IsCancellationRequested) return;
            if (Rows.Any(row => row.IsDirty))
            {
                TotalsStatus = "در انتظار ذخیرهٔ ردیف‌ها";
                _summaryVersion = -1;
                return;
            }
            var revision = DataVersion.FinancialSummary;
            var publish = await Task.Run(() => Service.FoldSummary(selected, CalculateFull, token), token);
            if (token.IsCancellationRequested || generation != RowViewModel.LedgerGeneration ||
                _selected != selected || !IsPaged) return;
            if (Rows.Any(row => row.IsDirty))
            {
                TotalsStatus = "در انتظار ذخیرهٔ ردیف‌ها";
                _summaryVersion = -1;
                return;
            }
            if (revision != DataVersion.FinancialSummary || key.Item3 != Shamsi.Today())
            {
                RecalcAll();
                return;
            }
            if (key == (DataVersion.Current, generation, Shamsi.Today()))
            {
                if (_cacheKey != key || _totalsByFilter.Count >= 8) _totalsByFilter.Clear();
                _cacheKey = key;
                _totalsByFilter[selected] = publish;
            }
            publish();
            TotalsStatus = "";
            NotifyTotals();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested && generation == RowViewModel.LedgerGeneration)
            {
                _summaryVersion = -1;
                TotalsStatus = "محاسبهٔ جمع کامل نشد";
                SaveGuard.ReportFailure(ex.Message);
            }
        }
        finally
        {
            if (_summing == owner) _summing = null;
            owner.Dispose();
        }
    }

    protected async Task<IReadOnlyList<TEntity>> ReportRowsAsync()
    {
        if (ReadingPage) throw new InvalidOperationException("صبر کنید تا بارگذاری کامل شود.");
        if (!IsPaged) return Rows.Select(EntityOf).ToList();
        var request = _request;
        var generation = RowViewModel.LedgerGeneration;
        await FlushPageAsync();
        if (request != _request || generation != RowViewModel.LedgerGeneration)
            throw new InvalidOperationException("دفتر تغییر کرد. گزارش را دوباره باز کنید.");
        return Service.ReportRows(_selected);
    }

    // ══ ماهِ تازه خالی است؛ ماهِ پیش سرِ جایش است ══════════════════════════
    //
    // ⛔ این دفترها ماه‌به‌ماه‌اند و ماهِ تازه عمداً خالی شروع می‌شود. تا
    // ۱۴۰۵/۰۷/۱۳ یک نوارِ «ماهِ فلان تازه شروع شده… هیچ چیزی پاک نشده» بالای
    // صفحه این را می‌گفت؛ صاحب ریپو همان مدل را نخواست و جایش نقطهٔ سرخ روی
    // کشوی ماه آمد (‎MonthDot‎ و ‎RefreshDot‎ی بالا).
    // ⚠️ ماه خودکار جابه‌جا نمی‌شود: ردیفِ تازه جایش در ماهِ جاری است.

    /// <summary>ماه‌هایی که واقعاً ردیف دارند — تازه‌ترین اول.</summary>
    private List<string> _dataMonths = new();

    /// <summary>ذخیرهٔ یک ردیف — تنها همان ردیف، نه کلِ جدول.</summary>
    public virtual async Task SaveEntityAsync(TEntity e)
    {
        if (e.Id == 0) await Service.AddAsync(e);
        else await Service.UpdateAsync(e);
        RecalcAll();
    }

    /// <summary>
    /// پیش از برداشتنِ یک ردیف — برای دفترهایی که ردیفِ خودکاری جای دیگری
    /// ساخته‌اند و باید همان‌جا هم برداشته شود (مثلِ صرافی ← حسابِ شرکت).
    /// </summary>
    protected virtual Task BeforeDeleteAsync(TEntity e) => Task.CompletedTask;

    [RelayCommand]
    protected async Task AddRowAsync()
    {
        var e = NewEntity();
        //  ⛔ ماهِ جلوی چشم ≠ ماهِ جاری ⇒ ردیف مالِ همان ماه است، نه امروز
        //  (۱۴۰۵/۰۷/۱۸ — «هر ماه حساب‌های جدای خودش را دارد»). «همهٔ ماه‌ها» همان امروز.
        if (!YearMonthPicker.IsAll(Month) && Month != Shamsi.ThisMonth()
            && Shamsi.MonthKey(e.DateShamsi) != Month)
        {
            //  «روزِ بعد از آخرین ردیفِ همان ماه» (۱۴۰۵/۰۷/۱۸، دوم) — تاریخ‌ها از
            //  دیسک، پس از نشستنِ تایپِ در صف، تا تاریخِ همین حالا ویرایش‌شده هم شمرده شود.
            foreach (var r in Rows.ToList())
                try { await r.FlushAsync(); } catch { }
            var dates = await Service.DatesInMonthAsync(Month);
            e.DateShamsi = Shamsi.NextInMonth(Month, dates);
        }
        await Service.AddAsync(e);
        var mk = Shamsi.MonthKey(e.DateShamsi);
        // ردیفِ تازه در نمایی که جلوی چشم است می‌گنجد؟ («همهٔ ماه‌های ۱۴۰۵»
        // هم یک نماست، پس ردیفِ همان سال نباید نما را عوض کند.)
        var year = YearMonthPicker.AllOfYear(Month);
        var fits = YearMonthPicker.IsAll(Month)
            ? year.Length == 0 || mk.StartsWith(year + "/", StringComparison.Ordinal)
            : mk == Month;
        if (!fits)
        {
            if (!Months.Contains(mk)) Months.Insert(0, mk);
            Month = mk;                       // خودش ReloadRowsAsync را صدا می‌زند
            Picker.Adopt(mk);
        }
        else
        {
            Rows.Add(Track(Wrap(e)));
            RecalcAll();
        }
    }

    /// <summary>
    /// ══ «📅 ماه جدید» — ‎addExpenseMonth()‎ی سایت ═══════════════════════════
    ///
    /// گزارشِ صاحب ریپو: «کادرها ماهِ بعد کار نمی‌کند.» علتش این بود که فهرستِ
    /// ماه‌ها فقط ماه‌هایی را دارد که <b>داده</b> دارند؛ ماهِ بعد تا وقتی
    /// ردیفی نداشته باشد اصلاً در کشویی نیست. در سایت دکمهٔ «🗓️ ماه جدید»
    /// همین کار را می‌کند و در نیتیو دکمه‌اش بود ولی <b>هیچ فرمانی نداشت</b>.
    ///
    /// منطقش مو‌به‌مو همان سایت است: تازه‌ترین ماه را بردار، یکی جلو ببر (با
    /// چرخشِ سال در ماهِ ۱۲)، و یک ردیفِ خالی به تاریخِ روزِ اولِ همان ماه بساز.
    /// </summary>
    /// <summary>
    /// ══ «📅 ماه جدید» ═══════════════════════════════════════════════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو: «کلیک → دیالوگِ انتخابِ سال و ماه → تأیید →
    /// ماه در Data Layer ایجاد شود → همان ماه فعال شود → بدون Restart.»
    ///
    /// پیش از این دو مشکل داشت: اولش هیچ فرمانی نداشت، بعد هم که وصل شد
    /// بی‌سروصدا ماهِ بعدی را می‌ساخت و کاربر هیچ انتخابی نداشت.
    ///
    /// ⚠️ ماهِ تکراری ساخته نمی‌شود — خودِ دیالوگ ماه‌های موجود را می‌داند و
    /// دکمه‌اش را خاموش می‌کند. این‌جا هم بارِ دوم بررسی می‌شود، چون بینِ باز
    /// شدنِ دیالوگ و تأیید ممکن است چیزی عوض شده باشد.
    /// </summary>
    [RelayCommand]
    protected async Task NewMonthAsync()
    {
        // ══ «📅 ماه جدید» — مو‌به‌مو مثلِ ‎addExpenseMonth()‎ی سایت ═══════════
        //
        // ⚠️ این‌جا یک‌بار دیالوگِ «سال و ماه را انتخاب کن» گذاشته شد. سایت
        // چنین چیزی ندارد و صاحب ریپو با عکس همین را نشان داد: دکمه بی هیچ
        // پرسشی **ماهِ بعدیِ آخرین ماه** را باز می‌کند و پیام می‌دهد
        // «✅ جدول ماه ‎<نام ماه>‎ باز شد».
        //
        // «باز کردن» یعنی یک ردیفِ خالیِ روزِ اولِ همان ماه — در سایت هم
        // همین است (‎DB.expenses.push({date: nextDate, ...})‎)، چون ماه تا
        // ردیفی نداشته باشد در کشویی پیدا نمی‌شود.
        var latest = Months.Where(m => m.Any(char.IsDigit))
                           .OrderByDescending(m => m, StringComparer.Ordinal)
                           .FirstOrDefault();

        string next;
        if (latest is { Length: > 0 })
        {
            var p = Shamsi.ToEnDigits(latest).Split('/');
            var yr = int.TryParse(p.ElementAtOrDefault(0), out var y) ? y : 1403;
            var mo = int.TryParse(p.ElementAtOrDefault(1), out var m) ? m : 1;
            mo++;
            if (mo > 12) { mo = 1; yr++; }
            next = $"{yr:0000}/{mo:00}";
        }
        else next = Shamsi.ThisMonth();

        if (!Months.Contains(next))
        {
            var e = NewEntity();
            e.DateShamsi = next + "/01";
            await Service.AddAsync(e);
            Months.Insert(0, next);
        }

        //  عوض شدنِ ماه خودش ‎ReloadRowsAsync‎ را می‌زند؛ بارِ دوم فقط وقتی
        //  همان ماه بود (دو بار خواندنِ همان دفتر کندی بود، نه احتیاط).
        var same = Month == next;
        Month = next;
        Picker.Adopt(next);
        if (same) await ReloadRowsAsync();
        Toast?.Invoke("✅ جدول ماه " + Shamsi.MonthLabel(next) + " باز شد");
    }

    /// <summary>پیامِ کوتاهِ گوشهٔ صفحه — بخشی که میزبان دارد وصلش می‌کند.</summary>
    public Action<string>? Toast { get; set; }


    [RelayCommand]
    protected async Task DeleteRowAsync(TRow? row)
    {
        if (row is null) return;
        await row.RetireWhileAsync(async () =>
        {
            await BeforeDeleteAsync(EntityOf(row));
            await Service.DeleteAsync(EntityIdOf(row));
        });
        Rows.Remove(row);
        if (IsPaged && Rows.Count == 0) await ReloadRowsAsync();
        else RecalcAll();
    }

    public int RowCount => Rows.Count;

    /// <summary>نوارِ «➕ ردیف / ➕➕ چندتایی»ِ پایینِ همین دفتر.</summary>
    public override System.Windows.Input.ICommand? RowAddCommand => AddRowCommand;

    /// <summary>‎Ctrl+عدد‎ — همان ‎AddRowAsync‎، فقط ‎n‎ بار.</summary>
    public async Task AddRowsAsync(int count)
    {
        for (var i = 0; i < count; i++) await AddRowAsync();
    }

    /// <summary>
    /// ‎Shift+عدد‎ — ‎n‎ ردیفِ آخرِ <b>همان چیزی که روی صفحه دیده می‌شود</b>.
    /// ردیفِ کافی نبود، هیچ (نه خطا، نه حذفِ ناقص).
    /// </summary>
    public IReadOnlyList<object> LastRows(int count) =>
        Rows.Skip(Math.Max(0, Rows.Count - count)).Cast<object>().ToList();

    public async Task DeleteRowsAsync(int count)
    {
        if (count < 1 || Rows.Count < count) return;
        for (var i = 0; i < count; i++) await DeleteRowAsync(Rows[^1]);
    }

    protected abstract long EntityIdOf(TRow row);

    /// <summary>خودِ موجودیتِ پشتِ یک ردیف — برای <see cref="BeforeDeleteAsync"/>.</summary>
    protected abstract TEntity EntityOf(TRow row);

    /// <summary>هر ردیف که خانه‌ای‌اش عوض شود، جمع‌های بالای صفحه فوری تازه می‌شوند.</summary>
    private TRow Track(TRow row)
    {
        row.Recalculated += RecalcAll;
        return row;
    }
}

/// <summary>
/// ══ «ماه عوض شد — بروم ماهِ تازه؟» ════════════════════════════════════════
///
/// یک تصمیمِ <b>خالص</b>، جدا از ویومدل، تا آزمون بتواند هر چهار حالت را بی
/// ساعتِ ساختگی بسنجد — همان الگوی <c>guard.decide()</c>ِ ریپوی سرور.
/// </summary>
public static class MonthRoll
{
    /// <param name="shown">ماهی که همین حالا جلوی چشم است.</param>
    /// <param name="auto">آخرین ماهی که خودِ <b>برنامه</b> گذاشته.</param>
    /// <param name="now">ماهِ امروز.</param>
    /// <returns>
    /// ‎true‎ فقط وقتی ماه واقعاً عوض شده <b>و</b> کاربر همان ماهِ خودکار را
    /// می‌دیده. ⛔ ماهِ انتخابیِ کاربر («۱۴۰۴/۰۳» یا «همهٔ ماه‌ها») هیچ‌وقت
    /// زیرِ دستش عوض نمی‌شود.
    /// </returns>
    public static bool Decide(string shown, string auto, string now) =>
        now != auto && shown == auto;
}
