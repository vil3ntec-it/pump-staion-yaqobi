using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PumpYaqobi.App.Controls;
using CommunityToolkit.Mvvm.Input;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.ViewModels.Sections;

/// <summary>
/// یک ردیفِ صفِ «رسید پارچه‌ها».
///
/// «بردگی» همیشه زنده است: مقدار تیل × فی. اگر فی پاک شود، بردگی هم صفر
/// می‌شود — هیچ عددِ کهنه‌ای نمی‌ماند (ریشهٔ باگِ «فی را پاک کردم ولی بردگی
/// سرِ جایش ماند»).
/// </summary>
public sealed partial class ParchaReceiptRowViewModel : RowViewModel
{
    private readonly ParchaReceipt _e;
    private readonly ParchaReceiptSectionViewModel _owner;

    public ParchaReceiptRowViewModel(ParchaReceipt e, ParchaReceiptSectionViewModel owner)
    {
        _e = e; _owner = owner;
        Loading = true;
        _dateShamsi = e.DateShamsi ?? "";
        _account = e.Account ?? "";
        _name = e.Name ?? "";
        _hawala = e.Hawala ?? "";
        _liters = e.Liters;
        _pricePerLiter = e.PricePerLiter;
        _rasid = e.Rasid;
        _fuel = e.Fuel;
        Loading = false;
    }

    public ParchaReceipt Entity => _e;

    /// <summary>شمارهٔ ردیف در جدول — از ۱.</summary>
    [ObservableProperty] private int _index;

    [ObservableProperty] private string _dateShamsi = "";
    [ObservableProperty] private string _account = "";
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _hawala = "";
    [ObservableProperty] private decimal _liters;
    [ObservableProperty] private decimal _pricePerLiter;
    [ObservableProperty] private decimal _rasid;

    /// <summary>
    /// نوعِ تیلِ همین رسید — ‎null‎ یعنی «خودکار» (از متنِ ردیف خوانده می‌شود).
    /// شرحِ کامل بالای ‎ParchaReceipt.Fuel‎.
    /// </summary>
    [ObservableProperty] private FuelType? _fuel;

    partial void OnFuelChanged(FuelType? v)
    {
        Touch();
        OnPropertyChanged(nameof(FuelChipText));
        OnPropertyChanged(nameof(FuelChipBrushKey));
    }

    /// <summary>
    /// کپسولِ «نوع تیل» — سه‌حالته: خودکار ← پطرول ← دیزل ← خودکار.
    ///
    /// ⚠️ کپسول است نه کشویی، مثلِ همهٔ جدول‌های برنامه: ‎ComboBox‎ در هر خانه
    /// یک ‎Popup‎ و ‎ItemsPresenter‎ِ کامل می‌سازد و ‎waraqperf‎ نشان داد بیشترِ
    /// وقتِ باز شدنِ جدولِ پُر همان است.
    /// </summary>
    public string FuelChipText => Fuel is null ? "؟ خودکار" : Fuel.Value.ToPersian();

    public string FuelChipBrushKey =>
        Fuel is null ? "Pump.Muted" : Fuel == FuelType.Diesel ? "Pump.Warn" : "Pump.Ok";

    [RelayCommand]
    private void ToggleFuel() => Fuel = Fuel switch
    {
        null => FuelType.Petrol,
        FuelType.Petrol => FuelType.Diesel,
        _ => null,
    };

    partial void OnDateShamsiChanged(string v) => Touch();
    partial void OnAccountChanged(string v) => Touch();
    partial void OnNameChanged(string v) => Touch();
    partial void OnHawalaChanged(string v) => Touch();
    partial void OnLitersChanged(decimal v) { _owner.InvalidateAmounts(); Touch(); Refresh(); }
    partial void OnPricePerLiterChanged(decimal v) { _owner.InvalidateAmounts(); Touch(); Refresh(); }
    partial void OnRasidChanged(decimal v) { _owner.InvalidateAmounts(); Touch(); Refresh(); }

    private void Refresh()
    {
        foreach (var n in new[] { nameof(LitersText), nameof(PriceText), nameof(RasidText),
                                  nameof(BardagiText), nameof(AlbaqiText), nameof(AlbaqiBrushKey) })
            OnPropertyChanged(n);
    }

    public string LitersText { get => Shown(nameof(LitersText), Shamsi.MoneyOrBlank(Liters)); set { if (!Typed(nameof(LitersText), value)) return; Liters = Shamsi.Num(value); } }
    public string PriceText { get => Shown(nameof(PriceText), Shamsi.MoneyOrBlank(PricePerLiter)); set { if (!Typed(nameof(PriceText), value)) return; PricePerLiter = Shamsi.Num(value); } }
    public string RasidText { get => Shown(nameof(RasidText), Shamsi.MoneyOrBlank(Rasid)); set { if (!Typed(nameof(RasidText), value)) return; Rasid = Shamsi.Num(value); } }

