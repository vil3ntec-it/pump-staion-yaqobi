using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ تیل امانت ═════════════════════════════════════════════════════════════
/// کادرهای حسابِ امانت و ردیف‌هایشان. ضریب‌های محاسبه در تنظیمات می‌نشینند
/// تا هم قابلِ تغییر باشند و هم یک نسخه بیشتر نداشته باشند.
/// </summary>
public sealed class AmanatDataService
{
    private const string SettingsKey = "amanat.settings";

    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;
    private readonly TrashService _trash;
    private readonly SettingsService _settings;

    public AmanatDataService(PumpDbFactory dbf, PermissionService perm, TrashService trash,
                             SettingsService settings)
    { _dbf = dbf; _perm = perm; _trash = trash; _settings = settings; }

    public Application.Services.AmanatSettings Settings()
    {
        var raw = _settings.Get(SettingsKey);
        if (string.IsNullOrWhiteSpace(raw)) return Application.Services.AmanatSettings.Default;
        try
        {
            return System.Text.Json.JsonSerializer
                .Deserialize<Application.Services.AmanatSettings>(raw)
                ?? Application.Services.AmanatSettings.Default;
        }
        catch { return Application.Services.AmanatSettings.Default; }
    }

    public void SaveSettings(Application.Services.AmanatSettings s) =>
        _settings.Set(SettingsKey, System.Text.Json.JsonSerializer.Serialize(s));

    public async Task<List<AmanatAccount>> ListAsync(FuelType fuel, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.AmanatAccounts.AsNoTracking().Include(a => a.Rows)
                       .Where(a => a.Fuel == fuel).OrderBy(a => a.Name).ToListAsync(ct);
    }

    public async Task<List<AmanatAccount>?> DirectoryAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        // Include archived rows in the size check only. Do not walk every
        // soft-deleted row just to decide which reader to use.
        if (!await db.AmanatRows.IgnoreQueryFilters().Skip(20000).AnyAsync(ct)) return null;
        return await db.AmanatAccounts.AsNoTracking().OrderBy(a => a.Id).ToListAsync(ct);
    }

    public async Task<AmanatAccount?> FullAccountAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.AmanatAccounts.AsNoTracking().Include(a => a.Rows)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    public AmanatAccountCalc ReadTotals(AmanatAccount account, AmanatService calc,
        AmanatSettings settings, Func<AmanatRow, decimal> days, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        IEnumerable<AmanatRow> Stream()
        {
            foreach (var row in db.AmanatRows.AsNoTracking().Where(r => r.AccountId == account.Id))
            {
                ct.ThrowIfCancellationRequested();
                yield return row;
            }
        }
        return calc.AccountCalc(account, settings, days, Stream());
    }

    public bool MatchesDirectory(AmanatAccount account, string search, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        var query = PostingService.NormFa(search);
        if (query.Length == 0) return true;
        var tail = PostingService.NormFa(account.Name + " " + account.Note);
        if (tail.Contains(query, StringComparison.Ordinal)) return true;
        using var db = _dbf.Create();
        var names = db.AmanatRows.AsNoTracking().Where(r => r.AccountId == account.Id)
            .Select(r => new { r.Name, r.ToAccount });
        foreach (var row in names)
        {
            ct.ThrowIfCancellationRequested();
            // Matches joins fields with whitespace before normalization. Keep
            // enough suffix to match a query spanning two or more fields.
            var part = PostingService.NormFa(row.Name + " " + row.ToAccount);
            if (part.Length == 0) continue;
            tail = tail.Length == 0 ? part : tail + " " + part;
            if (tail.Contains(query, StringComparison.Ordinal)) return true;
            if (tail.Length > query.Length) tail = tail[^query.Length..];
        }
        return false;
    }

    public async Task<AmanatAccount> AddAsync(FuelType fuel, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var a = new AmanatAccount
        {
            Fuel = fuel,
            Name = "",
            LegacyId = "AMA" + Guid.NewGuid().ToString("N")[..8],
        };
        a.Rows.Add(new AmanatRow { SortIndex = 0, DateShamsi = Shamsi.Today(), DateKey = Shamsi.Key(Shamsi.Today()) });
        db.AmanatAccounts.Add(a);
        await db.SaveChangesAsync(ct);
        return a;
    }

    public async Task UpdateAccountAsync(AmanatAccount a, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        db.TrackEdit(a);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveRowAsync(AmanatRow r, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        r.DateKey = Shamsi.Key(r.DateShamsi);
        await using var db = _dbf.Create();
        if (r.Id == 0) db.AmanatRows.Add(r);
        else db.TrackEdit(r);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>چند ردیف با یک ‎SaveChanges‎ — قفلِ فیصدیِ ردیف‌های بسته هنگامِ باز شدنِ بخش
    /// (ذخیرهٔ تک‌تک با هزاران ردیف بخش را ده‌ها ثانیه می‌ایستاند).</summary>
    public async Task SaveRowsAsync(IReadOnlyList<AmanatRow> rows, CancellationToken ct = default)
    {
        if (rows.Count == 0) return;
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        foreach (var r in rows)
        {
            r.DateKey = Shamsi.Key(r.DateShamsi);
            if (r.Id == 0) db.AmanatRows.Add(r);
            else db.TrackEdit(r);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteRowAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var r = await db.AmanatRows.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return;
        await _trash.RememberAsync(db, "amanatrow", (r.Name ?? "") + " — " + (r.DateShamsi ?? ""), r, ct);
        db.AmanatRows.Remove(r);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAccountAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var a = await db.AmanatAccounts.Include(x => x.Rows).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return;
        await _trash.RememberAsync(db, "amanat", a.Name ?? "", a, ct);
        db.AmanatAccounts.Remove(a);
        await db.SaveChangesAsync(ct);
    }
}
