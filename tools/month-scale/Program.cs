using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;

int n = int.Parse(args.FirstOrDefault() ?? "100000");
if (n is < 25000 or > 50000000 || n % 10000 != 0) throw new ArgumentOutOfRangeException(nameof(n));
var dir = Directory.CreateTempSubdirectory("fuelbase-dense-").FullName;
Console.WriteLine(dir);
var factory = new PumpDbFactory(Path.Combine(dir,"synthetic.db"));
factory.EnsureReady();
var session = new UserSession();
session.SignIn(UserRole.Admin, "Synthetic");
var permission = new PermissionService(session);
var trash = new TrashService(factory, permission, session);
await Seed(new RetailRow { Liters = 10.25m, PricePerLiter = 62m, Rasid = 500m });
await Seed(new Expense { Amount = 1.25m });
await Seed(new SafeEntry { Amount = 1.25m });
await Seed(new ExchangeRow { Amount = 75m, Rate = 75m });

if (args.Contains("--window")) DenseWindow.Measure(factory.DbPath);

async Task Seed<T>(T first) where T : EntityBase, ILedgerRow, new()
{
    var ledger = new LedgerService<T>(factory, permission, trash, "sample", _ => "");
    first.DateShamsi = "1404/11/30";
    await ledger.AddAsync(first);
    await using var db = factory.Create();
    var table = db.Model.FindEntityType(typeof(T))!.GetTableName()!;
    await db.Database.OpenConnectionAsync();
    using var cmd = db.Database.GetDbConnection().CreateCommand();
    cmd.CommandTimeout = 300;
    cmd.CommandText = $"PRAGMA table_info([{table}])";
    var cols = new List<string>();
    using (var rd = cmd.ExecuteReader())
        while (rd.Read()) if (rd.GetString(1) != "Id") cols.Add(rd.GetString(1));
    string Column(string col) => col switch
    {
        "SyncUid" => "'fixture-' || (v+$offset)",
        "MonthKey" => "'1404/12'",
        "DateKey" => "14041201",
        "DateShamsi" => "'1404/12/01'",
        _ => $"s.[{col}]"
    };
    var sw = Stopwatch.StartNew();
    cmd.CommandText = $"""
        WITH RECURSIVE seq(v) AS (VALUES(0) UNION ALL SELECT v+1 FROM seq WHERE v<9999)
        INSERT INTO [{table}] ({string.Join(",",cols.Select(c => $"[{c}]"))})
        SELECT {string.Join(",",cols.Select(Column))} FROM [{table}] s CROSS JOIN seq WHERE s.Id=$id
        """;
    var id = cmd.CreateParameter(); id.ParameterName = "$id"; id.Value = first.Id; cmd.Parameters.Add(id);
    var offset = cmd.CreateParameter(); offset.ParameterName = "$offset"; cmd.Parameters.Add(offset);
    for (int i = 0; i < n; i += 10000)
    {
        offset.Value = i;
        if (cmd.ExecuteNonQuery() != 10000) throw new Exception("Incomplete seed");
        if ((i + 10000) % 1000000 == 0) Console.WriteLine($"{table} {i+10000} {sw.Elapsed.TotalSeconds:F1}s");
    }
    cmd.Parameters.Clear();
    cmd.CommandText = $"SELECT COUNT(*),min(Id),max(Id) FROM [{table}] WHERE MonthKey='1404/12' AND DeletedAt IS NULL";
    using (var read = cmd.ExecuteReader())
        if (!read.Read() || read.GetInt64(0) != n || read.GetInt64(1) != first.Id+1 || read.GetInt64(2) != first.Id+n)
            throw new Exception("Missing rows");
    Console.WriteLine($"SEEDED {table} {n} rows {sw.Elapsed.TotalSeconds:F1}s");
    foreach (var q in new[] {
        $"SELECT DISTINCT MonthKey FROM [{table}] WHERE DeletedAt IS NULL AND MonthKey IS NOT NULL AND MonthKey<>'' ORDER BY MonthKey DESC",
        $"SELECT * FROM [{table}] WHERE DeletedAt IS NULL AND MonthKey='1404/12' ORDER BY DateKey,Id LIMIT 257" })
    {
        cmd.CommandText = "EXPLAIN QUERY PLAN " + q;
        using (var plan = cmd.ExecuteReader()) while (plan.Read()) Console.WriteLine(plan.GetString(3));
        cmd.CommandText = q;
        sw.Restart();
        using (var rows = cmd.ExecuteReader()) while (rows.Read()) { }
        Console.WriteLine($"SQL {sw.Elapsed.TotalMilliseconds:F2} ms");
    }
    foreach (var filter in new[] {"1404/12", "1404/", ""})
    {
        var times = new List<double>();
        for (var pass = 0; pass < 31; pass++)
        {
            sw.Restart();
            var page = await ledger.ReadPageAsync(filter);
            var firstMs = sw.Elapsed.TotalMilliseconds;
            if (pass > 0) times.Add(firstMs);
            if (!page.HasNext || page.HasPrevious || page.Items.Count != LedgerService<T>.PageSize ||
                page.Items[0].Id != (filter == "1404/12" ? first.Id + 1 : first.Id))
                throw new Exception("Incorrect first page");
        }
        times.Sort();
        Console.WriteLine($"FIRST {table} {filter} n=30 p50={times[14]:F2} p95={times[28]:F2} max={times[^1]:F2} ms");
        sw.Restart();
        var end = await ledger.ReadPageAsync(filter, null, true);
        var boundary = new LedgerCursor(end.Items[0].DateKey, end.Items[0].Id);
        var prev = await ledger.ReadPageAsync(filter, boundary, true);
        var pivot = prev.Items[^1];
        var next = await ledger.ReadPageAsync(filter, new(pivot.DateKey, pivot.Id));
        if (end.Items[^1].Id != first.Id + n || end.HasNext || pivot.Id + 1 != end.Items[0].Id ||
            !next.Items.Select(x => x.Id).SequenceEqual(end.Items.Select(x => x.Id))) throw new Exception("Cursor gap");
        Console.WriteLine($"BOUNDARIES {table} {filter} end/back/next={sw.Elapsed.TotalMilliseconds:F2} ms");
    }
    sw.Restart();
    var months = await ledger.MonthsAsync();
    if (!months.SequenceEqual(new[] { "1404/12", "1404/11" })) throw new Exception("Missing month");
    Console.WriteLine($"MONTHS {table} {sw.Elapsed.TotalMilliseconds:F2} ms");
    var small = await ledger.ReadPageAsync("1404/11");
    if (small.Paged || small.Items.Single().Id != first.Id) throw new Exception("Previous month");
    sw.Restart();
    decimal total = ledger.FoldSummary("1404/12", rows => rows.Sum(x => x switch {
        RetailRow r => r.Liters * r.PricePerLiter - r.Rasid,
        SafeEntry e => e.Amount,
        ExchangeRow r => r.Amount / r.Rate,
        Expense e => e.Amount,
        _ => throw new Exception()
    }), CancellationToken.None);
    var expected = n * (first is RetailRow ? 135.5m : first is ExchangeRow ? 1m : 1.25m);
    if (total != expected) throw new Exception($"Incorrect total {total} vs {expected}");
    Console.WriteLine($"TOTAL {table} {total} {sw.Elapsed.TotalSeconds:F2}s peakMiB={Process.GetCurrentProcess().PeakWorkingSet64/1048576}");
}
