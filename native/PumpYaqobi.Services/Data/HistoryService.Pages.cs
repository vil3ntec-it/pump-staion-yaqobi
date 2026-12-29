using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

public sealed record HistorySlice(List<HistoryRow> Rows, string[] Months,
    LedgerCursor? First, LedgerCursor? Last, bool Previous, bool Next);

public sealed partial class HistoryService
{
    // A seek on the date index then a rowid range for that exact date. A single
    // ORDER BY DateKey DESC, Id ASC can sort millions of equal keys in SQLite.
    private static (string Table, string Visible)? Source(string key)
    {
        const string spaces = "char(9,10,11,12,13,32,133,160,5760,8192,8193,8194,8195,8196,8197,8198,8199,8200,8201,8202,8232,8233,8239,8287,12288)";
        const string live = "DeletedAt IS NULL";
        return key switch
        {
            "debt" => ("DebtRows", $"NOT ({HiddenDebt})"),
            "chakana" => ("RetailRows", $"NOT ({HiddenRetail})"),
            "safe" => ("SafeEntries", $"{live} AND (CAST(Amount AS NUMERIC)<>0 OR trim(Title,{spaces})<>'')"),
            "rasid" => ("DebtQuickReceipts", $"{live} AND (CAST(Amount AS NUMERIC)<>0 OR trim(Account,{spaces})<>'')"),
            "sarrafi" => ("ExchangeRows", $"{live} AND (CAST(Amount AS NUMERIC)<>0 OR CAST(Bardagi AS NUMERIC)<>0)"),
            "company" => ("CompanyRows", $"{live} AND (CAST(Poul AS NUMERIC)<>0 OR fb_has_purchase(Ton,Kg,Usd)) AND EXISTS (SELECT 1 FROM TilCompanies c WHERE c.Id=CompanyRows.CompanyId AND c.DeletedAt IS NULL)"),
            "amanat" => ("AmanatRows", $"{live} AND CAST(Liters AS NUMERIC)>0 AND EXISTS (SELECT 1 FROM AmanatAccounts a WHERE a.Id=AmanatRows.AccountId AND a.DeletedAt IS NULL)"),
            "waraq" => ("WaraqEntries", $"{live} AND EXISTS (SELECT 1 FROM WaraqShifts s WHERE s.WaraqId=WaraqEntries.Id AND s.DeletedAt IS NULL AND (EXISTS (SELECT 1 FROM WaraqPumps p WHERE p.ShiftId=s.Id AND p.DeletedAt IS NULL) OR EXISTS (SELECT 1 FROM WaraqTransactions t WHERE t.ShiftId=s.Id AND t.DeletedAt IS NULL AND trim(t.Name,{spaces})<>'')))"),
            "expense" => ("Expenses", live),
            "invoice" => ("Invoices", live),
            "storage" => ("FuelPurchases", live),
            "attend" => ("Attendance", live),
            "shift" => ("Reports", $"{live} AND (EXISTS (SELECT 1 FROM ShiftDataSet s WHERE s.Id=Reports.DayShiftId AND s.DeletedAt IS NULL) OR EXISTS (SELECT 1 FROM ShiftDataSet s WHERE s.Id=Reports.NightShiftId AND s.DeletedAt IS NULL))"),
            _ => null
        };
    }

    private static IQueryable<T> Slice<T>(IQueryable<T> source, long[]? ids) where T : EntityBase =>
        ids is null ? source : source.Where(r => ids.Contains(r.Id)).OrderBy(r => r.Id);

    private void PrepareVisibility(SqliteConnection connection, string kind)
    {
        if (kind != "company") return;
        // SQLite floating-point arithmetic can disagree at decimal rounding boundaries.
        var company = _company;
        connection.CreateFunction<decimal, decimal, decimal, bool>("fb_has_purchase",
            (ton, kg, usd) => company.TotalUsd(new CompanyRow { Ton = ton, Kg = kg, Usd = usd }) != 0m,
            isDeterministic: true);
    }

    // No formulas or titles are computed by the pager. Only choose the IDs,
    // then run the same projectors as FeedAsync within the same read snapshot.
    public async Task<HistorySlice?> TryPageAsync(string kind, int from = int.MinValue, int to = int.MaxValue,
        LedgerCursor? anchor = null, bool reverse = false, bool opening = true, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        if (Source(kind) is not { } src) return null;
        await using var db = _dbf.Create();
        await db.Database.OpenConnectionAsync(ct);
        var cn = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = cn.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        PrepareVisibility(cn, kind);
        return await ReadSliceAsync(db, snapshot, src, kind, from, to, anchor, reverse, opening, ct);
    }

    // The print adapter enumerates one consistent snapshot across page boundaries.
    public void ForEachHistoryPage(string kind, int from, int to, Action<List<HistoryRow>> output)
    {
        _perm.Require(Permission.ViewData);
        var src = Source(kind) ?? throw new ArgumentOutOfRangeException(nameof(kind));
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var cn = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = cn.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        PrepareVisibility(cn, kind);
        LedgerCursor? after = null;
        while (true)
        {
            var page = ReadSliceAsync(db, snapshot, src, kind, from, to, after, false, false, default)
                .GetAwaiter().GetResult()!;
            output(page.Rows);
            if (!page.Next) break;
            after = page.Last;
        }
    }

