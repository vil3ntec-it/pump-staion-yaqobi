using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ ⛽ تیل چکنهٔ حواله — نوشتن و خواندنِ سقفِ حواله‌های یک حساب ═══════════════════
/// شرحِ کامل بالای <see cref="HawalaQuota"/> و <see cref="HawalaCalc"/>.
/// </summary>
public sealed class HawalaService
{
    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;

    public HawalaService(PumpDbFactory dbf, PermissionService perm) { _dbf = dbf; _perm = perm; }

    public async Task<List<HawalaQuota>> ListAsync(long accountId, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.HawalaQuotas.AsNoTracking().Where(x => x.AccountId == accountId)
                       .OrderBy(x => x.SortIndex).ThenBy(x => x.Id).ToListAsync(ct);
    }

    /// <summary>
    /// همهٔ ردیف‌های حساب — جدولِ زنده و جدول‌های آرشیو. ⚠️ آرشیو هم، وگرنه «جدول جدید»
    /// برداشت‌های گذشته را از حواله پاک می‌کرد و مانده دروغ می‌گفت.
    /// </summary>
    public async Task<List<DebtRow>> AccountRowsAsync(long accountId, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var rows = await LiveRows(db, accountId).ToListAsync(ct);
        await AddArchivedAsync(db, accountId, rows.Add, ct);
        return rows;
    }

    // Both endpoints equal the requested account. Equality alone can cause
    // a full scan when the other ledger column is almost entirely NULL.
    private static IQueryable<DebtRow> LiveRows(PumpDbContext db, long id) =>
        db.DebtRows.AsNoTracking()
            .Where(r => ((r.FuelAccountId >= id && r.FuelAccountId <= id)
                      || (r.MoneyAccountId >= id && r.MoneyAccountId <= id))
                     && r.Hawala != null && r.Hawala != "");

    // Only materialize matches for this read. Do not retain every active entity or archive JSON.
    public async Task<HawalaCalc.TakeIndex> ReadTakesAsync(long accountId, IEnumerable<HawalaQuota> quotas,
                                                          CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        var index = new HawalaCalc.TakeIndex(quotas.Select(q => q.Number));
        await using var db = _dbf.Create();
        var query = LiveRows(db, accountId)
            .Select(r => new DebtRow
            {
                DateShamsi = r.DateShamsi, Name = r.Name, Liters = r.Liters, DateKey = r.DateKey,
                Hawala = r.Hawala, Fuel = r.Fuel, DeletedAt = r.DeletedAt
            });
        await foreach (var row in query.AsAsyncEnumerable().WithCancellation(ct))
            index.Add(row);
        await AddArchivedAsync(db, accountId, index.Add, ct);
        return index;
    }

    private static async Task AddArchivedAsync(PumpDbContext db, long accountId, Action<DebtRow> add, CancellationToken ct)
    {
        var arcs = db.DebtTableArchives.AsNoTracking().Where(x => x.AccountId == accountId)
            .Select(x => new DebtTableArchive { Id = x.Id, RowsJson = x.RowsJson });
        await foreach (var archive in arcs.AsAsyncEnumerable().WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var row in DebtorService.ArchiveRows(archive))
                if (!string.IsNullOrWhiteSpace(row.Hawala)) add(row);
        }
    }

    /// <returns>خطا (فارسی) یا ‎null‎.</returns>
    public async Task<string?> AddAsync(long accountId, string number, decimal liters, string? note,
                                        CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        var n = HawalaCalc.Norm(number);
        if (n.Length == 0) return "شمارهٔ حواله را بنویسید";
        if (liters <= 0m) return "مقدارِ تیلِ حواله را بنویسید";
        await using var db = _dbf.Create();
        var all = await db.HawalaQuotas.Where(x => x.AccountId == accountId).ToListAsync(ct);
        if (all.Any(x => HawalaCalc.Norm(x.Number) == n)) return "حوالهٔ " + n + " در همین حساب از پیش ثبت است";
        db.HawalaQuotas.Add(new HawalaQuota
        {
            AccountId = accountId, Number = n, Liters = liters,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            DateShamsi = Shamsi.Today(),
            SortIndex = all.Count == 0 ? 1 : all.Max(x => x.SortIndex) + 1,
        });
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task UpdateAsync(long id, decimal liters, string? note, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var q = await db.HawalaQuotas.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (q is null) return;
        q.Liters = liters;
        q.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var q = await db.HawalaQuotas.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (q is null) return;
        db.HawalaQuotas.Remove(q);          // حذفِ نرم — ‎PumpDbContext‎
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// ══ نقطهٔ سرخِ کارتِ قرض‌دار (۱۴۰۵/۰۷/۲۸) ═════════════════════════════════════
    /// «وقتی ۷۰ تا ۱۰۰ تیلش رفت… بیرون، سرِ کادرِ قرض‌دار هم، مثلِ کشویی‌های ماه و سال.»
    /// شناسهٔ حساب‌هایی که دستِ‌کم یک حوالهٔ ۷۰٪ رفته، تمام یا سوخته دارند.
    /// ⚡ یک پرسش برای همهٔ حواله‌ها؛ ردیف‌ها فقط برای همان چند حسابی که حواله دارند.
    /// </summary>
    public async Task<HashSet<long>> AlertAccountsAsync(Func<long, DebtStatusInfo?> account,
                                                        CancellationToken ct = default, long[]? visible = null)
    {
        _perm.Require(Permission.ViewData);
        List<HawalaQuota> qs;
        await using (var db = _dbf.Create())
        {
            var query = db.HawalaQuotas.AsNoTracking();
            if (visible != null) query = query.Where(q => visible.Contains(q.AccountId));
            qs = await query.ToListAsync(ct);
        }
        var hit = new HashSet<long>();
        foreach (var g in qs.GroupBy(q => q.AccountId))
        {
            ct.ThrowIfCancellationRequested();
            var takes = await ReadTakesAsync(g.Key, g, ct);
            var st = account(g.Key);
            if (g.Any(q => HawalaCalc.FromTakings(q, takes.Ordered(q.Number), st).Alert)) hit.Add(g.Key);
        }
        return hit;
    }

    /// <summary>نقطهٔ سرخِ دکمه: دستِ‌کم یک حواله ۷۰٪ رفته یا تمام شده؟ (بی حواله ⇒ یک پرسشِ ارزان)</summary>
    /// <remarks>
    /// ⚡ حالِ حساب (<paramref name="account"/>) <b>فقط اگر حواله‌ای هست</b> حساب می‌شود — با هر
    /// باز شدنِ حساب صدا زده می‌شود، و حسابِ بی‌حواله (بیشترِ حساب‌ها) نباید حتی یک دور روی
    /// ردیف‌هایش بزند (‎scrollperf‎: «حسابِ قرض‌دار، بارِ دوم»).
    /// </remarks>
    public async Task<(int Count, int Alerts)> AlertAsync(long accountId, Func<DebtStatusInfo>? account = null,
                                                          CancellationToken ct = default)
    {
        var qs = await ListAsync(accountId, ct);
        if (qs.Count == 0) return (0, 0);
        var takes = await ReadTakesAsync(accountId, qs, ct);
        var st = account?.Invoke();
        return (qs.Count, qs.Count(q => HawalaCalc.FromTakings(q, takes.Ordered(q.Number), st).Alert));
    }
}