    internal decimal Bardagi =>
        ParchaReceiptService.RoundedBardagi(Liters, PricePerLiter);

    public string BardagiText => Shamsi.Money(Bardagi);
    public string AlbaqiText => Shamsi.Money(Bardagi - Rasid);
    public string AlbaqiBrushKey => Bardagi - Rasid > 0 ? "Pump.Danger" : "Pump.Ok";

    protected override void Apply()
    {
        _e.DateShamsi = EditedText(_e.DateShamsi, DateShamsi); _e.Account = EditedText(_e.Account, Account); _e.Name = EditedText(_e.Name, Name);
        _e.Hawala = EditedText(_e.Hawala, Hawala); _e.Liters = Liters; _e.PricePerLiter = PricePerLiter; _e.Rasid = Rasid;
        _e.Fuel = Fuel;
    }

    protected override Task SaveAsync() => _owner.SaveRowAsync(_e);
}

/// <summary>
/// ══ رسید پارچه‌ها ══════════════════════════════════════════════════════════
/// صفِ رسیدهایی که هنوز واردِ حسابِ کسی نشده‌اند.
///
/// در ستونِ «به حساب» نامِ صاحبِ حساب نوشته می‌شود و با «📥» رسید مستقیم واردِ
/// حسابِ همان شخص می‌شود — نیازی به جست‌وجو یا رفتن داخلِ حساب نیست. اگر همان
/// رسید پیش‌تر از راهِ ورق آمده باشد، دوباره ثبت نمی‌شود.
/// </summary>
public sealed partial class ParchaReceiptSectionViewModel : SectionViewModel, IRowBatchHost
{
    private readonly AppHost _host;

    /// <summary>نوارِ «➕ ردیف / ➕➕ چندتایی»ِ پایینِ جدول — مثلِ سایت.</summary>
    public override System.Windows.Input.ICommand? RowAddCommand => AddRowCommand;

    public ParchaReceiptSectionViewModel(AppHost host)
        : base("rasid", "rasid", "رسید پارچه")
    {
        _host = host;
        Rows.CollectionChanged += (_, _) => InvalidateAmounts();
        // «📝 یادداشت این بخش» — همتای ‎.sec-note-box‎ی سایت. کلیدش همان
        // کلیدِ نسخهٔ وب است تا نوت‌های واردشده سرِ جای خودشان بنشینند.
        Notes = new SectionNotesViewModel(Id, host.SectionNotes,
            (m, ok) => host.Toast(m, ok ? ToastKind.Ok : ToastKind.Warn));
    }

    /// <summary>⚠️ ‎BulkRows‎: پر شدنِ جدول یک خبر می‌دهد نه ‎n‎ خبر
    /// — وگرنه جدول به ازای هر ردیف یک‌بار از نو چیده می‌شود و بخش می‌ایستد.</summary>
    public BulkRows<ParchaReceiptRowViewModel> Rows { get; } = new();

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>
    /// ردیفِ «جمله»ی ته جدول — همتای ‎&lt;tfoot class="xls-foot"&gt;‎ی سایت.
    /// روی صفِ رسیدها حساب می‌شود، همان‌طور که دیده می‌شود.
    /// </summary>
    // Rebinding, saving an account name or changing fuel must not run three
    // complete sums. Keep only raw totals so language/formatting stays live.
    private (decimal Liters, decimal Bardagi, decimal Rasid)? _amounts;
    internal void InvalidateAmounts() => _amounts = null;

    private (decimal, decimal, decimal) SumAmounts()
    {
        decimal liters = 0, bardagi = 0, rasid = 0;
        foreach (var row in Rows)
        {
            liters += row.Liters;
            bardagi += row.Bardagi;
            rasid += row.Rasid;
        }
        return (liters, bardagi, rasid);
    }

    public IReadOnlyList<TotalCell> TotalCells
    {
        get
        {
            if (IsPaged && _outside is null) return Array.Empty<TotalCell>();
            var (liters, bardagi, rasid) = _amounts ??= SumAmounts();
            if (IsPaged && _outside is { } extra)
            {
                liters += extra.Liters;
                bardagi += extra.Bardagi;
                rasid += extra.Rasid;
            }
            var albaqi = bardagi - rasid;
            return new[]
            {
                new TotalCell("مقدار تیل", Shamsi.Money(liters)),
                new TotalCell("بردگی", Shamsi.Money(bardagi)),
                new TotalCell("رسید", Shamsi.Money(rasid), "Pump.Ok"),
                new TotalCell("الباقی", Shamsi.Money(albaqi), albaqi > 0m ? "Pump.Danger" : "Pump.Ok"),
            };
        }
    }

