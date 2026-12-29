using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ فاکتورها ══════════════════════════════════════════════════════════════
/// یک فاکتور می‌تواند هم بخشِ پولی داشته باشد و هم بخشِ تیل، و هر دو باید
/// در حساب دیده شوند (باگِ ۱۲ِ نسخهٔ وب).
///
/// ⚠️ بخشِ پولیِ فاکتور همیشه در دفترِ «واحد پول» می‌نشیند، هرگز در دفترِ تیل.
/// یک‌بار به «دفترِ فعال» می‌رفت و اگر حساب روی واحدِ تیل بود، «مقدار رسیدِ
/// تیل» بی‌جهت عدد می‌گرفت — همان باگی که گزارش شد.
///
/// ⚠️ آنچه با تایید به حساب اضافه می‌شود روی خودِ فاکتور یادداشت می‌شود
/// (<see cref="Invoice.PostedFuelLiters"/>) تا با برگشت، دقیقاً همان مقدار
/// پس گرفته شود — نه یک عددِ حساب‌شدهٔ دوباره.
/// </summary>
public sealed class InvoiceService
{
    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;
    private readonly TrashService _trash;
    private readonly DebtorService _debtors;

    public InvoiceService(PumpDbFactory dbf, PermissionService perm, TrashService trash, DebtorService debtors)
    { _dbf = dbf; _perm = perm; _trash = trash; _debtors = debtors; }

