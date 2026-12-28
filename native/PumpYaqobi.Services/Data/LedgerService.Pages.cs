using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

public readonly record struct LedgerCursor(int DateKey, long Id);
public sealed record LedgerPage<T>(List<T> Items, bool HasPrevious, bool HasNext)
{
    public bool Paged => HasPrevious || HasNext;
}

public sealed partial class LedgerService<T>
{
    // The ordinary editor and keyboard behavior stay unchanged for small months.
    public const int InlineRows = 20_000;
    public const int PageSize = 256;

    // The identifier comes from the EF model. Data, including dates and cursors, is bound.
    private static string Table(PumpDbContext db) =>
        "\"" + db.Model.FindEntityType(typeof(T))!.GetTableName()!.Replace("\"", "\"\"") + "\"";

    private static IQueryable<T> Window(PumpDbContext db, string? key)
    {
        var query = db.Set<T>().AsNoTracking();
        if (string.IsNullOrWhiteSpace(key))
        {
            // ActiveHistory orders equal dates by ascending rowid but dates
            // descending. Neither traversal satisfies DateKey, Id together.
            // Use the existing date/rowid index in both directions, retaining
            // the EF soft-delete predicate on the outer query.
            return typeof(T) == typeof(Expense)
                ? db.Set<T>().FromSqlRaw("SELECT * FROM Expenses INDEXED BY IX_Expenses_DateKey").AsNoTracking()
                : query;
        }
        if (!key.EndsWith('/')) return query.Where(x => x.MonthKey == key);
        // Keep the year picker equivalent to the existing prefix filter.
        if (key.Length == 5)
        {
            // EF translates Substring(0, 5) to substr(MonthKey, 0 + 1, 5).
            // SQLite needs the exact indexed expression, even for constants.
            // Only the quoted EF table name is inserted. Bind the prefix.
            var sql = "SELECT * FROM " + Table(db) + " WHERE substr(MonthKey,1,5) = {0}";
            return db.Set<T>().FromSqlRaw(sql, key).AsNoTracking();
        }
        return query.Where(x => x.MonthKey != null && x.MonthKey.StartsWith(key));
    }

    private static IOrderedQueryable<T> Sorted(IQueryable<T> query, bool backwards) =>
        backwards ? query.OrderByDescending(x => x.DateKey).ThenByDescending(x => x.Id)
                  : query.OrderBy(x => x.DateKey).ThenBy(x => x.Id);

