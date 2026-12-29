using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ دفترهای ماهانه ═════════════════════════════════════════════════════════
/// خواندن/نوشتنِ هر جدولی که «ردیفِ تاریخ‌دار» است. یک‌جا نوشته می‌شود تا
/// همهٔ این بخش‌ها یک رفتار داشته باشند: همان فیلترِ ماه، همان مرتب‌سازیِ
/// عددیِ تاریخ، همان اجازه‌ها و همان سطلِ زباله.
/// </summary>
public sealed partial class LedgerService<T> where T : EntityBase, ILedgerRow, new()
{
    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;
    private readonly TrashService _trash;
    private readonly string _kind;
    private readonly Func<T, string> _label;
    private static decimal? TryAmountGroups(Microsoft.Data.Sqlite.SqliteCommand command, CancellationToken ct)
    {
        // Fall back to the original row-order decimal addition if grouping
        // could change intermediate precision or the values are mostly unique.
        // <=1e9 rows * <=1e9 per row * <=1e9 scale fits the 96-bit mantissa.
        command.CommandText = """
            SELECT Amount, COUNT(*) FROM Expenses
            WHERE DeletedAt IS NULL GROUP BY Amount LIMIT 4097
            """;
        using var reader = command.ExecuteReader();
        int groups = 0;
        long rows = 0;
        decimal total = 0;
        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            var amount = reader.GetDecimal(0);
            var count = reader.GetInt64(1);
            if (++groups > 4096 || count > 1_000_000_000 - rows ||
                amount is < -1_000_000_000m or > 1_000_000_000m || amount.Scale > 9)
                return null;
            rows += count;
            total += amount * count;
        }
        return total;
    }

    private sealed record ExpenseTotal(ReadSnapshot Read, decimal Amount);
    private volatile ExpenseTotal? _expenses;

    private readonly Permission _write;
    private readonly Permission _delete;

    /// <param name="writePermission">
    /// اجازه‌ای که برای افزودن/ویرایش لازم است. پیش‌فرض ‎EditData‎ (کارمند هم
    /// می‌تواند)، ولی دفترهایی که نسخهٔ وب ‎requireAdmin()‎ رویشان دارد با
    /// <see cref="Permission.ManagerOnly"/> ساخته می‌شوند.
    /// </param>
    public LedgerService(PumpDbFactory dbf, PermissionService perm, TrashService trash,
                         string kind, Func<T, string> label,
                         Permission writePermission = Permission.EditData)
    {
        _dbf = dbf; _perm = perm; _trash = trash; _kind = kind; _label = label;
        _write = writePermission;
        // حذف دستِ‌کم به‌سختیِ نوشتن است: اگر نوشتن مدیر می‌خواهد، حذف هم.
        _delete = writePermission == Permission.ManagerOnly
            ? Permission.ManagerOnly : Permission.DeleteData;
    }

    // Share the pager's indexed year predicate. Keep unfiltered reads in
    // their original order and retain prefix matching for non-calendar keys.
    private static IQueryable<T> FilteredRows(PumpYaqobi.Persistence.PumpDbContext db, string? monthKey)
    {
        var rows = db.Set<T>().AsNoTracking();
        if (string.IsNullOrWhiteSpace(monthKey)) return rows;
        if (!monthKey.EndsWith('/')) return rows.Where(x => x.MonthKey == monthKey);
        if (monthKey.Length == 5 && monthKey.AsSpan(0, 4).IndexOfAnyExceptInRange('0', '9') < 0)
            return Window(db, monthKey);
        return rows.Where(x => x.MonthKey != null && x.MonthKey.StartsWith(monthKey));
    }

    public async Task<List<T>> ListAsync(string? monthKey, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        // ⚠️ سه حالت، همان سه گزینهٔ کشویِ سایت:
        //   «1405/07» یک ماه · «1405/» همهٔ ماه‌های آن سال · خالی همهٔ سال‌ها
        var q = FilteredRows(db, monthKey);
        return await q.OrderBy(x => x.DateKey).ThenBy(x => x.Id).ToListAsync(ct);
    }

    /// <summary>
    /// ══ جمعِ یک ستونِ عددی، بی ساختنِ حتی یک شیء ═══════════════════════════
    ///
    /// ⚠️ چرا لازم شد: «مصارفِ کل» با ‎ListAsync(null)‎ حساب می‌شد، یعنی
    /// <b>همهٔ ردیف‌های همهٔ ماه‌ها</b> به شیءِ کامل تبدیل می‌شدند تا یک عدد
    /// جمع شود — و این کار با هر بار باز شدنِ بخش و <b>هر ویرایشِ هر خانه</b>
    /// تکرار می‌شد.
    ///
    /// ⚠️ ‎SUM‎ را به SQLite نمی‌دهیم: مبلغ‌ها متن ذخیره می‌شوند و
    /// ‎CAST(... AS REAL)‎ برای حساب‌داری خطرناک است (همان قاعده‌ای که
    /// ‎ToolsDataService.LoadSummarisedAsync‎ هم رعایت می‌کند). پس فقط همان
    /// یک ستون خوانده و در حافظه با ‎decimal‎ جمع می‌شود — بی گرد کردن، بی
    /// تبدیلِ شناور.
    /// </summary>
    public async Task<decimal> SumAsync(
        System.Linq.Expressions.Expression<Func<T, decimal>> column,
        string? monthKey = null, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        if (typeof(T) == typeof(Expense) && string.IsNullOrWhiteSpace(monthKey)
            && column.Body is System.Linq.Expressions.MemberExpression member
            && member.Expression == column.Parameters[0] && member.Member.Name == nameof(Expense.Amount))
        {
            await db.Database.OpenConnectionAsync(ct);
            var connection = (Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection();
            using var snapshot = connection.BeginTransaction(deferred: true);
            var read = new ReadSnapshot(snapshot);
            var previous = _expenses;
            ct.ThrowIfCancellationRequested();
            if (previous != null && previous.Read.Matches(read)) return previous.Amount;
            var cache = new DailyIndex();
            if (cache.Read(snapshot, false, ct) is { } totals)
            {
                var amount = totals.Sum(t => t.Money);
                cache.Publish(snapshot, ct);
                return amount;
            }
            using var command = connection.CreateCommand();
            command.Transaction = snapshot;
            // Repeated amounts are common. Count identical TEXT values on
            // the covering index, never cast financial amounts to SQLite REAL.
            if (TryAmountGroups(command, ct) is decimal grouped)
            {
                _expenses = new ExpenseTotal(read, grouped);
                return grouped;
            }
            command.CommandText = "SELECT Amount FROM Expenses NOT INDEXED WHERE DeletedAt IS NULL";
            using var reader = command.ExecuteReader();
            decimal total = 0m;
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                total += reader.GetDecimal(0);
            }
            _expenses = new ExpenseTotal(read, total);
            return total;
        }
        var q = FilteredRows(db, monthKey);

        var sum = 0m;
        await foreach (var v in q.Select(column).AsAsyncEnumerable().WithCancellation(ct)) sum += v;
        return sum;
    }

    /// <summary>
    /// ══ فقط چند ستون، نه کلِ ردیف ═══════════════════════════════════════════
    ///
    /// خواهرِ <see cref="SumAsync"/> برای وقتی که یک عدد کافی نیست ولی کلِ
    /// شیء هم لازم نیست.
    ///
    /// ⚠️ چرا لازم شد: داشبورد با هر بار باز شدن ‎ListAsync(null)‎ می‌زد —
    /// یعنی <b>همهٔ ردیف‌های همهٔ سال‌ها</b> به شیءِ کامل درمی‌آمدند تا فقط
    /// «مانده گاوصندوق» حساب شود. سنجشِ ‎dashperf‎ با شش هزار ردیف: ۲۲۲
    /// میلی‌ثانیه فقط خواندنِ داده، و خطی با شمارِ ردیف بالا می‌رفت. همان
    /// «بازگشت به صفحهٔ اصلی کند است»ی که گزارش شد.
    ///
    /// ⚠️ و مثلِ ‎SumAsync‎، هیچ حسابی به SQLite داده نمی‌شود: مبلغ‌ها متن
    /// ذخیره می‌شوند و ‎CAST(... AS REAL)‎ برای حساب‌داری خطرناک است. این‌جا
    /// فقط ستون‌های خواسته‌شده خوانده می‌شوند و حساب در حافظه با ‎decimal‎
    /// انجام می‌گیرد.
    /// </summary>
    public async Task<List<TOut>> SelectAsync<TOut>(
        System.Linq.Expressions.Expression<Func<T, TOut>> projection,
        string? monthKey = null, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var q = FilteredRows(db, monthKey);
        return await q.OrderBy(x => x.DateKey).ThenBy(x => x.Id).Select(projection).ToListAsync(ct);
    }

    public async Task<List<string?>> DatesInMonthAsync(string month, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Set<T>().AsNoTracking()
            .Where(row => row.MonthKey == month)
            .Select(row => row.DateShamsi).Distinct().ToListAsync(ct);
    }

    public async Task<List<string>> MonthsAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await MonthKeysAsync(db, ct);
    }

    public async Task<T> AddAsync(T row, CancellationToken ct = default)
    {
        _perm.Require(_write);
        Normalize(row);
        await using var db = _dbf.Create();
        // SQLite admits one writer. Queue concurrent ledger inserts before
        // opening their connections instead of blocking 50 callers in busy waits.
        await _dbf.LedgerInserts.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _perm.Require(_write);
            if (db.Database.GetDbConnection().DataSource != _dbf.DbPath)
                throw new InvalidOperationException("دفتر تغییر کرد. ثبت انجام نشد.");
            db.Set<T>().Add(row);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return row;
        }
        finally { _dbf.LedgerInserts.Release(); }
    }

    public async Task UpdateAsync(T row, CancellationToken ct = default)
    {
        _perm.Require(_write);
        Normalize(row);
        await using var db = _dbf.Create();
        db.TrackEdit(row);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(_delete);
        await using var db = _dbf.Create();
        var row = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return;
        await _trash.RememberAsync(db, _kind, _label(row), row, ct);
        db.Set<T>().Remove(row);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>کلیدهای تاریخ همیشه از روی رشتهٔ تاریخ ساخته می‌شوند — یک‌جا.</summary>
    public static void Normalize(T row)
    {
        if (string.IsNullOrWhiteSpace(row.DateShamsi)) row.DateShamsi = Shamsi.Today();
        row.DateKey = Shamsi.Key(row.DateShamsi);
        row.MonthKey = Shamsi.MonthKey(row.DateShamsi);
    }
}
