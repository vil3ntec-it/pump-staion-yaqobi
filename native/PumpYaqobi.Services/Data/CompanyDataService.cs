using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ شرکت‌های تیل ═══════════════════════════════════════════════════════════
/// هر شرکت دو دفترِ جدا دارد: پطرول و دیزل. مثلِ قرض‌داران، این دو هرگز با هم
/// جمع نمی‌شوند مگر جایی که صریحاً «هر دو» خواسته شده باشد.
/// </summary>
public sealed class CompanyDataService
{
    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;
    private readonly TrashService _trash;

    public CompanyDataService(PumpDbFactory dbf, PermissionService perm, TrashService trash)
    { _dbf = dbf; _perm = perm; _trash = trash; }

    public (int Positive, decimal Balance) DashboardBalances(CompanyService calculator, CancellationToken ct)
    {
        int positive = 0;
        decimal balance = 0;
        foreach (var row in DirectoryBalances(calculator, ct))
        {
            if (row.Summary.AlbaqiAfn > 0) positive++;
            balance += row.Summary.AlbaqiAfn;
        }
        return (positive, balance);
    }

    public IEnumerable<(TilCompany Company, CompanySummary Summary, int Count)> DirectoryBalances(
        CompanyService calculator, CancellationToken ct, Action<IReadOnlyList<TilCompany>>? onLargeDirectory = null)
    {
        _perm.Require(Permission.ViewData);
        ct.ThrowIfCancellationRequested();
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var connection = (Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        int count = 0;
        IEnumerable<TilCompany> companies = db.TilCompanies.AsNoTracking().OrderBy(c => c.Name);
        // Headers and balances must see the same ledger, even during a sync.
        // Probe only the first 20,001 visible rows, never COUNT the whole book.
        if (onLargeDirectory != null && db.CompanyRows.OrderBy(r => r.Id).Select(r => r.Id).Skip(20_000).Any())
        {
            var headers = companies.ToList();
            onLargeDirectory(headers);
            companies = headers;
        }
        foreach (var company in companies)
        {
            ct.ThrowIfCancellationRequested();
            var summary = calculator.SummarizeReplayable(company, Read(company.Id));
            yield return (company, summary, count);
        }

        IEnumerable<CompanyRow> Read(long id)
        {
            // The calculator can enumerate more than once. Its final pass
            // visits every row, even if an earlier fallback stopped early.
            count = 0;
            var q = db.CompanyRows.AsNoTracking().Where(r => r.CompanyId == id).OrderBy(r => r.Id)
                .Select(r => new { r.Kg, r.Ton, r.Usd, r.Rate, r.Poul, r.PayRate, r.PoulCurrency });
            foreach (var r in q)
            {
                ct.ThrowIfCancellationRequested();
                count++;
                yield return new CompanyRow { Kg = r.Kg, Ton = r.Ton, Usd = r.Usd, Rate = r.Rate,
                    Poul = r.Poul, PayRate = r.PayRate, PoulCurrency = r.PoulCurrency };
            }
        }
    }

    public async Task<List<TilCompany>> ListAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.TilCompanies.AsNoTracking().Include(c => c.Rows)
                       .OrderBy(c => c.Name).ToListAsync(ct);
    }

