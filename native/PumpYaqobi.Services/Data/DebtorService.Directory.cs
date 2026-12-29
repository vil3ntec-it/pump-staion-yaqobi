using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;

namespace PumpYaqobi.Services.Data;

public sealed partial class DebtorService
{
    public const int DirectorySize = 192;
    public sealed record Cursor(string Name, string? Phone, long Id);
    public sealed record DirectoryPage(List<Debtor> People,
        Dictionary<long, List<DebtAccount>> Accounts, Cursor? Next)
    {
        public bool TotalsPending { get; init; }
    }

    public async Task PrepareSearchAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        await db.Database.OpenConnectionAsync(ct);
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        await DebtorSearch.BuildAsync(conn, ct).ConfigureAwait(false);
    }

    public Task<DirectoryPage> PageAsync(bool noInvoice, string search = "",
        Cursor? after = null, CancellationToken ct = default) =>
        ReadDirectoryAsync(noInvoice, search, after, ct, null);

    // Keep the existing complete PageAsync contract for reports and non-UI readers.
    public Task<DirectoryPage> DirectoryCardsAsync(bool noInvoice, string search, Cursor? after, CancellationToken ct) =>
        ReadDirectoryAsync(noInvoice, search, after, ct, null, deferLarge: true);

    public async Task<Dictionary<long, List<DebtAccount>>> CardTotalsAsync(List<long> people, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        await db.Database.OpenConnectionAsync(ct);
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        using var tx = conn.BeginTransaction(deferred: true);
        await db.Database.UseTransactionAsync(tx, ct);
        using var interrupt = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(conn.Handle));
        try
        {
            ct.ThrowIfCancellationRequested();
            var result = await SummariesAsync(db, people, true, ct);
            ct.ThrowIfCancellationRequested();
            tx.Commit();
            return result;
        }
        catch (SqliteException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
    }

    // Keyboard jumps use the same matching and ordering as the visible cards.
    // Keep page navigation cursor-based. Only an explicit jump uses an ordinal.
    public async Task<Debtor?> AtNumberAsync(bool noInvoice, string search, int number, CancellationToken ct)
    {
        if (number < 1) return null;
        return (await ReadDirectoryAsync(noInvoice, search, null, ct, number)).People.SingleOrDefault();
    }

    private async Task<DirectoryPage> ReadDirectoryAsync(bool noInvoice, string search,
        Cursor? after, CancellationToken ct, int? number, bool deferLarge = false)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        await db.Database.OpenConnectionAsync(ct);
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        using var tx = conn.BeginTransaction(deferred: true);
        await db.Database.UseTransactionAsync(tx, ct);
        var term = search.Trim();
        var phrase = DebtorSearch.Phrase(term);
        var useIndex = phrase != null && DebtorSearch.Ready(conn);
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        var where = "d.DeletedAt IS NULL AND d.IsNoInvoice=$type";
        cmd.Parameters.AddWithValue("$type", noInvoice);
        if (after != null)
        {
            // Same secondary order as IX_Debtors_ActiveSearch, including NULL phones.
            where += """
                 AND d.Name >= $name AND
                 (d.Name > $name OR d.Phone > $phone OR ($phone IS NULL AND d.Phone IS NOT NULL)
                  OR (d.Phone IS $phone AND d.Id > $id))
                """;
            cmd.Parameters.AddWithValue("$name", after.Name);
            cmd.Parameters.AddWithValue("$phone", (object?)after.Phone ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", after.Id);
        }
        var order = " ORDER BY d.Name,d.Phone,d.Id";
        var scan = "SELECT d.Id,d.Name,d.Phone FROM Debtors d WHERE " + where + order;
        var skip = number.GetValueOrDefault(1) - 1;
        if (number.HasValue && term.Length == 0)
        {
            scan += " LIMIT 1 OFFSET $skip";
            cmd.Parameters.AddWithValue("$skip", skip);
            skip = 0;
        }
        var ids = new List<long>(number.HasValue ? 1 : DirectorySize + 1);
        void Read(string sql)
        {
            cmd.CommandText = sql;
            using var interrupt = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(conn.Handle));
            try
            {
                ct.ThrowIfCancellationRequested();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    if (term.Length != 0 && !reader.GetString(1).Contains(term, StringComparison.OrdinalIgnoreCase)
                        && (reader.IsDBNull(2) || !reader.GetString(2).Contains(term, StringComparison.OrdinalIgnoreCase))) continue;
                    if (skip > 0) { skip--; continue; }
                    ids.Add(reader.GetInt64(0));
                    if (number.HasValue || ids.Count > DirectorySize) break;
                }
            }
            catch (SqliteException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        }
        // Frequent terms can match almost the entire ledger. Avoid sorting a large
        // match set if the first block in display order already fills the page.
        if (useIndex)
        {
            if (!number.HasValue) Read(scan + " LIMIT 1024");
            if (ids.Count <= DirectorySize)
            {
                ids.Clear();
                cmd.Parameters.AddWithValue("$q", phrase!);
                Read("SELECT d.Id,d.Name,d.Phone FROM FbNames1 CROSS JOIN Debtors d ON d.Id=FbNames1.rowid " +
                     "WHERE FbNames1 MATCH $q AND " + where + order);
            }
        }
        else
        {
            // For digits and Persian substrings let SQLite screen its covering
            // index directly. No managed allocation per rejected row, even
            // before the optional search index is ready.
            if (term.Length > 0 && term.All(ch => char.IsAsciiDigit(ch) || ch is >= '\u0600' and <= '\u06ff'))
            {
                cmd.Parameters.AddWithValue("$s", term);
                scan = "SELECT d.Id,d.Name,d.Phone FROM Debtors d WHERE " + where +
                    " AND (instr(d.Name,$s)>0 OR instr(d.Phone,$s)>0)" + order;
            }
            Read(scan);
        }
        var more = ids.Count > DirectorySize;
        if (more) ids.RemoveAt(DirectorySize);
        var rows = await db.Debtors.AsNoTracking().Where(d => ids.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, ct);
        var people = ids.Select(id => rows[id]).ToList();
        // A primary-key probe, not a count. Sparse IDs can defer a small ledger as well.
        var pending = deferLarge && ids.Count != 0 &&
            await db.DebtRows.IgnoreQueryFilters().AnyAsync(r => r.Id > 100000, ct);
        var accounts = number.HasValue ? new Dictionary<long, List<DebtAccount>>()
            : await SummariesAsync(db, ids, true, ct, metadataOnly: pending);
        tx.Commit();
        var last = people.LastOrDefault();
        return new(people, accounts, more ? new(last!.Name!, last.Phone, last.Id) : null) { TotalsPending = pending };
    }

    public async Task<Debtor?> FindPersonAsync(bool noInvoice, long id)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Debtors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id && d.IsNoInvoice == noInvoice);
    }

    public async Task<bool> LiveKeyAsync(bool noInvoice, long id, long? sub)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Debtors.AnyAsync(d => d.Id == id && d.IsNoInvoice == noInvoice)
            && (!sub.HasValue || await db.DebtAccounts.AnyAsync(a => a.DebtorId == id && a.Id == sub));
    }

    // Keep small ledgers instant. A large ledger uses a live prefix lookup
    // instead of caching every account in each editor.
    public async Task<IEnumerable<string>> CompletionNamesAsync(bool slash)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        const int maximum = 1024;
        if (await db.DebtAccounts.AsNoTracking().Skip(maximum).AnyAsync()
            || await db.Debtors.AsNoTracking().Skip(maximum).AnyAsync()) return Array.Empty<string>();
        if (!slash) return await db.Debtors.AsNoTracking().Where(d => !d.IsNoInvoice)
            .Select(d => d.Name!).Take(maximum).ToListAsync();
        var names = await (from a in db.DebtAccounts.AsNoTracking()
                           join d in db.Debtors.AsNoTracking() on (a.MainOfDebtorId ?? a.DebtorId) equals (long?)d.Id
                           select a.MainOfDebtorId != null ? d.Name! : (d.Name + " " + a.Name).Trim())
            .Take(maximum).ToListAsync();
        names.Add(PumpYaqobi.Application.Services.PostingService.RetailWord);
        return names;
    }

    // Completion is optional. Query names only after the user types and keep
    // only the best result. Never fetch account units or ledger rows here.
    public string? Complete(string prefix, bool slash, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        if (string.IsNullOrEmpty(prefix)) return null;
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        using var cmd = conn.CreateCommand();
        var token = prefix.Split(' ', 2)[0];
        // An indexed range on the first word also finds "person subaccount".
        // Latin initials can be upper or lower case. The final comparison
        // still uses the editor's culture and ranks by length, then name.
        string range = "";
        if (token.Length > 0 && token.All(c => c is >= '\u0600' and <= '\u06ff' || char.IsAsciiDigit(c)))
        {
            range = " AND d.Name >= $prefix AND d.Name < $end";
            cmd.Parameters.AddWithValue("$prefix", token);
            cmd.Parameters.AddWithValue("$end", token[..^1] + (char)(token[^1] + 1));
        }
        else if (token.Length > 0 && char.IsAsciiLetter(token[0]))
        {
            range = " AND ((d.Name >= $a AND d.Name < $b) OR (d.Name >= $c AND d.Name < $e))";
            var a = char.ToLowerInvariant(token[0]);
            var b = char.ToUpperInvariant(token[0]);
            cmd.Parameters.AddWithValue("$a", a.ToString());
            cmd.Parameters.AddWithValue("$b", ((char)(a + 1)).ToString());
            cmd.Parameters.AddWithValue("$c", b.ToString());
            cmd.Parameters.AddWithValue("$e", ((char)(b + 1)).ToString());
        }
        var where = " WHERE d.DeletedAt IS NULL AND d.IsNoInvoice " + (slash ? "IN (0,1)" : "=0") + range;
        cmd.CommandText = !slash ? "SELECT d.Name FROM Debtors d" + where :
            "SELECT d.Name FROM Debtors d JOIN DebtAccounts a ON a.MainOfDebtorId=d.Id AND a.DeletedAt IS NULL" + where +
            " UNION ALL SELECT d.Name || ' ' || COALESCE(a.Name,'') FROM Debtors d JOIN DebtAccounts a ON a.DebtorId=d.Id AND a.DeletedAt IS NULL" + where;
        string? best = null;
        void Offer(string value)
        {
            value = value.Trim();
            if (value.Length > prefix.Length && value.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)
                && (best == null || value.Length < best.Length || value.Length == best.Length
                    && StringComparer.OrdinalIgnoreCase.Compare(value, best) < 0)) best = value;
        }
        if (slash) Offer(PumpYaqobi.Application.Services.PostingService.RetailWord);
        using var interrupt = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(conn.Handle));
        ct.ThrowIfCancellationRequested();
        using var reader = cmd.ExecuteReader();
        var scanned = 0;
        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (!reader.IsDBNull(0)) Offer(reader.GetString(0));
            // This hint is never committed until explicitly accepted.
            if (++scanned >= 1024 && best is not null) break;
        }
        return best;
    }

    public Debtor? FindDuplicate(bool noInvoice, string normalized)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        // Keep the original Persian normalization, including optional marks.
        foreach (var d in db.Debtors.AsNoTracking().Where(d => d.IsNoInvoice == noInvoice)
                     .OrderBy(d => d.Name).Select(d => new {d.Id,d.Name}).AsEnumerable())
            if (CompanyDataService.NormalizeName(d.Name) == normalized)
                return db.Debtors.AsNoTracking().FirstOrDefault(p => p.Id == d.Id);
        return null;
    }
}