    private async Task<HistorySlice?> ReadSliceAsync(PumpDbContext db, SqliteTransaction snapshot,
        (string Table, string Visible) src, string kind, int from, int to, LedgerCursor? anchor,
        bool reverse, bool opening, CancellationToken ct)
    {
        using var cmd = snapshot.Connection!.CreateCommand();
        cmd.Transaction = snapshot;
        if (opening)
        {
            cmd.CommandText = $"SELECT 1 FROM {src.Table} LIMIT 1 OFFSET 2048";
            if (cmd.ExecuteScalar() is null)
            {
                if (kind != "waraq") return null;
                cmd.CommandText = "SELECT 1 FROM WaraqTransactions LIMIT 1 OFFSET 2048";
                if (cmd.ExecuteScalar() is null) return null;
            }
        }
        var months = new List<string>();
        cmd.Parameters.AddWithValue("$low", from);
        cmd.Parameters.AddWithValue("$high", to);
        if (opening)
        {
            cmd.CommandText = $"SELECT DateKey FROM {src.Table} WHERE DateKey BETWEEN 1 AND $high AND {src.Visible} ORDER BY DateKey DESC LIMIT 1";
            cmd.Parameters["$high"].Value = int.MaxValue;
            while (cmd.ExecuteScalar() is long date)
            {
                ct.ThrowIfCancellationRequested();
                months.Add($"{date / 10000:0000}/{date / 100 % 100:00}");
                cmd.Parameters["$high"].Value = date / 100 * 100 - 1;
            }
        }
        int size = kind == "waraq" ? 8 : 256;
        var keys = new List<LedgerCursor>(size + 1);
        long low = from, high = to;
        if (anchor is { } a)
        {
            if (reverse) low = Math.Max(low, a.DateKey);
            else high = Math.Min(high, a.DateKey);
        }
        // Keep the two SQL statements alive separately. Alternating CommandText on
        // one SQLite command discarded the prepared statement for every date.
        cmd.CommandText = $"SELECT DateKey FROM {src.Table} WHERE DateKey BETWEEN $low AND $high AND {src.Visible} ORDER BY DateKey {(reverse ? "ASC" : "DESC")} LIMIT 1";
        var min = cmd.Parameters["$low"];
        var max = cmd.Parameters["$high"];
        using var idsForDay = snapshot.Connection!.CreateCommand();
        idsForDay.Transaction = snapshot;
        var day = idsForDay.Parameters.Add("$date", SqliteType.Integer);
        var limit = idsForDay.Parameters.Add("$take", SqliteType.Integer);
        idsForDay.Parameters.AddWithValue("$id", anchor?.Id ?? 0);
        var direction = reverse ? "DESC" : "ASC";
        var order = kind == "amanat" ? $"AccountId {direction}, Id {direction}" : $"Id {direction}";
        var comparison = reverse ? "<" : ">";
        var continuation = kind == "amanat"
            ? $"AND (AccountId,Id) {comparison} (SELECT AccountId,Id FROM AmanatRows WHERE Id=$id)"
            : $"AND Id {comparison} $id";
        bool? continuing = null;
        while (low <= high && keys.Count <= size)
        {
            ct.ThrowIfCancellationRequested();
            min.Value = low;
            max.Value = high;
            if (cmd.ExecuteScalar() is not long date) break;
            var same = anchor?.DateKey == date;
            if (continuing != same)
            {
                // The anchor predicate must be removed once we move to a different day.
                continuing = same;
                var seek = same ? continuation : "";
                idsForDay.CommandText = $"SELECT Id FROM {src.Table} WHERE DateKey=$date {seek} AND {src.Visible} ORDER BY {order} LIMIT $take";
            }
            day.Value = date;
            limit.Value = size + 1 - keys.Count;
            using var reader = idsForDay.ExecuteReader();
            while (reader.Read()) keys.Add(new((int)date, reader.GetInt64(0)));
            if (reverse) low = date + 1;
            else high = date - 1;
        }
        bool more = keys.Count > size;
        if (more) keys.RemoveAt(size);
        if (reverse) keys.Reverse();
        var ids = keys.Select(k => k.Id).ToArray();
        var rows = kind == "waraq"
            ? WaraqPage(WaraqSummary.Read(snapshot, _waraq, ids, 0, ct))
            : await ProjectAsync(db, kind, ids, ct);
        // Both day and night belong on the same page, including in printed output.
        var valid = kind switch
        {
            "shift" => rows.Select(row => row.ShiftRef!.ReportId).Distinct().SequenceEqual(keys.Select(k => k.Id)),
            "waraq" => rows.Count >= keys.Count,
            "sarrafi" => rows.Count >= keys.Count && rows.Count <= 2 * keys.Count,
            _ => rows.Count == keys.Count
        };
        if (!valid) throw new InvalidDataException("History visibility mismatch");
        return new(rows, months.ToArray(), keys.Count > 0 ? keys[0] : null, keys.Count > 0 ? keys[^1] : null,
            reverse ? more : anchor.HasValue, reverse ? anchor.HasValue : more);
    }
}
