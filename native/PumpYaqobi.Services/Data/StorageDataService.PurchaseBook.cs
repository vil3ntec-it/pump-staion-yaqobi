using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

// All money and fuel quantities are accumulated as decimals, never SQLite REAL.
public readonly record struct PurchaseTail(int Count, decimal Liters, decimal Usd, decimal Afn)
{
    public PurchaseTail Remove(FuelPurchase p) =>
        new(Count - 1, Liters - p.Liters, Usd - p.TotalUsd, Afn - p.TotalAfn);

    public IEnumerable<FuelPurchase> WithHead(IEnumerable<FuelPurchase> head)
    {
        foreach (var purchase in head) yield return purchase;
        if (Count > 0)
            yield return new FuelPurchase { Liters = Liters, TotalUsd = Usd, TotalAfn = Afn };
    }
}

public sealed record PurchaseBook(List<FuelPurchase> Head, PurchaseTail Tail);

public sealed partial class StorageDataService
{
    public const int PurchaseWindow = 256;

    // PriceAt and LatestBuy select the last priced purchase on or before
    // a date. Before the first such day they use its first priced purchase.
    // Seek past the entire day including ties instead of reading all lots.
    public List<PumpYaqobi.Application.Services.BuyPrice> EffectiveBuyPrices(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        var result = new List<PumpYaqobi.Application.Services.BuyPrice>();
        using var cmd = connection.CreateCommand();
        cmd.Transaction = snapshot;
        var fuelParam = cmd.Parameters.Add("$fuel", SqliteType.Integer);
        var bound = cmd.Parameters.Add("$bound", SqliteType.Integer);
        foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
        {
            fuelParam.Value = (int)fuel;
            bound.Value = (long)int.MaxValue + 1;
            cmd.CommandText = """
                SELECT DateKey,Id,PerLiter FROM FuelPurchases
                WHERE DeletedAt IS NULL AND Fuel=$fuel AND DateKey<$bound AND CAST(PerLiter AS REAL)>0
                ORDER BY DateKey DESC, Id DESC LIMIT 1
                """;
            int? oldest = null;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                using var r = cmd.ExecuteReader();
                if (!r.Read()) break;
                oldest = r.GetInt32(0);
                result.Add(new(fuel, oldest.Value, r.GetInt64(1), r.GetDecimal(2)));
                bound.Value = oldest.Value;
            }
            if (oldest == null) continue;
            cmd.CommandText = """
                SELECT Id,PerLiter FROM FuelPurchases
                WHERE DeletedAt IS NULL AND Fuel=$fuel AND DateKey=$bound AND CAST(PerLiter AS REAL)>0
                ORDER BY Id LIMIT 1
                """;
            using var first = cmd.ExecuteReader();
            if (first.Read() && first.GetInt64(0) != result[^1].Id)
                result.Add(new(fuel, oldest.Value, first.GetInt64(0), first.GetDecimal(1)));
        }
        return result;
    }

    // The PDF must include the whole ledger, not just the visible cards.
    // Refuse a mixed-version document if an edit lands between render passes.
    public IReadOnlyCollection<FuelPurchase> ReportPurchases(FuelType fuel, int count, long revision) =>
        new PurchaseReportRows(count, () => ReadForPrint(fuel, count, revision));

    private sealed class PurchaseReportRows(int count, Func<IEnumerable<FuelPurchase>> read)
        : IReadOnlyCollection<FuelPurchase>
    {
        public int Count => count;
        public IEnumerator<FuelPurchase> GetEnumerator() => read().GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private IEnumerable<FuelPurchase> ReadForPrint(FuelType fuel, int count, long revision)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        var query = db.FuelPurchases.AsNoTracking().Where(p => p.Fuel == fuel)
            .OrderByDescending(p => p.DateKey).ThenByDescending(p => p.Id);
        var seen = 0;
        foreach (var p in query)
        {
            if (DataVersion.Purchases != revision) break;
            seen++;
            yield return p;
        }
        if (seen != count || DataVersion.Purchases != revision)
            throw new InvalidOperationException("خریدها تغییر کرده‌اند. مخزن را تازه کنید و دوباره چاپ بگیرید.");
    }

    private sealed record TailMemo(ReadSnapshot Read, FuelType Fuel, int Date, long Id, PurchaseTail Tail);
    private volatile TailMemo? _previousTail;

    public PurchaseBook ReadPurchaseBook(FuelType fuel, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        ct.ThrowIfCancellationRequested();
        var head = db.FuelPurchases.AsNoTracking().Where(p => p.Fuel == fuel)
            .OrderByDescending(p => p.DateKey).ThenByDescending(p => p.Id)
            .Take(PurchaseWindow).ToList();
        if (head.Count < PurchaseWindow) return new(head, default);
        var last = head[^1];
        // Only the immutable tail can be reused. Editing and printing still
        // receive new head entities from the current transaction every time.
        var read = new ReadSnapshot(snapshot);
        var prior = _previousTail;
        ct.ThrowIfCancellationRequested();
        if (prior != null && prior.Fuel == fuel && prior.Date == last.DateKey &&
            prior.Id == last.Id && prior.Read.Matches(read))
            return new(head, prior.Tail);
        using var cmd = connection.CreateCommand();
        cmd.Transaction = snapshot;
        cmd.CommandText = """
            SELECT Liters, TotalUsd, TotalAfn FROM FuelPurchases
            WHERE DeletedAt IS NULL AND Fuel = $fuel AND (DateKey, Id) < ($date, $id)
            ORDER BY DateKey DESC, Id DESC
            """;
        cmd.Parameters.AddWithValue("$fuel", (int)fuel);
        cmd.Parameters.AddWithValue("$date", last.DateKey);
        cmd.Parameters.AddWithValue("$id", last.Id);
        using var reader = cmd.ExecuteReader();
        int count = 0;
        decimal liters = 0, usd = 0, afn = 0;
        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            count++;
            liters += reader.GetDecimal(0);
            usd += reader.GetDecimal(1);
            afn += reader.GetDecimal(2);
        }
        ct.ThrowIfCancellationRequested();
        var tail = new PurchaseTail(count, liters, usd, afn);
        _previousTail = new(read, fuel, last.DateKey, last.Id, tail);
        return new(head, tail);
    }

    public List<FuelPurchase> OlderPurchases(FuelType fuel, int date, long id, int take)
    {
        _perm.Require(Permission.ViewData);
        if (take < 1 || take > PurchaseWindow) throw new ArgumentOutOfRangeException(nameof(take));
        using var db = _dbf.Create();
        // A tuple cursor can walk the entire day before finding the ID.
        // Seek on that exact day and then fill from earlier days in one read.
        return DatedPage.Read(db, db.FuelPurchases.Where(p => p.Fuel == fuel),
            (date, id), take, true, false, default).Rows;
    }
}
