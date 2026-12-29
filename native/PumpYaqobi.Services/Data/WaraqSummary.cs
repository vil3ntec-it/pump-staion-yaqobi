using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

public sealed record WaraqCardData(WaraqEntry Header, WaraqShiftTotals Day, WaraqShiftTotals Night);

public sealed partial class WaraqDataService
{
    // Only headers and shift summaries leave this method. Edit, print and
    // posting still read the original sheet, with its concurrency metadata.
    public List<WaraqCardData> ReadCards(string month, WaraqService calc, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var cn = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = cn.BeginTransaction(deferred: true);
        var lo = Shamsi.Key(month + "/01");
        var rows = WaraqSummary.Read(snapshot, calc, null, lo, ct);
        var cards = new List<WaraqCardData>(rows.Count);
        foreach (var row in rows)
        {
            WaraqShiftTotals Get(ShiftKind kind) =>
                row.Shifts.FirstOrDefault(s => s.Shift.Kind == kind)?.Totals ?? default;
            cards.Add(new(row.Entry, Get(ShiftKind.Day), Get(ShiftKind.Night)));
        }
        return cards;
    }
}

internal sealed class WaraqSummary(WaraqEntry entry)
{
    internal WaraqEntry Entry { get; } = entry;
    internal List<ShiftSummary> Shifts { get; } = new();

    internal sealed class ShiftSummary(WaraqShift shift)
    {
        internal WaraqShift Shift { get; } = shift;
        internal WaraqShiftTotals Totals;
        internal int DebtCount, ExpenseCount;
        internal bool Named;
    }

    // A read-only snapshot. Resolve live parents first. Use indexed child
    // reads for just those parents, without expanding pump x transaction joins.
    internal static List<WaraqSummary> Read(SqliteTransaction snapshot, WaraqService calc,
        long[]? ids, int monthStart, CancellationToken ct)
    {
        var pages = new List<WaraqSummary>();
        if (ids is { Length: 0 }) return pages;
        using var cmd = snapshot.Connection!.CreateCommand();
        cmd.Transaction = snapshot;
        cmd.CommandText = """
            SELECT Id, DateKey, DateShamsi, Station, ActiveShift FROM WaraqEntries
            WHERE DeletedAt IS NULL AND
            """ + (ids is null ? " DateKey BETWEEN $lo AND $hi ORDER BY DateKey DESC"
                                : " Id IN (SELECT value FROM json_each($entries)) ORDER BY Id");
        if (ids is null)
        {
            cmd.Parameters.AddWithValue("$lo", monthStart);
            cmd.Parameters.AddWithValue("$hi", monthStart + 99);
        }
        else cmd.Parameters.AddWithValue("$entries", System.Text.Json.JsonSerializer.Serialize(ids));
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                ct.ThrowIfCancellationRequested();
                pages.Add(new(new WaraqEntry
                {
                    Id = r.GetInt64(0), DateKey = r.GetInt32(1),
                    DateShamsi = r.IsDBNull(2) ? null : r.GetString(2),
                    Station = r.IsDBNull(3) ? null : r.GetString(3), ActiveShift = (ShiftKind)r.GetInt32(4)
                }));
            }
        if (pages.Count == 0) return pages;
        var owners = pages.ToDictionary(p => p.Entry.Id);
        cmd.Parameters.Clear();
        cmd.Parameters.AddWithValue("$owners", System.Text.Json.JsonSerializer.Serialize(owners.Keys));
        cmd.CommandText = """
            SELECT Id,WaraqId,Kind,WorkerName,FabricDebt,PricePerLiter,PricePerLiterDiesel FROM WaraqShifts
            WHERE WaraqId IN (SELECT value FROM json_each($owners)) AND DeletedAt IS NULL ORDER BY Id
            """;
        var shifts = new Dictionary<long, ShiftSummary>();
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                var sd = new WaraqShift
                {
                    Id = r.GetInt64(0), WaraqId = r.GetInt64(1), Kind = (ShiftKind)r.GetInt32(2),
                    WorkerName = r.IsDBNull(3) ? null : r.GetString(3), FabricDebt = r.GetDecimal(4),
                    PricePerLiter = r.GetDecimal(5), PricePerLiterDiesel = r.GetDecimal(6)
                };
                var owner = owners[sd.WaraqId];
                var summary = new ShiftSummary(sd);
                shifts.Add(sd.Id, summary);
                owner.Shifts.Add(summary);
                owner.Entry.Shifts.Add(sd);
            }
        if (shifts.Count == 0) return pages;
        cmd.Parameters.Clear();
        cmd.Parameters.AddWithValue("$shifts", System.Text.Json.JsonSerializer.Serialize(shifts.Keys));
        cmd.CommandText = """
            SELECT ShiftId,Fuel,Worker,Start,End,TestLiters,PricePerLiter,Debt FROM WaraqPumps
            WHERE ShiftId IN (SELECT value FROM json_each($shifts)) AND DeletedAt IS NULL ORDER BY ShiftId,Id
            """;
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                ct.ThrowIfCancellationRequested();
                shifts[r.GetInt64(0)].Shift.Pumps.Add(new WaraqPump
                {
                    Fuel = (FuelType)r.GetInt32(1), Worker = r.IsDBNull(2) ? null : r.GetString(2),
                    Start = r.GetDecimal(3), End = r.GetDecimal(4), TestLiters = r.GetDecimal(5),
                    PricePerLiter = r.GetDecimal(6), Debt = r.GetDecimal(7)
                });
            }
        foreach (var s in shifts.Values) s.Totals = calc.ShiftTotals(s.Shift);
        cmd.CommandText = """
            SELECT ShiftId,Type,Name,Liters,Fuel,Amount,AmountAuto FROM WaraqTransactions
            WHERE ShiftId IN (SELECT value FROM json_each($shifts)) AND DeletedAt IS NULL
            ORDER BY ShiftId,Id
            """;
        // TxnAmount handles legacy null flags, exactly as in NormalizeTxns.
        // Accumulate each decimal in row order, including FabricDebt once.
        var txn = new WaraqTransaction();
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                ct.ThrowIfCancellationRequested();
                var s = shifts[r.GetInt64(0)];
                txn.Type = (WaraqTxnType)r.GetInt32(1);
                txn.Name = r.IsDBNull(2) ? null : r.GetString(2);
                txn.Liters = r.GetDecimal(3);
                txn.Fuel = (FuelType)r.GetInt32(4);
                txn.Amount = r.GetDecimal(5);
                txn.AmountAuto = r.IsDBNull(6) ? null : r.GetBoolean(6);
                var named = !string.IsNullOrWhiteSpace(txn.Name);
                s.Named |= named;
                var amount = calc.TxnAmount(s.Shift, txn);
                if (WaraqService.IsDebtRow(txn))
                {
                    s.DebtCount++;
                    s.Totals = s.Totals with { Debt = s.Totals.Debt + amount };
                }
                else
                {
                    if (named || amount != 0m) s.ExpenseCount++;
                    s.Totals = s.Totals with { Expenses = s.Totals.Expenses + amount };
                }
            }
        return pages;
    }
}