    /// <summary>شورا ج۵: نام و شناسهٔ شرکت‌ها — فقط دو ستون (کشوی «فایلِ حساب»).</summary>
    public List<(long Id, string Name)> NameList()
    {
        using var db = _dbf.Create();
        return db.TilCompanies.AsNoTracking().Where(c => c.DeletedAt == null).OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name }).AsEnumerable().Select(c => (c.Id, c.Name ?? "")).ToList();
    }

    public async Task<TilCompany?> LoadAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.TilCompanies.AsNoTracking().Include(c => c.Rows)
                       .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<TilCompany> AddAsync(string name, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var c = new TilCompany { Name = name.Trim(), LegacyId = "c" + Guid.NewGuid().ToString("N")[..10] };
        db.TilCompanies.Add(c);
        await db.SaveChangesAsync(ct);
        return c;
    }

    /// <summary>
    /// ⛔ همان قاعدهٔ <c>DebtorService.MarkOnly</c>: شرکتی که از
    /// <see cref="LoadAsync"/> آمده ردیف‌هایش را هم در <c>c.Rows</c> دارد، و
    /// <c>Attach</c> گرافِ موجودیت را می‌پیماید — پس نوشتنِ یک ستون، همهٔ
    /// ردیف‌ها را ردیابی می‌کند و <c>SaveChanges</c> رویشان
    /// <c>DetectChanges</c> می‌دود.
    ///
    /// <para>تنها صداکنندهٔ این متد <c>AcctLive.EnsureAsync</c> است — یعنی
    /// همان یک‌بار که کاربر برای یک شرکت کیو‌آر می‌گیرد و <c>QrKey</c> ساخته
    /// می‌شود. روی شرکتی با ده‌ها هزار ردیف، همان یک کلیک برنامه را ثانیه‌ها
    /// می‌خشکاند. عدد و شرحِ کاملش در <c>personperf</c> و CLAUDE.md.</para>
    /// </summary>
    public async Task UpdateAsync(TilCompany c, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        db.TrackEdit(c);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveRowAsync(CompanyRow r, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        r.DateKey = Shamsi.Key(r.DateShamsi);
        await using var db = _dbf.Create();
        if (r.Id == 0) db.CompanyRows.Add(r);
        else db.TrackEdit(r);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// برداشتنِ یک ردیفِ حساب.
    ///
    /// ⚠️ اگر ردیف از «خریدِ مخزن» آمده باشد، شمارهٔ آن خرید در فهرستِ
    /// «دستی جدا شده» ثبت می‌شود — وگرنه هم‌گام‌سازیِ خودکار همان ردیف را
    /// دفعهٔ بعد برمی‌گرداند و کاربر هرگز نمی‌تواند از دستش خلاص شود.
    /// خودِ خرید در بخشِ مخزن دست‌نخورده می‌ماند (خواستهٔ صریحِ صاحب ریپو:
    /// این دو حذف از هم جدا شدند).
    /// </summary>
    public async Task DeleteRowAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var r = await db.CompanyRows.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return;
        await _trash.RememberAsync(db, "companyrow", (r.Name ?? "") + " — " + (r.DateShamsi ?? ""), r, ct);

        if (!string.IsNullOrWhiteSpace(r.SourcePurchaseId))
            MarkUnlinked(db, r.SourcePurchaseId!);

        db.CompanyRows.Remove(r);
        await db.SaveChangesAsync(ct);
    }

    // ══ خریدهای «دستی جدا شده» ═════════════════════════════════════════════
    // همان ‎DB.purchaseUnlinked‎ی نسخهٔ وب: فهرستِ شماره‌های خریدی که کاربر
    // ردیفشان را از حساب شرکت پاک کرده. فهرست در همان جدولِ تنظیمات می‌نشیند
    // چون یک فهرستِ ساده است، نه دادهٔ مالی.
    //
    // ⚠️ نوشتنش عمداً از ‎SettingsService.Set‎ نمی‌گذرد: آن اجازهٔ «تنظیمات» را
    // می‌خواهد، ولی کاری که این‌جا انجام شده «حذفِ ردیف» است و اجازه‌اش همان
    // بالا گرفته شده. کاربری که اجازهٔ حذف دارد نباید برای ثبتِ نشانهٔ همان
    // حذف به اجازهٔ دیگری نیاز داشته باشد.
    public const string UnlinkedKey = "purchaseUnlinked";

    private static void MarkUnlinked(Persistence.PumpDbContext db, string purchaseId)
    {
        var row = db.Settings.FirstOrDefault(x => x.Key == UnlinkedKey);
        var set = Split(row?.Value);
        if (!set.Add(purchaseId)) return;
        var joined = string.Join(",", set);
        if (row is null) db.Settings.Add(new Setting { Key = UnlinkedKey, Value = joined });
        else row.Value = joined;
    }

    private static HashSet<string> Split(string? v) =>
        (v ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                 .ToHashSet(StringComparer.Ordinal);

    /// <summary>شماره‌های خریدی که کاربر خودش از حساب شرکت برداشته.</summary>
    public async Task<HashSet<string>> UnlinkedPurchasesAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var row = await db.Settings.AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Key == UnlinkedKey, ct);
        return Split(row?.Value);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        // ردیف‌ها هم همراه می‌آیند تا «بازگرداندن از سطل» شرکتِ خالی ندهد.
        var c = await db.TilCompanies.Include(x => x.Rows)
                        .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return;
        await _trash.RememberAsync(db, "company", c.Name ?? "", c, ct);
        db.TilCompanies.Remove(c);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// نرمال‌سازیِ نام — همان ‎normFa‎ی نسخهٔ وب که تطبیقِ نامِ قرض‌داران هم از
    /// آن می‌گذرد: رقمِ لاتین، ی/ک فارسی، بی‌اعراب، فاصله‌های یکی.
    ///
    /// ⚠️ پیش از این یک نسخهٔ ضعیف‌ترِ محلی این‌جا بود که فقط ی/ک و نیم‌فاصله
    /// را می‌گرفت و ‎Replace("  ", " ")‎ هم سه فاصله را دو تا می‌کرد نه یکی.
    /// نتیجه‌اش شرکتِ تکراری بود.
    /// </summary>
    public static string NormalizeName(string? s) => PostingService.NormFa(s);

    /// <summary>
    /// ══ ‎_findCompanyByName(rawName)‎ — چهار پله، به همان ترتیب ═════════════
    ///
    ///   ۱. تطابقِ دقیقِ نرمال‌شده.
    ///   ۲. نامِ شرکت با همین متن **شروع** شود — و اگر چند تا، **کوتاه‌ترین**
    ///      (خاص‌ترین) برنده. مثلاً «ح قادر» برای «ح قادر و شیر آقا».
    ///   ۳. زیررشته در هر دو جهت — و این‌جا برعکس، **بلندترین** برنده.
    ///   ۴. کلمه‌به‌کلمه: همهٔ کلمه‌های نامِ شرکت در متن باشند.
    ///
    /// ⚠️ متنِ کوتاه‌تر از دو نویسه اصلاً تطبیق داده نمی‌شود؛ وگرنه «ح» به
    /// اولین شرکتی که «ح» دارد می‌چسبید.
    ///
    /// ⚠️ پله‌های ۲ و ۳ عمداً خلافِ هم‌اند (کوتاه‌ترین در برابر بلندترین) و
    /// این اشتباه نیست: در «شروع می‌شود» نامِ کوتاه‌تر خاص‌تر است، ولی در
    /// «زیررشته» نامِ بلندتر اطلاعاتِ بیشتری را تطبیق داده.
    /// </summary>
    public static TilCompany? FindByName(IEnumerable<TilCompany> companies, string? rawName)
    {
        var list = companies?.Where(c => c is not null).ToList() ?? new List<TilCompany>();
        if (list.Count == 0) return null;

        var q = NormalizeName(rawName);
        if (q.Length < 2) return null;

        // ۱) تطابقِ دقیق
        var exact = list.FirstOrDefault(c => NormalizeName(c.Name) == q);
        if (exact is not null) return exact;

        // ۲) نامِ شرکت با متن شروع می‌شود — کوتاه‌ترین برنده
        TilCompany? prefixBest = null;
        var prefixLen = int.MaxValue;
        foreach (var c in list)
        {
            var nm = NormalizeName(c.Name);
            if (nm.Length >= 2 && nm.StartsWith(q, StringComparison.Ordinal) && nm.Length < prefixLen)
            { prefixBest = c; prefixLen = nm.Length; }
        }
        if (prefixBest is not null) return prefixBest;

        // ۳) زیررشته در هر دو جهت — بلندترین برنده
        TilCompany? best = null;
        var bestLen = 0;
        foreach (var c in list)
        {
            var nm = NormalizeName(c.Name);
            if (nm.Length >= 2 && (q.Contains(nm, StringComparison.Ordinal)
                                   || nm.Contains(q, StringComparison.Ordinal))
                && nm.Length > bestLen)
            { best = c; bestLen = nm.Length; }
        }
        if (best is not null) return best;

        // ۴) کلمه‌به‌کلمه
        var hay = " " + q + " ";
        foreach (var c in list)
        {
            var nm = NormalizeName(c.Name);
            if (nm.Length == 0) continue;
            var parts = nm.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                          .Where(x => x.Length >= 2).ToArray();
            var hit = parts.Length > 0 && parts.All(part =>
                hay.Contains(" " + part, StringComparison.Ordinal)
                || hay.Contains(part + " ", StringComparison.Ordinal));
            if (hit && nm.Length > bestLen) { best = c; bestLen = nm.Length; }
        }
        return best;
    }

    /// <summary>شرکتِ هم‌نامِ فروشنده؛ اگر نبود، ساخته می‌شود.</summary>
    public async Task<TilCompany> EnsureByNameAsync(string name, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var all = await db.TilCompanies.Include(c => c.Rows).ToListAsync(ct);
        var found = FindByName(all, name);
        if (found is not null) return found;

        var c2 = new TilCompany { Name = name.Trim(), LegacyId = "c" + Guid.NewGuid().ToString("N")[..10] };
        db.TilCompanies.Add(c2);
        await db.SaveChangesAsync(ct);
        return c2;
    }

    /// <summary>
    /// رسیدِ خودکار در نخستین ردیفِ خالی می‌نشیند؛ اگر همه پر بودند، ردیفِ تازه.
    /// ‎_putReceiptInCompany‎ — هیچ ردیفِ پری بازنویسی نمی‌شود.
    /// </summary>
    // ══ جدول‌های آرشیو — ‎newCompanyTable()‎ و ‎company.tableHistory‎ ═══════════
    //
    // «جدول جدید» فقط جدولِ همان تیلی که حسابش باز است را عکس می‌گیرد، در
    // آرشیو می‌گذارد و خالی می‌کند — پطرول و دیزل دو دفترِ جدا هستند (باگِ
    // گزارش‌شدهٔ سایت: نو کردنِ یکی نباید آنِ دیگری را هم آرشیو کند).
    // نقطهٔ شمارشِ خریدهای همان تیل هم جلو کشیده می‌شود تا کادرِ «خریدهای
    // پطرول/دیزل» مثلِ خودِ جدول از صفر شروع کند؛ خودِ خریدِ مخزن پاک نمی‌شود.

    private static readonly System.Text.Json.JsonSerializerOptions ArchiveJson = new() { WriteIndented = false };

    public async Task<CompanyTableArchive> ArchiveTableAsync(long companyId, FuelType fuel, string createdShamsi,
                                                             CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var c = await db.TilCompanies.FirstOrDefaultAsync(x => x.Id == companyId, ct)
                ?? throw new InvalidOperationException("شرکت پیدا نشد");
        var rows = await db.CompanyRows.Where(r => r.CompanyId == companyId && r.Fuel == fuel)
                           .OrderBy(r => r.SortIndex).ThenBy(r => r.Id).ToListAsync(ct);
        if (rows.Count == 0) throw new InvalidOperationException("جدول خالی است");

        var lastPurchase = await db.FuelPurchases.IgnoreQueryFilters().MaxAsync(p => (long?)p.Id, ct) ?? 0L;
        var after = fuel == FuelType.Diesel ? c.PurchaseCheckpointDiesel : c.PurchaseCheckpointPetrol;

        // ردیف‌ها بی ناوبری عکس گرفته می‌شوند تا JSON حلقه نزند
        foreach (var r in rows) r.Company = null;
        var snap = new CompanyTableArchive
        {
            CompanyId = companyId, Fuel = fuel, CreatedShamsi = createdShamsi,
            RowCount = rows.Count, RowsJson = System.Text.Json.JsonSerializer.Serialize(rows, ArchiveJson),
            PurchasesAfter = after, PurchasesBefore = lastPurchase,
        };
        db.CompanyTableArchives.Add(snap);

        // خریدهای وصل‌شده به این ردیف‌ها دیگر به جدولِ نو برنمی‌گردند (در آرشیو ماندند)
        foreach (var r in rows)
            if (!string.IsNullOrWhiteSpace(r.SourcePurchaseId)) MarkUnlinked(db, r.SourcePurchaseId!);
        db.CompanyRows.RemoveRange(rows);

        if (fuel == FuelType.Diesel) c.PurchaseCheckpointDiesel = lastPurchase;
        else c.PurchaseCheckpointPetrol = lastPurchase;

        await db.SaveChangesAsync(ct);
        return snap;
    }

    public async Task<List<CompanyTableArchive>> ListArchivesAsync(long companyId, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.CompanyTableArchives.AsNoTracking()
                       .Where(x => x.CompanyId == companyId)
                       .OrderByDescending(x => x.Id).ToListAsync(ct);
    }

    /// <summary>
    /// ⚠️ **شمارِ جدول‌های آرشیو، پطرول و دیزل جدا** — بی خواندنِ ردیف‌ها.
    ///
    /// کارتِ شرکت فقط همین دو عدد را می‌خواهد؛ پیش از این کلِ
    /// <see cref="ListArchivesAsync"/> (با `RowsJson`ِ هر جدول) خوانده می‌شد
    /// و در C# شمرده می‌شد. همان قاعدهٔ «برای یک عدد، همهٔ ردیف‌ها را نخوان».
    /// </summary>
    public async Task<(int Petrol, int Diesel)> CountArchivesAsync(long companyId, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        //  ⚠️ **یک دستور، نه دو**: شمارِ دستورِ دیتابیس خودش یکی از سنجه‌های
        //  اصلیِ ریپو است، پس دو `COUNT` جدا (پطرول و دیزل) هم پس‌رفت بود.
        var byFuel = await db.CompanyTableArchives.AsNoTracking()
            .Where(x => x.CompanyId == companyId)
            .GroupBy(x => x.Fuel)
            .Select(g => new { Fuel = g.Key, N = g.Count() })
            .ToListAsync(ct);
        var diesel = byFuel.Where(x => x.Fuel == FuelType.Diesel).Sum(x => x.N);
        var petrol = byFuel.Sum(x => x.N) - diesel;
        return (petrol, diesel);
    }

    /// <summary>همهٔ آرشیوهای همهٔ شرکت‌ها — برای «جستجوی خرید».</summary>
    public async Task<List<CompanyTableArchive>> AllArchivesAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.CompanyTableArchives.AsNoTracking().OrderByDescending(x => x.Id).ToListAsync(ct);
    }

    /// <summary>
    /// ردیف‌های یک جدولِ آرشیو. ⚠️ نام‌ها بی‌حساسیت به بزرگی/کوچکی خوانده
    /// می‌شوند و عددِ متنی هم پذیرفته می‌شود (۱۴۰۵/۰۷/۱۳، گزارشِ «جدول‌های
    /// آرشیو خالی‌اند»): آرشیوی که روزی با نسخهٔ دیگری نوشته شده نباید
    /// ردیف‌های **بی‌نوشته** بدهد — ردیفی که هست ولی هیچ خانه‌اش پر نیست.
    /// </summary>
    public static List<CompanyRow> ArchiveRows(CompanyTableArchive h)
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<List<CompanyRow>>(h.RowsJson ?? "[]", ArchiveRead) ?? new(); }
        catch { return new(); }
    }

    private static readonly System.Text.Json.JsonSerializerOptions ArchiveRead = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    public async Task DeleteArchiveAsync(long archiveId, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var h = await db.CompanyTableArchives.FirstOrDefaultAsync(x => x.Id == archiveId, ct);
        if (h is null) return;
        await _trash.RememberAsync(db, "companyarchive", (h.CreatedShamsi ?? "") + " — " + h.RowCount + " ردیف", h, ct);
        db.CompanyTableArchives.Remove(h);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// «🗑️ حذف این جدول» — ‎deleteCurrentCompanyTable‎: فقط ردیف‌های جدولِ فعلیِ
    /// همین تیل پاک می‌شوند؛ جدول‌های آرشیو هرگز دست نمی‌خورند.
    /// </summary>
    public async Task<int> ClearTableAsync(long companyId, FuelType fuel, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var rows = await db.CompanyRows.Where(r => r.CompanyId == companyId && r.Fuel == fuel).ToListAsync(ct);
        foreach (var r in rows)
        {
            r.Company = null;
            await _trash.RememberAsync(db, "companyrow", (r.Name ?? "") + " — " + (r.DateShamsi ?? ""), r, ct);
            if (!string.IsNullOrWhiteSpace(r.SourcePurchaseId)) MarkUnlinked(db, r.SourcePurchaseId!);
        }
        db.CompanyRows.RemoveRange(rows);
        await db.SaveChangesAsync(ct);
        return rows.Count;
    }

    /// <summary>«✏️ تغییر نام» — ‎renameCurrentCompany‎.</summary>
    public async Task RenameAsync(long companyId, string name, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var c = await db.TilCompanies.FirstOrDefaultAsync(x => x.Id == companyId, ct);
        if (c is null) return;
        c.Name = name.Trim();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// ══ رسید/خرید ⇒ حسابِ شرکت ═════════════════════════════════════════════
    ///
    /// سه قاعده، همان سه‌تایی که «صرافی ← حسابِ شرکت» هم دارد — و تا امروز
    /// این‌جا فقط سومی بود:
    ///
    ///   ۱. ردیفِ خودکارِ همین منبع، از هر جای <b>دیگری</b> که باشد (شرکتِ
    ///      دیگر یا دفترِ تیلِ دیگر) برداشته می‌شود. بی این، عوض کردنِ
    ///      <b>فروشنده</b> یا <b>نوعِ تیلِ</b> یک خرید، مبلغ را در حسابِ
    ///      قبلی هم جا می‌گذاشت و همان پول <b>دو بار</b> شمرده می‌شد.
    ///   ۲. اگر همین منبع از قبل ردیفی این‌جا دارد، <b>سرِ جایش</b> به‌روز
    ///      می‌شود — ‎SortIndex‎ دست نمی‌خورد، پس ردیف در جدول نمی‌پرد.
    ///      بی این، ویرایشِ تُن یا فیِ یک خرید هیچ‌وقت به حسابِ شرکت
    ///      نمی‌رسید: عددِ کهنه تا ابد آن‌جا می‌ماند.
    ///   ۳. وگرنه نخستین ردیفِ <b>خالی</b>، و اگر نبود ردیفِ تازه ته جدول.
    /// </summary>
    public async Task PutReceiptAsync(long companyId, FuelType fuel, CompanyRow receipt,
                                      CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();

        var src = receipt.SourcePurchaseId;
        var rcp = receipt.SourceReceiptId;

        // ۱) نسخه‌های جامانده در هر حسابِ دیگری
        if (!string.IsNullOrEmpty(src) || !string.IsNullOrEmpty(rcp))
        {
            var stale = await db.CompanyRows
                .Where(r => (src != null && src != "" && r.SourcePurchaseId == src)
                         || (rcp != null && rcp != "" && r.SourceReceiptId == rcp))
                .Where(r => r.CompanyId != companyId || r.Fuel != fuel)
                .ToListAsync(ct);
            if (stale.Count > 0) db.CompanyRows.RemoveRange(stale);
        }

        var rows = await db.CompanyRows.Where(r => r.CompanyId == companyId && r.Fuel == fuel)
                           .OrderBy(r => r.SortIndex).ThenBy(r => r.Id).ToListAsync(ct);

        // ۲) همین منبع، همین‌جا
        var target = rows.FirstOrDefault(r =>
            (!string.IsNullOrEmpty(src) && r.SourcePurchaseId == src)
            || (!string.IsNullOrEmpty(rcp) && r.SourceReceiptId == rcp));

        // ۳) نخستین ردیفِ خالی، از بالا
        target ??= rows.FirstOrDefault(r => r.IsEmpty);

        if (target is null)
        {
            receipt.CompanyId = companyId;
            receipt.Fuel = fuel;
            receipt.SortIndex = rows.Count;
            receipt.DateKey = Shamsi.Key(receipt.DateShamsi);
            db.CompanyRows.Add(receipt);
        }
        else
        {
            // ⚠️ همهٔ خانه‌ها کپی می‌شوند. یک‌بار این‌جا فقط تاریخ و نام و پول
            // نوشته می‌شد و ‎Ton‎ و ‎Usd‎ و ‎SourcePurchaseId‎ جا می‌ماندند —
            // یعنی خریدی که در ردیفِ خالیِ حسابِ شرکت می‌نشست، تُن و فیِ تنش
            // را از دست می‌داد و دیگر به خودِ خرید هم وصل نبود. بی‌صدا، چون
            // ردیف ظاهراً ثبت شده بود.
            target.DateShamsi = receipt.DateShamsi; target.DateKey = Shamsi.Key(receipt.DateShamsi);
            target.Name = receipt.Name;
            target.Kg = receipt.Kg;
            target.Ton = receipt.Ton;
            target.Usd = receipt.Usd;
            target.Rate = receipt.Rate;
            target.Poul = receipt.Poul;
            target.PoulCurrency = receipt.PoulCurrency;
            target.PayRate = receipt.PayRate;
            target.Note = receipt.Note;
            target.SourcePurchaseId = receipt.SourcePurchaseId;
            target.SourceReceiptId = receipt.SourceReceiptId;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// ردیفِ خودکارِ یک خرید را از حسابِ هر شرکتی برمی‌دارد.
    ///
    /// حذفِ خرید بی این، پول را در حسابِ شرکت جا می‌گذاشت بی آن‌که خریدی
    /// پشتش باشد — همان چیزی که ‎ExchangeCompanySyncService.UnlinkAsync‎ برای
    /// صرافی می‌گیرد و این‌جا نبود.
    /// </summary>
    /// <summary>
    /// ══ شرکتی که این خرید همین حالا در حسابش نشسته (۱۴۰۵/۰۷/۱۸) ══════════════
    /// گزارشِ صاحب ریپو: «هنگامِ ویرایشِ خریدِ ثبت‌شده، تغییرِ نامِ شرکت یا قیمت
    /// باعثِ ایجادِ شرکتِ جدید می‌شود.» ویرایش هر بار شرکت را از روی نامِ تایپی
    /// <b>از نو</b> می‌جست و پیوندِ موجود را نمی‌دید. این همان پیوند است:
    /// شناسه و نامِ شرکت، نامِ فروشنده‌ای که ردیف با آن نوشته شد، و این‌که آیا
    /// شرکت جز ردیف‌های همین خرید ردیفِ پرِ دیگری هم دارد.
    /// </summary>
    public async Task<PurchaseLink?> PurchaseLinkAsync(string? purchaseId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(purchaseId)) return null;
        await using var db = _dbf.Create();
        var row = await db.CompanyRows.AsNoTracking()
                          .Where(r => r.SourcePurchaseId == purchaseId)
                          .OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var company = await db.TilCompanies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == row.CompanyId, ct);
        if (company is null) return null;
        var others = await db.CompanyRows.AsNoTracking()
                             .Where(r => r.CompanyId == company.Id
                                      && (r.SourcePurchaseId == null || r.SourcePurchaseId != purchaseId))
                             .ToListAsync(ct);
        return new PurchaseLink(company.Id, company.Name ?? "", row.Name ?? "", others.Any(r => !r.IsEmpty));
    }

    /// <summary>همهٔ شرکت‌ها، بی ردیف — برای تطبیقِ دقیقِ نام.</summary>
    public async Task<List<TilCompany>> CompaniesOnlyAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.TilCompanies.AsNoTracking().ToListAsync(ct);
    }

    /// <summary>این خرید همین حالا ردیفی در حسابِ شرکتی دارد؟</summary>
    public async Task<bool> HasPurchaseRowAsync(string? purchaseId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(purchaseId)) return false;
        await using var db = _dbf.Create();
        return await db.CompanyRows.AsNoTracking()
                       .AnyAsync(r => r.SourcePurchaseId == purchaseId, ct);
    }

    public async Task<int> UnlinkPurchaseAsync(string? purchaseId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(purchaseId)) return 0;
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var rows = await db.CompanyRows.Where(r => r.SourcePurchaseId == purchaseId).ToListAsync(ct);
        if (rows.Count == 0) return 0;
        db.CompanyRows.RemoveRange(rows);
        await db.SaveChangesAsync(ct);
        return rows.Count;
    }
}

/// <summary>پیوندِ یک خریدِ مخزن با حسابِ شرکت — ‎<see cref="CompanyDataService.PurchaseLinkAsync"/>‎.</summary>
public sealed record PurchaseLink(long CompanyId, string CompanyName, string RowName, bool HasOtherRows);