    /// <summary>
    /// فقط شمارِ فاکتورها.
    ///
    /// ⚠️ داشبورد پیش از این ‎ListAsync()‎ می‌زد و بعد ‎.Count‎ می‌گرفت —
    /// یعنی همهٔ فاکتورها به شیءِ کامل درمی‌آمدند تا یک عدد شمرده شود، با
    /// هر بار برگشتن به صفحهٔ اصلی.
    /// </summary>
    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Invoices.AsNoTracking().CountAsync(ct);
    }

    public readonly record struct Position(int Number, long Id);
    public sealed record InvoiceWindow(List<Invoice> Rows, bool HasPrevious, bool HasNext);

    public bool IsLarge()
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        return db.Invoices.AsNoTracking().Select(x => x.Id).Skip(2048).Any();
    }

    public async Task<Invoice?> FindAsync(long id)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Invoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
    }

    // Filter with the same .NET matchers as the editor (including dates,
    // Persian digits and ordinal comparisons). Stop at the first lookahead.
    public InvoiceWindow ReadWindow(InvoiceStatus? status, Func<Invoice, bool>? matches,
        Position? anchor, bool reverse, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        var q = db.Invoices.AsNoTracking();
        if (status.HasValue) q = q.Where(v => v.Status == status.Value);
        if (anchor is { } a)
            q = reverse
                ? q.Where(v => v.InvoiceNumber >= a.Number && (v.InvoiceNumber != a.Number || v.Id > a.Id))
                : q.Where(v => v.InvoiceNumber <= a.Number && (v.InvoiceNumber != a.Number || v.Id < a.Id));
        q = reverse ? q.OrderBy(v => v.InvoiceNumber).ThenBy(v => v.Id)
                    : q.OrderByDescending(v => v.InvoiceNumber).ThenByDescending(v => v.Id);
        const int size = 128;
        if (matches == null) q = q.Take(size + 1);
        var rows = new List<Invoice>(size);
        var more = false;
        foreach (var invoice in q)
        {
            ct.ThrowIfCancellationRequested();
            if (matches != null && !matches(invoice)) continue;
            if (rows.Count == size) { more = true; break; }
            rows.Add(invoice);
        }
        if (reverse) rows.Reverse();
        return new(rows, reverse ? more : anchor.HasValue, reverse ? anchor.HasValue : more);
    }

    public void VisitRates(Action<Invoice> add, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        foreach (var row in db.Invoices.AsNoTracking().OrderByDescending(v => v.InvoiceNumber)
            .Select(v => new Invoice { Status = v.Status, RateOnCreate = v.RateOnCreate,
                RateOnApprove = v.RateOnApprove, PricePerLiter = v.PricePerLiter, Liters = v.Liters }))
        {
            ct.ThrowIfCancellationRequested();
            add(row);
        }
    }

    public async Task<List<Invoice>> ListAsync(InvoiceStatus? status = null, string? search = null,
                                               CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var q = db.Invoices.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(v => v.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(v => (v.CustomerName != null && v.CustomerName.Contains(s))
                          || (v.Phone != null && v.Phone.Contains(s)));
        }
        return await q.OrderByDescending(v => v.InvoiceNumber).ToListAsync(ct);
    }

    /// <summary>
    /// پنج ستونِ فاکتورهای **تاییدشدهٔ تیلی** — همان‌هایی که
    /// ‎ProfitLossService.InvoiceRateDiff‎ می‌خواند. صفحهٔ مفاد/ضرر تا
    /// ۱۴۰۵/۰۷/۱۳ برای همین یک عدد شیءِ کاملِ **همهٔ** فاکتورها را می‌خواند؛
    /// حالا فقط همین ردیف‌ها و همین ستون‌ها. صافیِ «تاییدشده و تیلی» همان
    /// دو شرطِ اولِ خودِ قاعده است، پس عدد مو‌به‌مو همان می‌ماند.
    /// </summary>
    public async Task<List<InvoiceRate>> ApprovedRatesAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Invoices.AsNoTracking()
                       .Where(v => v.Status == InvoiceStatus.Approved && !v.ByMoney)
                       .Select(v => new InvoiceRate(v.ByMoney, v.Status, v.Liters, v.PricePerLiter,
                                                    v.RateOnCreate, v.RateOnApprove))
                       .ToListAsync(ct);
    }

    /// <summary>
    /// همان پنج ستون، به‌علاوهٔ <b>روزِ تایید</b> (‎DateKey‎ی شمسی) — برای دورهٔ
    /// ماه/سالِ مفاد/ضرر. قاعدهٔ ‎_plInvApproveDateSh‎ی سایت: اختلافِ نرخ همان
    /// روزِ تایید محقق می‌شود؛ فاکتوری که روزِ تایید ندارد با تاریخِ خودش.
    /// </summary>
    public async Task<List<(InvoiceRate Rate, int ApproveKey)>> ApprovedRatesDatedAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var rows = await db.Invoices.AsNoTracking()
                           .Where(v => v.Status == InvoiceStatus.Approved && !v.ByMoney)
                           .Select(v => new
                           {
                               Rate = new InvoiceRate(v.ByMoney, v.Status, v.Liters, v.PricePerLiter,
                                                      v.RateOnCreate, v.RateOnApprove),
                               v.ApprovedAtUtc, v.DateKey,
                           })
                           .ToListAsync(ct);
        return rows.Select(r => (r.Rate, r.ApprovedAtUtc is { } at
                                     ? Shamsi.Key(DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime())
                                     : r.DateKey)).ToList();
    }

    /// <summary>
    /// فاکتورهای تیلیِ <b>در صف</b> که ضررِ نرخشان هنوز «دریافت شد» نخورده —
    /// همان چهار ستونی که ‎ProfitLossService.PendingRateDiff‎ می‌خواند (۱۴۰۵/۰۷/۲۰).
    /// </summary>
    public async Task<List<PendingRate>> PendingRatesAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var rows = await db.Invoices.AsNoTracking()
                           .Where(v => v.Status == InvoiceStatus.Pending && !v.ByMoney && !v.RateDiffReceived)
                           .Select(v => new { v.Fuel, v.Liters, v.RateOnCreate, v.PricePerLiter, v.DateKey })
                           .ToListAsync(ct);
        return rows.Select(r => new PendingRate(r.Fuel, r.Liters, r.RateOnCreate ?? r.PricePerLiter, r.DateKey)).ToList();
    }

    /// <summary>کادرِ «ضرر دریافت شد» روی یک فاکتور — فقط همین یک ستون.</summary>
    public async Task SetRateDiffReceivedAsync(long id, bool received, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var v = await db.Invoices.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null || v.RateDiffReceived == received) return;
        v.RateDiffReceived = received;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>شمارهٔ یکتای بعدی — هیچ‌وقت تکراری نمی‌شود.</summary>
    public async Task<int> NextNumberAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.Invoices.AnyAsync(ct) ? await db.Invoices.MaxAsync(v => v.InvoiceNumber, ct) + 1 : 1;
    }

    /// <summary>‎by_money‎ — فاکتوری که فقط مبلغ دارد، نه فی و لیتر.</summary>
    public static bool IsMoneyOnly(Invoice v) =>
        v.Amount > 0m && !(v.PricePerLiter > 0m && v.Liters > 0m);

    /// <summary>
    /// ══ فاکتورهای همین حساب — «در صفِ خودش» ════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو (۱۴۰۵/۰۶/۲۷): «فاکتور به اسمِ قرض‌داری که هست نمی‌رود
    /// داخلِ حسابِ همان قرض‌دار و تو صفش نیست.» فاکتورِ **تاییدشده** از قبل
    /// ردیفِ خودش را در حساب می‌گرفت (بندِ ۱۲ در ‎verify‎ قفلش کرده)، ولی
    /// فاکتورِ **در صف** هیچ‌جای صفحهٔ شخص دیده نمی‌شد. حالا می‌شود.
    ///
    /// ⚠️ همهٔ فاکتورها خوانده نمی‌شوند: صافی روی خودِ SQLite است — یا به این
    /// حساب چسبیده (‎DebtAccountId‎، یعنی تاییدشده‌ها) یا نامِ مشتری/«نام
    /// دیگر»ش دقیقاً همین است. با ده سال فاکتور هم همان یک پرس‌وجو می‌ماند.
    /// </summary>
    public async Task<List<Invoice>> ForAccountAsync(long accountId, string? name,
                                                     CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        var who = (name ?? "").Trim();
        await using var db = _dbf.Create();
        // A single OR with ORDER BY can scan the entire invoice-number index.
        // Keep each lookup indexable and use IN so overlapping matches occur once.
        var invoices = db.Invoices.AsNoTracking();
        var ids = invoices.Where(v => v.DebtAccountId == accountId).Select(v => v.Id);
        if (who.Length > 0)
            ids = ids.Concat(invoices.Where(v => v.CustomerName == who).Select(v => v.Id))
                     .Concat(invoices.Where(v => v.DebtAlias == who).Select(v => v.Id));
        return await invoices.Where(v => ids.Contains(v.Id))
            .OrderByDescending(v => v.InvoiceNumber).ThenByDescending(v => v.Id)
            .ToListAsync(ct);
    }

    public async Task<Invoice> AddAsync(Invoice v, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        v.InvoiceNumber = v.InvoiceNumber > 0 ? v.InvoiceNumber : await NextNumberAsync(ct);
        v.DateShamsi ??= Shamsi.Today();
        v.DateKey = Shamsi.Key(v.DateShamsi);
        v.ByMoney = IsMoneyOnly(v);
        v.RateOnCreate ??= v.PricePerLiter;
        v.LegacyId ??= "inv" + Guid.NewGuid().ToString("N")[..10];

        await using var db = _dbf.Create();
        db.Invoices.Add(v);
        await db.SaveChangesAsync(ct);
        return v;
    }

    public async Task UpdateAsync(Invoice v, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        v.DateKey = Shamsi.Key(v.DateShamsi);
        v.ByMoney = IsMoneyOnly(v);
        await using var db = _dbf.Create();
        db.TrackEdit(v);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// تاییدِ فاکتور: بخشِ پولی به دفترِ پولِ حساب و بخشِ تیل به «رسیدِ تیل»
    /// همان حساب می‌رود. حسابِ قرض‌دار اگر نباشد، از روی نامِ فاکتور ساخته می‌شود.
    /// </summary>
    public async Task ApproveAsync(long invoiceId, decimal todayRate, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var v = await db.Invoices.FirstOrDefaultAsync(x => x.Id == invoiceId, ct);
        if (v is null || v.Status == InvoiceStatus.Approved) return;

        var account = await EnsureAccountAsync(db, v, ct);
        //  ⛔ پیش از افزودنِ ردیفِ فاکتور — وگرنه رسیدِ کهنهٔ حساب گم می‌شد (‎ReceiptSync.MigrateAsync‎)
        await ReceiptSync.MigrateAsync(db, account, ct);

        v.Status = InvoiceStatus.Approved;
        v.ApprovedAtUtc = AppClock.UtcNow;
        v.RateOnCreate ??= v.PricePerLiter;
        v.RateOnApprove = todayRate;
        v.DebtAccountId = account.Id;

        // ── بخشِ پولی: همیشه در دفترِ «واحد پول» ──
        if (v.Amount > 0m)
        {
            var row = await db.DebtRows.FirstOrDefaultAsync(r => r.InvoiceId == v.Id, ct);
            if (row is null)
            {
                row = new DebtRow { MoneyAccountId = account.Id, InvoiceId = v.Id };
                db.DebtRows.Add(row);
            }
            row.MoneyAccountId = account.Id;
            row.FuelAccountId = null;               // اگر از نسخه‌های قبل در دفترِ تیل مانده بود
            row.DateShamsi = v.DateShamsi;
            row.DateKey = Shamsi.Key(v.DateShamsi);
            row.Name = $"{v.CustomerName} - فاکتور شماره {v.InvoiceNumber}"
                       + (string.IsNullOrWhiteSpace(v.VehicleType) ? "" : " — " + v.VehicleType);
            row.Fuel = v.Fuel;
            row.ByMoney = true;
            row.Liters = 0m;
            row.PricePerLiter = null;
            row.Bardagi = 0m;
            row.Rasid = v.Amount;
            row.Albaqi = -v.Amount;
        }

        // ── بخشِ تیل: «مقدار رسیدِ تیل»ِ همان حساب ──
        //
        // ⚠️ دیگر مستقیم به عددِ حساب اضافه نمی‌شود: رسید رکوردِ خودش را در
        // دفترِ رسید می‌گیرد و عددِ سربرگ جمعِ همان دفتر می‌شود. این‌طور
        // (خواستهٔ صریحِ صاحب ریپو) رسیدِ فاکتور هم ردیفِ خودش را در جدولِ
        // شخص دارد و برگرداندنِ تایید دقیقاً همان یکی را برمی‌دارد.
        if (!v.ByMoney && v.Liters > 0m)
        {
            // رسیدِ فاکتور هم یک ردیفِ واقعی است، مثلِ هر رسیدِ دیگری — نه یک
            // عددِ جدا روی خودِ حساب. پس در جدولِ شخص دیده می‌شود، در جمله
            // شمرده می‌شود و برگرداندنِ تایید همان ردیف را برمی‌دارد.
            var row = new DebtRow
            {
                FuelAccountId = account.Id,
                InvoiceId = v.Id,
                Fuel = v.Fuel,
                RasidFuel = v.Liters,
                DateShamsi = v.DateShamsi,
                DateKey = Shamsi.Key(v.DateShamsi),
                Name = $"رسیدِ فاکتور شماره {v.InvoiceNumber}",
                //  ⛔ شورا، الف۳ (۱۴۰۵/۰۷/۱۹): تا امروز ‎-Liters‎ بود — لیتر در ستونِ
                //  پولیِ «الباقی». صفحهٔ حساب سرِ باز شدن (‎NormalizeRow‎: بردگی − رسیدِ
                //  پولی) همان را صفر می‌کرد، پس تا آن لحظه جمعِ الباقیِ حساب لیتر را
                //  افغانی می‌شمرد. رسیدِ تیل بدهیِ پولی را کم نمی‌کند — همان قاعدهٔ
                //  رسیدِ سریعِ تیل (‎DebtQuickReceiptService‎).
                Albaqi = 0m,
                SortIndex = account.FuelRows.Count,
            };
            db.DebtRows.Add(row);
            v.PostedFuelLiters = v.Liters;
        }

        db.Audit.Add(new AuditEntry { Action = "invoice-approve", Target = v.InvoiceNumber.ToString() });
        // کشِ رسیدِ حساب از روی ردیف‌ها تازه شود — تنها راهِ درستِ نوشتنِ آن چهار عدد
        await ReceiptSync.FromRowsAsync(db, account, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>برگرداندنِ تایید — دقیقاً همان مقداری که اضافه شده بود پس گرفته می‌شود.</summary>
    public async Task RevertAsync(long invoiceId, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var v = await db.Invoices.FirstOrDefaultAsync(x => x.Id == invoiceId, ct);
        if (v is null) return;

        await UnpostAsync(db, v, ct);
        v.Status = InvoiceStatus.Pending;
        v.ApprovedAtUtc = null;
        db.Audit.Add(new AuditEntry { Action = "invoice-revert", Target = v.InvoiceNumber.ToString() });
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(long invoiceId, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var v = await db.Invoices.FirstOrDefaultAsync(x => x.Id == invoiceId, ct);
        if (v is null) return;
        await UnpostAsync(db, v, ct);
        //  ⛔ اثرش از حساب رفته، پس «تایید شده» نیست (۱۴۰۵/۰۷/۱۶): بازگردانی از سطل
        //  تا امروز فاکتورِ «تاییدشده» ولی بی هیچ ردیفی در حساب برمی‌گرداند، و
        //  ‎ApproveAsync‎ همان را رد می‌کرد — راهی برای دوباره تایید کردنش نبود.
        v.Status = InvoiceStatus.Pending;
        v.ApprovedAtUtc = null;
        await _trash.RememberAsync(db, "invoice", "فاکتور شماره " + v.InvoiceNumber, v, ct);
        db.Invoices.Remove(v);
        await db.SaveChangesAsync(ct);
    }

    private static async Task UnpostAsync(Persistence.PumpDbContext db, Invoice v, CancellationToken ct)
    {
        // ⚠️ **همهٔ** ردیف‌های این فاکتور، نه اولی: یک فاکتور می‌تواند هم بخشِ
        // پولی داشته باشد و هم بخشِ تیل، و از امروز هر دو ردیفِ خودشان را
        // دارند. با ‎FirstOrDefault‎ یکی‌شان جا می‌ماند و رسیدش هرگز پس گرفته
        // نمی‌شد.
        var rows = await db.DebtRows.Where(r => r.InvoiceId == v.Id).ToListAsync(ct);
        if (rows.Count > 0) db.DebtRows.RemoveRange(rows);
        var row = rows.FirstOrDefault();

        if (v.PostedFuelLiters is > 0m && v.DebtAccountId is not null)
        {
            var acc = await db.DebtAccounts.FirstOrDefaultAsync(a => a.Id == v.DebtAccountId, ct);
            if (acc is not null)
            {
                // ردیفِ رسیدِ همین فاکتور برداشته می‌شود (‎row‎ی بالا با همان
                // ‎InvoiceId‎ ساخته شده و درست بالاتر پاک شد اگر بود).
                //
                // فاکتورهای تاییدشدهٔ **پیش از** این تغییر ردیفی ندارند و
                // عددشان مستقیم روی حساب نشسته بود؛ آن‌ها همان راهِ قدیمی را
                // می‌گیرند تا عددشان درست پس گرفته شود.
                if (row is null)
                {
                    if (v.Fuel == FuelType.Diesel)
                        acc.RasidFuelDiesel = Math.Max(0m, acc.RasidFuelDiesel - v.PostedFuelLiters.Value);
                    else
                        acc.RasidFuelPetrol = Math.Max(0m, acc.RasidFuelPetrol - v.PostedFuelLiters.Value);
                }
                else await ReceiptSync.FromRowsAsync(db, acc, ct);
            }
        }
        v.PostedFuelLiters = null;
    }

    /// <summary>حسابِ مقصد — از روی «نامِ حساب»ِ فاکتور، وگرنه نامِ مشتری.</summary>
    private static async Task<DebtAccount> EnsureAccountAsync(Persistence.PumpDbContext db, Invoice v,
                                                              CancellationToken ct)
    {
        if (v.DebtAccountId is not null)
        {
            var found = await db.DebtAccounts.FirstOrDefaultAsync(a => a.Id == v.DebtAccountId, ct);
            if (found is not null) return found;
        }

        var name = (string.IsNullOrWhiteSpace(v.DebtAlias) ? v.CustomerName : v.DebtAlias)?.Trim() ?? "";
        var key = CompanyDataService.NormalizeName(name);

        // ══ حسابِ فرعی هم یک مقصدِ کامل است ═══════════════════════════════════
        //
        // خواستهٔ صاحب ریپو (۱۴۰۵/۰۶/۲۷): «اگر بخواهم برای حسابِ فرعی فاکتور
        // بنویسم، این کار هم بشود.» تا امروز فقط نامِ **شخص** سنجیده می‌شد،
        // پس نامِ یک حسابِ فرعی به هیچ حسابی نمی‌خورد و برنامه یک قرض‌دارِ
        // **تازه** با همان نام می‌ساخت — یعنی حسابِ فرعی خالی می‌ماند و یک
        // اسمِ تکراری هم به فهرست اضافه می‌شد.
        //
        // ترتیب عمدی است و از خاص به عام می‌رود:
        //   ۱) نامِ شخص خورد ⇒ اگر در همان متن نامِ یکی از حساب‌های فرعی‌اش هم
        //      باشد («کریم — موترِ دوم»)، همان فرعی؛ وگرنه حسابِ اصلی.
        //   ۲) نامِ شخص نخورد ⇒ نامِ حساب‌های فرعی سنجیده می‌شود («موترِ دوم»).
        //   ۳) هیچ‌کدام ⇒ مثلِ همیشه، قرض‌دارِ تازه.
        var people = await db.Debtors
            .Include(d => d.MainAccount)
            .Include(d => d.SubAccounts)
            .ToListAsync(ct);

        var person = people.FirstOrDefault(d => CompanyDataService.NormalizeName(d.Name) == key);
        if (person?.MainAccount is not null)
            return PostingService.SubForText(person, name) ?? person.MainAccount;

        foreach (var p in people)
            foreach (var s in p.SubAccounts)
                if (s is not null && CompanyDataService.NormalizeName(s.Name) == key && key.Length > 0)
                    return s;

        //  حسابِ تازه هیچ رسیدِ کهنه‌ای ندارد ⇒ از همان اول «مهاجرت‌کرده»
        var acc = new DebtAccount { Mode = LedgerMode.Fuel, ReceiptsMigrated = true };
        var fresh = new Debtor
        {
            Name = name.Length == 0 ? "مشتریِ فاکتور" : name,
            LegacyId = "d" + Guid.NewGuid().ToString("N")[..10],
            MainAccount = acc,
        };
        db.Debtors.Add(fresh);
        await db.SaveChangesAsync(ct);
        return acc;
    }
}