    public async Task<LedgerPage<T>> ReadPageAsync(string? month, LedgerCursor? cursor = null,
        bool backwards = false, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var query = Window(db, month);
        // Use one deferred read snapshot, without reserving the SQLite writer.
        await db.Database.OpenConnectionAsync(ct);
        var connection = (Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection();
        using var read = connection.BeginTransaction(deferred: true);
        await using var transaction = await db.Database.UseTransactionAsync(read, ct);
        List<T> data;
        bool more;
        if (cursor is { } mark)
        {
            // SQLite seeks to the date but may scan every tie for a tuple
            // comparison. Seek the rowid within that date, then the next date.
            var day = query.Where(x => x.DateKey == mark.DateKey);
            var same = backwards ? day.Where(x => x.Id < mark.Id) : day.Where(x => x.Id > mark.Id);
            data = await Sorted(same, backwards).Take(PageSize + 1).ToListAsync(ct);
            if (data.Count <= PageSize)
            {
                var rest = backwards ? query.Where(x => x.DateKey < mark.DateKey)
                                     : query.Where(x => x.DateKey > mark.DateKey);
                data.AddRange(await Sorted(rest, backwards).Take(PageSize + 1 - data.Count).ToListAsync(ct));
            }
            more = data.Count > PageSize;
        }
        else
        {
            var ordered = Sorted(query, backwards);
            var large = backwards || await ordered.Skip(InlineRows)
                .Select(x => (long?)x.Id).FirstOrDefaultAsync(ct) != null;
            var limit = large ? PageSize : InlineRows;
            data = await ordered.Take(limit + 1).ToListAsync(ct);
            more = data.Count > limit;
        }
        if (more) data.RemoveAt(data.Count - 1);
        if (backwards) data.Reverse();
        return new(data, backwards ? more : cursor.HasValue, backwards ? cursor.HasValue : more);
    }

    // SQLite's async provider runs synchronously. Enumerate on the caller's worker.
    // Always use the same entity and decimal calculators as the inline editor.
    public TResult FoldSummary<TResult>(string? month, Func<IEnumerable<T>, TResult> calculate, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        var ordered = SummaryFields(Sorted(Window(db, month), false));
        IEnumerable<T> Stream()
        {
            foreach (var row in ordered)
            {
                ct.ThrowIfCancellationRequested();
                yield return row;
            }
        }
        return calculate(Stream());
    }

    private static IQueryable<T> SummaryFields(IQueryable<T> source)
    {
        // These are exactly the inputs of the four existing calculators. Skip
        // notes, names and sync metadata during the full-range aggregate only.
        if (typeof(T) == typeof(RetailRow))
            return (IQueryable<T>)((IQueryable<RetailRow>)source).Select(r => new RetailRow
            {
                Liters = r.Liters, PricePerLiter = r.PricePerLiter, Rasid = r.Rasid,
                ByMoney = r.ByMoney, Bardagi = r.Bardagi
            });
        if (typeof(T) == typeof(Expense))
            return (IQueryable<T>)((IQueryable<Expense>)source).Select(r => new Expense
            { DateShamsi = r.DateShamsi, Amount = r.Amount });
        if (typeof(T) == typeof(SafeEntry))
            return (IQueryable<T>)((IQueryable<SafeEntry>)source).Select(r => new SafeEntry
            { Kind = r.Kind, Currency = r.Currency, Amount = r.Amount });
        if (typeof(T) == typeof(ExchangeRow))
            return (IQueryable<T>)((IQueryable<ExchangeRow>)source).Select(r => new ExchangeRow
            { Amount = r.Amount, Rate = r.Rate, Bardagi = r.Bardagi });
        return source;
    }

    private static string MonthKeysSql(PumpDbContext db)
    {
        // SQLite otherwise picks ActiveHistory for MAX(MonthKey), walking
        // all expense rows once for each distinct month. Keep both seeks
        // on the existing partial month index, including after ANALYZE.
        var table = Table(db);
        if (typeof(T) == typeof(Expense)) table += " INDEXED BY IX_Expenses_ActiveMonthDate";
        return $"""
            WITH RECURSIVE months(k) AS (
                SELECT MAX(MonthKey) FROM {table} WHERE DeletedAt IS NULL AND MonthKey > ''
                UNION ALL
                SELECT (SELECT MAX(MonthKey) FROM {table}
                        WHERE DeletedAt IS NULL AND MonthKey > '' AND MonthKey < months.k)
                FROM months WHERE k IS NOT NULL
            )
            SELECT k AS Value FROM months WHERE k IS NOT NULL ORDER BY k DESC
            """;
    }

    private Task<List<string>> MonthKeysAsync(PumpDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<string>(MonthKeysSql(db)).ToListAsync(ct);

    // Reports iterate twice (summary, then details). Reject a changed database
    // instead of silently printing a different set on the second pass.
    public IReadOnlyList<T> ReportRows(string? month)
    {
        _perm.Require(Permission.ViewData);
        return new ReportSource(this, month);
    }

    private sealed class ReportSource(LedgerService<T> service, string? month) : IReadOnlyList<T>
    {
        private readonly string _ledger = service._dbf.DbPath;
        private readonly long _version = DataVersion.FinancialSummary;

        private void Verify()
        {
            service._perm.Require(Permission.ViewData);
            if (_ledger != service._dbf.DbPath || _version != DataVersion.FinancialSummary)
                throw new InvalidOperationException("دفتر تغییر کرد. گزارش را دوباره باز کنید.");
        }

        public int Count
        {
            get
            {
                using var db = service._dbf.Create();
                Verify();
                var n = Window(db, month).Count();
                Verify();
                return n;
            }
        }

        public T this[int index]
        {
            get
            {
                if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
                using var db = service._dbf.Create();
                Verify();
                var row = Sorted(Window(db, month), false).Skip(index).FirstOrDefault();
                Verify();
                return row ?? throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            using var db = service._dbf.Create();
            Verify();
            foreach (var row in Sorted(Window(db, month), false))
                yield return row;
            Verify();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
