using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

public sealed record DashboardRead(DashInput Charts, List<ParchaReport> Recent, decimal Petrol, decimal Diesel);

public sealed partial class StorageDataService
{
    // The dashboard needs day totals, the six latest visible lines per fuel and
    // tank balances. Keep the detailed reports in SQLite. No SQL floating sums.
    public DashboardRead ReadDashboard(int year, decimal threshold, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        db.Database.OpenConnection();
        var connection = (Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        var days = new Dictionary<(FuelType, string), ParchaReport>();
        var counts = new Dictionary<ParchaReport, int>();
        var recent = new List<ParchaReport>(12);
        var cache = new DailyIndex();
        var sales = cache.Read(snapshot, true, ct);

        decimal Tank(FuelType fuel)
        {
            decimal sold = 0;
            var latest = new List<(int Key, ParchaReport Report)>(7);
            var reports = db.Reports.AsNoTracking().Where(r => r.Fuel == fuel);
            if (sales != null)
            {
                var candidates = new List<(int Key, long Id)>();
                foreach (var row in Check(sales))
                {
                    if (row.Fuel != fuel) continue;
                    sold += row.Sale;
                    if (string.IsNullOrEmpty(row.Date) || row.Terms == 0) continue;
                    int dateKey = Shamsi.Key(row.Date);
                    if (!days.TryGetValue((fuel, row.Date), out var day))
                    {
                        days[(fuel, row.Date)] = day = new ParchaReport
                            { DateShamsi = row.Date, DateKey = dateKey, Fuel = fuel, DayShift = new() };
                        counts[day] = 0;
                    }
                    Add(day, row.Sale, row.Money, row.Profit, row.Terms);
                    if (row.Visible != null)
                        foreach (var id in row.Visible) candidates.Add((dateKey, id));
                }
                var ids = candidates.OrderByDescending(x => x.Key).ThenBy(x => x.Id)
                    .Take(6).Select(x => x.Id).ToArray();
                reports = reports.Where(r => ids.Contains(r.Id)).OrderBy(r => r.Id);
            }
            var records = reports
                .Select(r => new
                {
                    r.DateShamsi,
                    DS = (decimal?)r.DayShift!.Sale, DM = (decimal?)r.DayShift!.Money, DP = (decimal?)r.DayShift!.Profit,
                    NS = (decimal?)r.NightShift!.Sale, NM = (decimal?)r.NightShift!.Money, NP = (decimal?)r.NightShift!.Profit
                });
            string? previousDate = null;
            int key = 0;
            foreach (var r in records)
            {
                ct.ThrowIfCancellationRequested();
                if (sales == null)
                {
                    sold += r.DS ?? 0m;
                    sold += r.NS ?? 0m;
                }
                if (string.IsNullOrEmpty(r.DateShamsi) || (r.DS == null && r.NS == null)) continue;
                if (r.DateShamsi != previousDate)
                {
                    previousDate = r.DateShamsi;
                    key = Shamsi.Key(previousDate);
                }
                if (sales == null)
                {
                    var index = (fuel, r.DateShamsi);
                    if (!days.TryGetValue(index, out var day))
                    {
                        days[index] = day = new ParchaReport { DateShamsi = r.DateShamsi, DateKey = key, Fuel = fuel, DayShift = new() };
                        counts[day] = 0;
                    }
                    if (r.DS.HasValue) Add(day, r.DS.Value, r.DM ?? 0m, r.DP ?? 0m);
                    if (r.NS.HasValue) Add(day, r.NS.Value, r.NM ?? 0m, r.NP ?? 0m);
                }
                if (latest.Count == 6 && key <= latest[^1].Key) continue;
                if ((r.DS ?? 0m) == 0m && (r.NS ?? 0m) == 0m && (r.DM ?? 0m) == 0m && (r.NM ?? 0m) == 0m) continue;
                int pos = latest.FindIndex(pair => pair.Key < key);
                latest.Insert(pos < 0 ? latest.Count : pos, (key, new ParchaReport
                {
                    DateShamsi = r.DateShamsi, Fuel = fuel,
                    DayShift = r.DS.HasValue ? new ShiftData { Sale = r.DS.Value, Money = r.DM ?? 0m } : null,
                    NightShift = r.NS.HasValue ? new ShiftData { Sale = r.NS.Value, Money = r.NM ?? 0m } : null
                }));
                if (latest.Count > 6) latest.RemoveAt(6);
            }
            recent.AddRange(latest.Select(x => x.Report));
            var purchases = db.FuelPurchases.AsNoTracking().Where(x => x.Fuel == fuel)
                .OrderByDescending(x => x.DateKey).ThenByDescending(x => x.Id)
                .Select(p => new FuelPurchase { Liters = p.Liters, TotalUsd = p.TotalUsd, TotalAfn = p.TotalAfn });
            var dips = Adjustments(db.TankDips, fuel)
                .OrderByDescending(x => x.DateKey).Select(d => new TankDip { BookAdjust = d.BookAdjust });
            return _calc.Tank(Check(purchases), sold, threshold, Check(dips)).Current;
        }

        IEnumerable<T> Check<T>(IEnumerable<T> rows)
        {
            foreach (var row in rows) { ct.ThrowIfCancellationRequested(); yield return row; }
        }

        void Add(ParchaReport report, decimal liters, decimal money, decimal profit, int terms = 1)
        {
            var shift = report.DayShift!;
            shift.Sale += liters;
            shift.Money += money;
            shift.Profit += profit;
            counts[report] += terms;
        }

        decimal petrol = Tank(FuelType.Petrol), diesel = Tank(FuelType.Diesel);
        var expenses = new Dictionary<string, Expense>();
        var years = Enumerable.Range(year - 6, 7).Select(y => y + "/").ToHashSet();
        var query = cache.Read(snapshot, false, ct)?.Select(e =>
            new Expense { MonthKey = e.Month, DateShamsi = e.Date, Amount = e.Money })
            ?? db.Expenses.AsNoTracking().Select(e =>
                new Expense { MonthKey = e.MonthKey, DateShamsi = e.DateShamsi, Amount = e.Amount });
        foreach (var e in Check(query))
        {
            if (e.MonthKey is not { Length: >= 5 } || !years.Contains(e.MonthKey[..5])) continue;
            var date = e.DateShamsi ?? "";
            if (!expenses.TryGetValue(date, out var total)) expenses[date] = total = new Expense { DateShamsi = date };
            total.Amount += e.Amount;
        }
        var safe = new Dictionary<(string, SafeEntryKind, Currency), SafeEntry>();
        foreach (var e in Check(db.SafeEntries.AsNoTracking().Select(e => new { e.DateShamsi, e.Amount, e.Kind, e.Currency })))
        {
            var index = (e.DateShamsi ?? "", e.Kind, e.Currency);
            if (!safe.TryGetValue(index, out var total))
                safe[index] = total = new SafeEntry { DateShamsi = e.DateShamsi, Kind = e.Kind, Currency = e.Currency };
            total.Amount += e.Amount;
        }
        cache.Publish(snapshot, ct);
        return new(new DashInput
        {
            Reports = days.Values.ToArray(), ShiftCounts = counts,
            Expenses = expenses.Values.ToArray(), SafeEntries = safe.Values.ToArray()
        }, recent, petrol, diesel);
    }
}