    /// <summary>هر ویرایشِ ردیف، «جمله» را هم تازه می‌کند.</summary>
    public void RefreshTotals() => OnPropertyChanged(nameof(TotalCells));

    protected override Task LoadAsync() => RefreshAsync();

    [ObservableProperty] private bool _isPaged;
    [ObservableProperty] private bool _hasPreviousPage;
    [ObservableProperty] private bool _hasNextPage;
    [ObservableProperty] private bool _readingPage;
    [ObservableProperty] private string _totalsStatus = "";
    private LedgerCursor? _anchor, _first, _last;
    private bool _reverse;
    private int _request;
    private CancellationTokenSource? _sumRead;
    private (decimal Liters, decimal Bardagi, decimal Rasid)? _outside;
    public Task TotalsTask { get; private set; } = Task.CompletedTask;

    [RelayCommand] private Task FirstPageAsync() => ReadAsync(null, false);
    [RelayCommand] private Task LastPageAsync() => ReadAsync(null, true);
    [RelayCommand] private Task PreviousPageAsync() => HasPreviousPage ? ReadAsync(_first, true) : Task.CompletedTask;
    [RelayCommand] private Task NextPageAsync() => HasNextPage ? ReadAsync(_last, false) : Task.CompletedTask;
    public Task RefreshAsync() => ReadAsync(_anchor, _reverse);

    private async Task ReadAsync(LedgerCursor? anchor, bool reverse)
    {
        var request = ++_request;
        var ledger = _host.DbPath;
        ReadingPage = true;
        try
        {
            // A failed edit must not be discarded on a page change.
            if (!await FlushReceiptsAsync(Rows.ToArray())) return;
            if (request != _request || ledger != _host.DbPath) return;
            var service = _host.ParchaReceipts;
            // A synchronous SQLite seek must not queue behind long-running scans
            // and backups on the shared pool. The pager is disabled during the read.
            Task<LedgerPage<ParchaReceipt>> ReadWindow(LedgerCursor? mark, bool backwards) =>
                Task.Factory.StartNew(() => service.ReadPage(mark, backwards),
                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var page = await ReadWindow(anchor, reverse);
            if (page.Items.Count == 0 && anchor.HasValue)
            {
                anchor = null;
                reverse = !reverse;
                page = await ReadWindow(null, reverse);
            }
            if (request != _request || ledger != _host.DbPath) return;
            _sumRead?.Cancel();
            _anchor = anchor;
            _reverse = reverse;
            HasPreviousPage = page.HasPrevious;
            HasNextPage = page.HasNext;
            IsPaged = page.Paged;
            _outside = null;
            _first = _last = null;
            if (page.Items.Count > 0)
            {
                _first = new(page.Items[0].DateKey, page.Items[0].Id);
                _last = new(page.Items[^1].DateKey, page.Items[^1].Id);
            }
            Rows.ResetTo(page.Items.Select((e, i) => new ParchaReceiptRowViewModel(e, this) { Index = i + 1 }));
            OnPropertyChanged(nameof(IsEmpty));
            TotalsStatus = IsPaged ? "در حال محاسبهٔ جمع همهٔ رسیدها…" : "";
            RefreshTotals();
            if (IsPaged && IsShown) TotalsTask = ReadTotalsAsync();
        }
        finally { if (request == _request) ReadingPage = false; }
    }

    protected override void OnVisibilityChanged(bool shown)
    {
        if (!shown) _sumRead?.Cancel();
        else if (IsPaged && !ReadingPage && _outside is null) TotalsTask = ReadTotalsAsync();
    }

    private async Task ReadTotalsAsync()
    {
        _sumRead?.Cancel();
        using var cts = _sumRead = new CancellationTokenSource();
        var ledger = _host.DbPath;
        var service = _host.ParchaReceipts;
        var visible = Rows.Select(r => r.Entity.Id).ToHashSet();
        try
        {
            await Task.Delay(450, cts.Token);
            var sum = await Task.Run(() => service.SumExcept(visible, cts.Token), cts.Token);
            if (cts.IsCancellationRequested || ledger != _host.DbPath) return;
            _outside = sum;
            TotalsStatus = "";
            RefreshTotals();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!cts.IsCancellationRequested && ledger == _host.DbPath)
                TotalsStatus = "جمع همهٔ رسیدها محاسبه نشد";
        }
        finally { if (_sumRead == cts) _sumRead = null; }
    }

    // FlushAsync deliberately catches storage failures and leaves the row dirty.
    // Never replace its editor or post an older persisted amount in that case.
    private async Task<bool> FlushReceiptsAsync(ParchaReceiptRowViewModel[] rows)
    {
        var generation = RowViewModel.LedgerGeneration;
        foreach (var r in rows)
        {
            if (generation != RowViewModel.LedgerGeneration) return false;
            await r.FlushAsync();
        }
        if (generation != RowViewModel.LedgerGeneration) return false;
        if (!rows.Any(r => r.IsDirty)) return true;
        _host.Toast("رسید ذخیره نشد. تغییرها در جدول باقی ماند. دوباره تلاش کنید.", ToastKind.Error);
        return false;
    }

    public Task SaveRowAsync(ParchaReceipt e)
    {
        RefreshTotals();
        return _host.ParchaReceipts.SaveAsync(e);
    }

    [RelayCommand]
    private async Task AddRowAsync()
    {
        await _host.ParchaReceipts.AddAsync();
        await ReadAsync(null, true);
    }

    [RelayCommand]
    private async Task DeleteRowAsync(ParchaReceiptRowViewModel? row)
    {
        if (row is null) return;
        var e = row.Entity;
        var hasData = !string.IsNullOrWhiteSpace(e.Account) || !string.IsNullOrWhiteSpace(e.Name)
                      || e.Liters != 0 || e.Rasid != 0 || !string.IsNullOrWhiteSpace(e.Hawala);   // ⛔ رسید و حواله هم «پر» است
        if (hasData && !await Dialogs.ConfirmAsync("حذفِ رسید", "این رسید حذف شود؟")) return;
        await row.RetireWhileAsync(() => _host.ParchaReceipts.DeleteAsync(e.Id));
        await RefreshAsync();
    }

    public int RowCount => ReadingPage ? 0 : Rows.Count;

    /// <summary>
    /// ‎Ctrl+عدد‎ / ‎Shift+عدد‎ روی جدولِ رسیدها.
    ///
    /// حذفِ گروهی عمداً از راهِ ‎DeleteRowAsync‎ نمی‌رود: آن برای ردیفِ پرشده
    /// پنجرهٔ «مطمئنی؟» باز می‌کند، و ‎n‎ پنجرهٔ پشتِ‌سرِ هم یعنی کارِ خوابیده.
    /// همان کاری که ‎_kbNoConfirm‎ در نسخهٔ وب می‌کرد: در حذفِ گروهی پرسش
    /// نمی‌شود — خودِ عددی که کاربر تایپ کرده تصمیمش است.
    /// </summary>
    public async Task AddRowsAsync(int count)
    {
        await _host.ParchaReceipts.AddRangeAsync(count);
        await ReadAsync(null, true);
    }

    public IReadOnlyList<object> LastRows(int count) =>
        Rows.Skip(Math.Max(0, Rows.Count - count)).Cast<object>().ToList();

    public async Task DeleteRowsAsync(int count)
    {
        if (count < 1 || Rows.Count < count) return;
        for (var i = 0; i < count; i++)
        {
            var r = Rows[Rows.Count - 1 - i];
            await r.RetireWhileAsync(() => _host.ParchaReceipts.DeleteAsync(r.Entity.Id));
        }
        await RefreshAsync();
    }

    /// <summary>«📥» — همین یک ردیف را واردِ حسابِ صاحبش می‌کند.</summary>
    [RelayCommand]
    private async Task PostRowAsync(ParchaReceiptRowViewModel? row)
    {
        if (row is null) return;
        if (!await FlushReceiptsAsync([row]) || !Rows.Contains(row)) return;
        var (res, person) = await _host.ParchaReceipts.PostAsync(row.Entity.Id);
        switch (res)
        {
            case PostResult.NotFound:
                _host.Toast("⚠️ حساب «" + (row.Account.Length > 0 ? row.Account : row.Name) + "» پیدا نشد",
                            ToastKind.Error);
                return;
            case PostResult.Duplicate:
                _host.Toast("⚠️ یک بار از طرف ورق رسید شده", ToastKind.Warn);
                return;
            default:
                _host.Toast("✅ در حساب " + person + " ثبت شد", ToastKind.Ok);
                await RefreshAsync();
                return;
        }
    }

    /// <summary>«📥 ثبت همه در حساب‌ها».</summary>
    [RelayCommand]
    private async Task PostAllAsync()
    {
        if (!await FlushReceiptsAsync(Rows.ToArray())) return;
        var rep = await _host.ParchaReceipts.PostAllAsync();
        var msg = "✅ ثبت: " + rep.Ok
                + (rep.Duplicate > 0 ? " — تکراری(ورق): " + rep.Duplicate : "")
                + (rep.NotFound > 0 ? " — حساب نامعلوم: " + rep.NotFound : "");
        _host.Toast(msg, rep.Ok > 0 ? ToastKind.Ok : ToastKind.Warn);
        await RefreshAsync();
    }
}
