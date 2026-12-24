using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using System.Diagnostics;
using System.Text.Json;
using System.Collections.Concurrent;

if (args.Length == 0 || args[0] is not ("schema" or "edits" or "queue" or "restore" or "large" or "operators" or "purchases" or "debts" or "lookup" or "soak"))
    throw new ArgumentException("Choose a benchmark from README.md");
var count = args.Length > 1 ? int.Parse(args[1]) : args[0] == "soak" ? 1 : args[0] == "large" ? 1 : 10000;
if (count < 1 || args[0] == "lookup" && count % 1000 != 0) throw new ArgumentOutOfRangeException(nameof(count));
var dir = Directory.CreateTempSubdirectory("pump-qa-").FullName;
var sw = Stopwatch.StartNew();
var process = Process.GetCurrentProcess();
void Log(object result)
{
    process.Refresh();
    var line = JsonSerializer.Serialize(new
    {
        result,
        seconds = sw.Elapsed.TotalSeconds,
        cpuSeconds = process.TotalProcessorTime.TotalSeconds,
        rss = process.WorkingSet64,
        peak = process.PeakWorkingSet64,
        bytes = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length)
    });
    Console.WriteLine(line);
    File.AppendAllText(Path.Combine(dir, "result.ndjson"), line + Environment.NewLine);
}
void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
object Stats(IEnumerable<double> values)
{
    var a = values.Order().ToArray();
    double At(double p) => Math.Round(a[(int)Math.Ceiling(p * a.Length) - 1], 3);
    return new { n = a.Length, avg = Math.Round(a.Average(), 3), p50 = At(.50), p95 = At(.95), p99 = At(.99) };
}
PumpDbFactory Fresh(string file)
{
    var factory = new PumpDbFactory(Path.Combine(dir, file + ".db"));
    factory.EnsureReady();
    return factory;
}
var src = Fresh("station");
var session = new UserSession();
session.SignIn(UserRole.Admin, "audit");
var perm = new PermissionService(session);
Log(new { dir, mode = args[0], count, factoryMs = sw.ElapsedMilliseconds });
if (args[0] == "schema")
{
    using var db = src.Create();
    db.Database.OpenConnection();
    using var cmd = db.Database.GetDbConnection().CreateCommand();
    cmd.CommandText = "SELECT sql FROM sqlite_master WHERE tbl_name IN ('RetailRows','Debtors','DebtAccounts','DebtRows','FuelPurchases','SyncOps') AND sql IS NOT NULL ORDER BY type DESC";
    using var rd = cmd.ExecuteReader();
    var ddl = new List<string>(); while (rd.Read()) ddl.Add(rd.GetString(0));
    File.WriteAllText(Path.Combine(dir, "schema.json"), JsonSerializer.Serialize(ddl));
    return;
}
RetailRow Sale(int i) => new()
{
    Name = "counter" + i,
    DateShamsi = "1405/01/01",
    DateKey = 14050101,
    MonthKey = "1405/01",
    Fuel = (i % 2 == 0 ? FuelType.Petrol : FuelType.Diesel),
    Liters = 10.125m,
    PricePerLiter = 60m,
    Rasid = 0m,
    ByMoney = false
};
var trash = new TrashService(src, perm, session);
var ledger = new LedgerService<RetailRow>(src, perm, trash, "chakana", x => x.Name ?? "", Permission.ManagerOnly);
if (args[0] == "edits")
{
    var sale = await ledger.AddAsync(Sale(1));
    var source = new SyncStore(src);
    var replica = Fresh("replica");
    var peer = new SyncStore(replica);
    long cursor = 0;
    string[] Send(int countExpected)
    {
        var batch = source.Take();
        Check(batch.Count == countExpected, "unexpected outbox size");
        var page = batch.Select(o => new IncomingOp(o.OpId, o.TableName, o.RowUid, o.OpType,
            JsonSerializer.Deserialize<JsonElement>(o.FieldsJson), ++cursor)).ToList();
        foreach (var op in page) Check(op.RowUid == sale.SyncUid, "other record sent");
        var result = peer.ApplyIncoming(page);
        Check(result.Applied == countExpected && result.Failed == 0, "apply");
        source.MarkResults(batch.ToDictionary(x => x.OpId, x => "applied"));
        return page.SelectMany(o => o.Fields.EnumerateObject().Select(p => p.Name)).ToArray();
    }
    Send(1);
    async Task<RetailRow> Load(PumpDbFactory f)
    {
        await using var db = f.Create();
        return await db.RetailRows.AsNoTracking().SingleAsync();
    }
    var a = await Load(src);
    var b = await Load(src);
    a.Name = "owner revised";
    b.Rasid = 100.25m;
    await Task.WhenAll(Task.Run(() => ledger.UpdateAsync(a)), Task.Run(() => ledger.UpdateAsync(b)));
    var fields = Send(2);
    Check(fields.Contains("Name") && fields.Contains("Rasid") && !fields.Contains("Liters")
        && !fields.Contains("PricePerLiter"), "unexpected update payload");
    foreach (var f in new[] { src, replica })
    {
        var row = await Load(f);
        Check(row.Name == a.Name && row.Rasid == 100.25m && row.Liters == 10.125m, "stale overwrite");
    }
    var other = Fresh("other");
    var otherLedger = new LedgerService<RetailRow>(other, perm, new TrashService(other, perm, session),
        "chakana", x => x.Name ?? "", Permission.ManagerOnly);
    await otherLedger.AddAsync(Sale(2));
    var denied = false;
    try { await otherLedger.UpdateAsync(a); } catch (InvalidOperationException) { denied = true; }
    Check(denied && (await Load(other)).Name == "counter2", "wrong ledger");
    Check(source.Pending() == 0 && peer.Pending() == 0, "queue echo");
    Log(new { fields, denied, received = cursor, remaining = 10.125m * 60m - 100.25m });
}
if (args[0] == "queue")
{
    var store = new SyncStore(src);
    var dst = Fresh("receiver");
    var peer = new SyncStore(dst);
    var before = store.Pending(); Check(before == 0, "unexpected existing data");
    var times = new List<double>();
    for (int i = 0; i < count; i += 200)
    {
        var ticks = Stopwatch.GetTimestamp();
        using var db = src.Create();
        db.RetailRows.AddRange(Enumerable.Range(i, Math.Min(200, count - i)).Select(Sale));
        db.SaveChanges();
        times.Add(Stopwatch.GetElapsedTime(ticks).TotalMilliseconds);
        if ((i + 200) % 25000 == 0) Log(new { seeded = i + 200 });
    }
    store = new SyncStore(new PumpDbFactory(src.DbPath));
    Log(new { pending = store.Pending(), batchWriteMs = Stats(times) });
    Check(store.Pending() == count, "queue size");
    long seq = 0;
    var timer = Stopwatch.StartNew();
    int duplicates = 0;
    var readMs = new List<double>();
    var ackMs = new List<double>();
    var incomingMs = new List<double>();
    times.Clear();
    while (true)
    {
        var tick = Stopwatch.GetTimestamp();
        var batch = store.Take();
        if (batch.Count == 0) break;
        readMs.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
        var ops = batch.Select(o => new IncomingOp(o.OpId, o.TableName, o.RowUid, o.OpType,
            JsonSerializer.Deserialize<JsonElement>(o.FieldsJson), ++seq)).ToList();
        var incomingTick = Stopwatch.GetTimestamp();
        var report = peer.ApplyIncoming(ops);
        incomingMs.Add(Stopwatch.GetElapsedTime(incomingTick).TotalMilliseconds);
        Check(report.Applied == ops.Count && report.Failed == 0, "failed apply " + report.LastWhy);
        if (times.Count % 100 == 0)
        {
            store = new SyncStore(new PumpDbFactory(src.DbPath));
            Check(store.Take().Select(o => o.OpId).SequenceEqual(batch.Select(o => o.OpId)), "unstable retry");
            var again = peer.ApplyIncoming(ops);
            Check(again.Failed == 0, "failed duplicate"); duplicates += batch.Count;
        }
        var results = batch.ToDictionary(x => x.OpId, x => "applied");
        var ackTick = Stopwatch.GetTimestamp();
        store.MarkResults(results);
        ackMs.Add(Stopwatch.GetElapsedTime(ackTick).TotalMilliseconds);
        times.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
        if (times.Count % 100 == 0) Log(new { seq, batches = times.Count });
    }
    timer.Stop();
    using var received = dst.Create();
    decimal liters = 0m, money = 0m;
    foreach (var e in received.RetailRows.AsNoTracking().Select(x => new { x.Liters, x.PricePerLiter }).AsEnumerable())
    {
        liters += e.Liters; money += e.Liters * e.PricePerLiter;
    }
    var unique = received.RetailRows.Select(r => r.SyncUid).Distinct().Count();
    Check(store.Pending() == 0 && seq == count && unique == count && liters == count * 10.125m && money == liters * 60m, "reconciliation");
    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = src.DbPath }.ToString()); connection.Open();
    using var cmp = connection.CreateCommand();
    cmp.CommandText = "ATTACH DATABASE $file AS peer"; cmp.Parameters.AddWithValue("$file", dst.DbPath); cmp.ExecuteNonQuery();
    connection.CreateFunction<string, string, bool>("same_decimal", (a, b) =>
        decimal.Parse(a, System.Globalization.CultureInfo.InvariantCulture) == decimal.Parse(b, System.Globalization.CultureInfo.InvariantCulture));
    cmp.CommandText = "SELECT COUNT(*) FROM RetailRows s LEFT JOIN peer.RetailRows r ON r.SyncUid=s.SyncUid WHERE r.Id IS NULL OR s.Name<>r.Name OR s.DateKey<>r.DateKey OR s.Fuel<>r.Fuel OR NOT same_decimal(s.Liters,r.Liters) OR NOT same_decimal(s.PricePerLiter,r.PricePerLiter)";
    Check(Convert.ToInt64(cmp.ExecuteScalar()) == 0, "row mismatch");
    Log(new { done = seq, unique, duplicates, liters, money, batchApplyMs = Stats(times),
        readMs = Stats(readMs), incomingMs = Stats(incomingMs), ackMs = Stats(ackMs), syncSec = timer.Elapsed.TotalSeconds });
}
if (args[0] == "restore")
{
    var backup = new BackupService(src, perm);
    var file = Path.Combine(dir, "copy.db");
    using (var db = src.Create())
    {
        for (int i = 0; i < count; i += 250)
        {
            db.RetailRows.AddRange(Enumerable.Range(i, Math.Min(250, count - i)).Select(Sale)); db.SaveChanges(); db.ChangeTracker.Clear();
        }
        db.SafeEntries.Add(new SafeEntry { Title = "cash", Amount = 5000.75m, Kind = SafeEntryKind.Mandagi, Currency = Currency.Afn });
        db.SafeEntries.Add(new SafeEntry { Title = "payment", Amount = 1200.25m, Kind = SafeEntryKind.Bardagi, Currency = Currency.Afn });
        db.SaveChanges();
    }
    var timer = Stopwatch.StartNew();
    backup.WriteSnapshot(file);
    var copyMs = timer.ElapsedMilliseconds;
    Check(BackupService.Inspect(file) >= 0, "invalid snapshot");
    using (var db = src.Create()) { db.RetailRows.Add(Sale(count)); db.SafeEntries.Add(new SafeEntry { Title = "after", Amount = 999m }); db.SaveChanges(); }
    timer.Restart(); var restored = backup.Restore(file);
    Check(restored.Ok, "restore " + restored.Message);
    var restoreMs = timer.ElapsedMilliseconds;
    using var check = src.Create();
    var balance = new SafeService().Summarize(check.SafeEntries.AsNoTracking()).Net.Afn;
    decimal liters = 0m;
    foreach (var l in check.RetailRows.AsNoTracking().Select(r => r.Liters)) liters += l;
    Check(balance == 3800.50m && check.RetailRows.Count() == count && liters == 10.125m * count, "snapshot balance");
    var broken = Path.Combine(dir, "broken.db");
    File.WriteAllBytes(broken, new byte[8192]);
    Check(BackupService.Inspect(broken) < 0, "bad file accepted");
    Log(new { copyMs, restoreMs, balance, liters, rows = count, backupBytes = new FileInfo(file).Length, brokenRejected = true });
}
var settings = new SettingsService(src, perm);
void VerifyLargeSnapshot(int seed, int written)
{
    Check(new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace > 2 * new FileInfo(src.DbPath).Length + 8L * 1024 * 1024 * 1024, "restore reserve");
    var file = Path.Combine(dir, "large-copy.pumpbak");
    var dst = Fresh("large-restored");
    var timer = Stopwatch.StartNew();
    new BackupService(src, perm).WriteSnapshot(file);
    var snapshotMs = timer.ElapsedMilliseconds;
    Log(new { snapshotMs, snapshotBytes = new FileInfo(file).Length });
    timer.Restart();
    var result = new BackupService(dst, perm).Restore(file);
    Check(result.Ok, "large restore");
    var restoreMs = timer.ElapsedMilliseconds;
    Log(new { restoreMs });
    using var restored = dst.Create();
    restored.Database.OpenConnection();
    using var audit = restored.Database.GetDbConnection().CreateCommand();
    audit.CommandText = """
        SELECT COUNT(*),
               COUNT(CASE WHEN Name LIKE 'station%' AND Liters='10.0' AND PricePerLiter='60.0' THEN 1 END),
               COUNT(CASE WHEN Name LIKE 'counter%' AND Liters='10.125' AND PricePerLiter='60.0' THEN 1 END)
        FROM RetailRows WHERE DeletedAt IS NULL
        """;
    using (var reader = audit.ExecuteReader())
    {
        Check(reader.Read() && reader.GetInt64(0) == seed + written && reader.GetInt64(1) == seed
              && reader.GetInt64(2) == written, "restored sale values");
    }
    Check(new SyncStore(dst).Pending() == written, "restored pending count");
    decimal liters = seed * 10m + written * 10.125m;
    Log(new { restored = seed + written, liters, gross = liters * 60m, pending = written });
}
if (args[0] == "large")
{
    // Seed synthetic history without generating an artificial sync backlog.
    // Each measured insert below still goes through the normal ledger and outbox.
    using var db = src.Create();
    db.Database.OpenConnection();
    var connection = db.Database.GetDbConnection();
    using var size = connection.CreateCommand();
    size.CommandText = "SELECT page_count*page_size FROM pragma_page_count(),pragma_page_size()";
    long Bytes() => Convert.ToInt64(size.ExecuteScalar());
    db.Database.ExecuteSqlRaw("CREATE TEMP TABLE numbers(n INTEGER PRIMARY KEY); WITH RECURSIVE i(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM i WHERE n<10000) INSERT INTO numbers SELECT n FROM i");
    using var insert = connection.CreateCommand();
    insert.CommandText = """
        INSERT INTO RetailRows(DateShamsi,DateKey,MonthKey,Name,Fuel,Liters,PricePerLiter,Rasid,ByMoney,Bardagi,CreatedAt,UpdatedAt,SyncUid)
        SELECT $date,$key,$month,'station'||(i%100000),i%2,'10.0','60.0','0.0',0,'600.0',
               '2020-01-01 00:00:00','2020-01-01 00:00:00',printf('h%031d',i)
        FROM (SELECT n+$base AS i FROM numbers)
        """;
    var calendar = new System.Globalization.PersianCalendar();
    var day = new DateTime(1390, 1, 1, calendar);
    var slots = new[] { "$date", "$key", "$month", "$base" }.Select(name =>
    {
        var p = insert.CreateParameter(); p.ParameterName = name; insert.Parameters.Add(p); return p;
    }).ToArray();
    Check(count >= 1 && count <= 10, "Pass a target of 1 to 10 decimal GB for this test");
    int seed = 0, written = 0;
    foreach (var gb in new[] { 0, 1, count }.Distinct())
    {
        while (Bytes() < gb * 1_000_000_000L)
        {
            if (seed % 1000000 == 0)
            {
                Check(new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace > 8L * 1024 * 1024 * 1024, "disk reserve");
                Log(new { seed });
            }
            var y = calendar.GetYear(day); var m = calendar.GetMonth(day); var d = calendar.GetDayOfMonth(day);
            slots[0].Value = $"{y}/{m:00}/{d:00}"; slots[1].Value = y * 10000 + m * 100 + d;
            slots[2].Value = $"{y}/{m:00}"; slots[3].Value = seed;
            Check(insert.ExecuteNonQuery() == 10000, "bulk insert count");
            seed += 10000; day = day.AddDays(1);
        }
        var times = new List<double>(); var read = new List<double>();
        for (int i = 0; i < 100; i++)
        {
            var begin = Stopwatch.GetTimestamp();
            var sale = await ledger.AddAsync(Sale(++written));
            times.Add(Stopwatch.GetElapsedTime(begin).TotalMilliseconds);
            Check(sale.Id > 0 && sale.Liters == 10.125m, "large write");
            begin = Stopwatch.GetTimestamp();
            var page = await db.RetailRows.AsNoTracking().OrderByDescending(r => r.DateKey).ThenByDescending(r => r.Id).Take(50).ToListAsync();
            read.Add(Stopwatch.GetElapsedTime(begin).TotalMilliseconds);
            Check(page.Count == Math.Min(50, seed + written), "large read");
        }
        Check(new SyncStore(src).Pending() == written, "outbox");
        Log(new { gb, seed, written, dbBytes = Bytes(), writeMs = Stats(times), maxWrite = times.Max(), pageMs = Stats(read), maxRead = read.Max() });
    }
    Check(db.RetailRows.Count() == seed + written, "lost history");
    Check(db.RetailRows.Where(x => x.Name != null && x.Name.StartsWith("counter")).Select(x => x.Name).Distinct().Count() == written, "lost sale");
    Log(new { confirmed = written, seed });
    if (args.Contains("--backup")) VerifyLargeSnapshot(seed, written);
}
if (args[0] == "operators")
{
    var steps = new[] { 1, 10, 50, 100, 500 };
    ThreadPool.GetMinThreads(out var current, out var ports);
    ThreadPool.SetMinThreads(Math.Max(current, 52), ports);
    var ids = 0; var errors = 0;
    foreach (var rate in steps)
    {
        var timer = Stopwatch.StartNew();
        var rows = rate * (rate == 500 ? 2 : Math.Clamp(count, 1, 60));
        var samples = new ConcurrentBag<double>(); var lag = new ConcurrentBag<double>(); var reads = new ConcurrentBag<double>();
        int next = -1;
        var readers = Task.Run(async () =>
        {
            while (Volatile.Read(ref next) < rows - 1)
            {
                var t = Stopwatch.GetTimestamp();
                using var db = src.Create();
                var history = await db.RetailRows.AsNoTracking().OrderByDescending(r => r.DateKey).ThenByDescending(r => r.Id).Take(50).ToListAsync();
                reads.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds); await Task.Delay(100);
            }
        });
        var workers = Enumerable.Range(0, 50).Select(_ => Task.Run(async () =>
        {
            while (true)
            {
                var i = Interlocked.Increment(ref next);
                if (i >= rows) break;
                double due = i * 1000.0 / rate;
                var wait = due - timer.Elapsed.TotalMilliseconds; if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait));
                var tick = Stopwatch.GetTimestamp();
                try
                {
                    await ledger.AddAsync(Sale(Interlocked.Increment(ref ids)));
                    samples.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
                    lag.Add(timer.Elapsed.TotalMilliseconds - due);
                }
                catch (Exception e) { Interlocked.Increment(ref errors); Console.Error.WriteLine(e.GetType().Name); }
            }
        })).ToArray();
        await Task.WhenAll(workers); var elapsed = timer.Elapsed.TotalSeconds; await readers;
        Log(new
        {
            rate,
            offered = rows,
            completed = samples.Count,
            errors,
            tps = samples.Count / Math.Max(elapsed, rows / (double)rate),
            writeMs = Stats(samples),
            fromDueMs = Stats(lag),
            firstPage = reads.Count > 0 ? Stats(reads) : null
        });
    }
    using var db = src.Create(); var total = db.RetailRows.Count();
    Check(total == ids - errors && db.RetailRows.Select(x => x.Name).Distinct().Count() == total && new SyncStore(src).Pending() == total, "lost or repeated write");
    Log(new { confirmed = total, errors }); Check(errors == 0, "operator errors");
}
if (args[0] == "soak")
{
    var receiver = Fresh("replica");
    var source = new SyncStore(src);
    var peer = new SyncStore(receiver);
    var debtors = new DebtorService(src, perm, trash);
    var customer = await debtors.AddDebtorAsync("mixed-account", null, false);
    var storage = new StorageDataService(src, perm, trash, new StorageService(), settings, new CompanyDataService(src, perm, trash));
    long seq = 0;
    int receipts = 0, sales = 0, purchases = 0;
    void Deliver()
    {
        var batch = source.Take();
        if (batch.Count == 0) return;
        var ops = batch.Select(o => new IncomingOp(o.OpId, o.TableName, o.RowUid, o.OpType,
            JsonSerializer.Deserialize<JsonElement>(o.FieldsJson), ++seq)).ToArray();
        var result = peer.ApplyIncoming(ops);
        Check(result.Failed == 0 && result.Applied == ops.Length, "mixed apply " + result.LastWhy);
        source.MarkResults(batch.ToDictionary(x => x.OpId, x => "applied"));
    }
    for (int minute = 1; minute <= count; minute++)
    {
        var timer = Stopwatch.StartNew();
        var times = new ConcurrentBag<double>();
        using var finished = new CancellationTokenSource();
        var reader = Task.Run(async () =>
        {
            do
            {
                using var db = src.Create();
                var recent = await db.RetailRows.AsNoTracking().OrderByDescending(x => x.Id)
                    .Take(100).Select(x => x.Liters).ToListAsync();
                Check(recent.Sum() == recent.Count * 10.125m, "window sum");
                Deliver();
                await Task.Delay(500);
            } while (!finished.IsCancellationRequested);
        });
        try
        {
            var writers = Enumerable.Range(0, 10).Select(worker => Task.Run(async () =>
            {
                for (int i = 0; i < 60; i++)
                {
                    double wait = i * 1000 + worker * 90 - timer.Elapsed.TotalMilliseconds;
                    if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait));
                    var t = Stopwatch.GetTimestamp();
                    if (worker == 0)
                    {
                        var entry = await storage.AddPurchaseAsync(new FuelPurchase
                        {
                            Fuel = i % 2 == 0 ? FuelType.Petrol : FuelType.Diesel,
                            DateShamsi = "1405/01/01",
                            Kg = 800m,
                            Density = 0.8m,
                            PriceTon = 700m,
                            UsdRate = 70m
                        });
                        Check(entry.Liters == 1000m && entry.TotalAfn == 39200m, "mixed purchase");
                        purchases++;
                    }
                    else if (worker == 1)
                    {
                        var row = DebtCalculationService.NewReceiptRow(customer.MainAccount!, FuelType.Petrol, 0.125m, "1405/01/01");
                        await debtors.SaveRowAsync(row);
                        receipts++;
                    }
                    else await ledger.AddAsync(Sale(Interlocked.Increment(ref sales)));
                    times.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                }
            })).ToArray();
            await Task.WhenAll(writers);
        }
        finally
        {
            finished.Cancel();
            await reader;
        }
        while (source.Pending() > 0)
        {
            var before = seq;
            Deliver();
            Check(seq > before, "outbox stalled");
        }
        Log(new { minute, seq, sales, receipts, purchases, writeMs = Stats(times), max = times.Max() });
    }
    foreach (var factory in new[] { src, receiver })
    {
        using var db = factory.Create();
        Check(db.RetailRows.Count() == sales && db.RetailRows.Select(x => x.Name).Distinct().Count() == sales, "sale count");
        Check(db.RetailRows.AsNoTracking().Select(x => x.Liters).AsEnumerable().Sum() == sales * 10.125m, "sales");
        Check(db.FuelPurchases.Count() == purchases && db.FuelPurchases.AsNoTracking().Select(x => x.TotalAfn).AsEnumerable().Sum() == purchases * 39200m, "purchases");
        var account = db.DebtAccounts.AsNoTracking().Single();
        Check(db.DebtRows.Count(r => r.FuelAccountId == account.Id) == receipts && db.DebtRows.AsNoTracking()
            .Select(x => x.RasidFuel).AsEnumerable().Sum() == receipts * 0.125m, "receipts");
        Check(new SyncStore(factory).Pending() == 0, "queue not empty");
    }
    Log(new { confirmed = sales + receipts + purchases, seq, sales, purchases, receipts });
}
if (args[0] == "purchases")
{
    var service = new StorageDataService(src, perm, trash, new StorageService(), settings, new CompanyDataService(src, perm, trash));
    var times = new List<double>();
    for (int i = 0; i < count; i++)
    {
        var watch = Stopwatch.StartNew();
        var fuel = i % 2 == 0 ? FuelType.Petrol : FuelType.Diesel;
        var row = await service.AddPurchaseAsync(new FuelPurchase { Fuel = fuel, DateShamsi = "1405/01/03", Kg = 800m, Density = 0.8m, PriceTon = 700m, UsdRate = 70m });
        times.Add(watch.Elapsed.TotalMilliseconds);
        Check(row.Liters == 1000m && row.TotalAfn == 39200m, "purchase");
        if ((i + 1) % 100 == 0) Log(new { purchases = i + 1, writeMs = Stats(times.TakeLast(100)) });
    }
    using var db = src.Create();
    var sums = new Dictionary<FuelType, decimal>(); decimal money = 0m;
    foreach (var r in db.FuelPurchases.AsNoTracking()) { sums[r.Fuel] = sums.GetValueOrDefault(r.Fuel) + r.Liters; money += r.TotalAfn; }
    Check(money == 39200m * count && sums.Values.Sum() == count * 1000m, "purchase totals");
    Log(new { count, sums, money, ms = Stats(times) });
}
if (args[0] == "debts")
{
    var people = new DebtorService(src, perm, trash);
    using (var db = src.Create())
    {
        db.Database.OpenConnection();
        for (int i = 0; i < count; i += 1000)
        {
            var n = Math.Min(1000, count - i);
            using var tx = db.Database.BeginTransaction();
            db.Database.ExecuteSqlInterpolated($"""
                WITH RECURSIVE s(id) AS (VALUES({i + 1}) UNION ALL SELECT id+1 FROM s WHERE id<{i + n})
                INSERT INTO Debtors(Id,LegacyId,Name,IsNoInvoice,NoAlerts,CreatedAt,UpdatedAt,SyncUid)
                SELECT id,'x'||id,'account'||id,0,0,'2026-01-01','2026-01-01',printf('d%031d',id) FROM s
                """);
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO DebtAccounts(Id,MainOfDebtorId,Mode,RasidFuelPetrol,RasidFuelDiesel,RasidMoneyPetrol,RasidMoneyDiesel,ReceiptsMigrated,CreatedAt,UpdatedAt,SyncUid)
                SELECT Id,Id,2,'0.0','0.0','0.0','0.0',1,'2026-01-01','2026-01-01',printf('a%031d',Id)
                FROM Debtors WHERE Id>{i} AND Id<={i + n}
                """);
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO DebtRows(Id,MoneyAccountId,SortIndex,DateKey,DateShamsi,Fuel,Liters,Bardagi,Rasid,RasidFuel,Albaqi,ByMoney,CreatedAt,UpdatedAt,SyncUid)
                SELECT Id,Id,0,14050101,'1405/01/01',{(int)FuelType.Diesel},'0.0','600.0','0.0','0.0','600.0',1,'2026-01-01','2026-01-01',printf('r%031d',Id)
                FROM DebtAccounts WHERE Id>{i} AND Id<={i + n}
                """);
            tx.Commit();
        }
    }
    Check(await people.CountAsync() == count, "customer count");
    var owner = await people.LoadFullAsync(count) ?? throw new Exception("owner");
    var account = owner.MainAccount!;
    Check(account.Id == count && account.MoneyRows.Single().Albaqi == 600m, "opening balance");
    var elapsed = new ConcurrentBag<double>();
    var timer = Stopwatch.StartNew();
    await Task.WhenAll(Enumerable.Range(1, 50).Select(i => Task.Run(async () =>
    {
        var tick = Stopwatch.GetTimestamp();
        var payment = DebtCalculationService.NewReceiptRow(account, FuelType.Diesel, 10.01m, "1405/01/02");
        DebtCalculationService.Normalize(payment);
        await people.SaveRowAsync(payment);
        elapsed.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
    })));
    var writeSec = timer.Elapsed.TotalSeconds;
    var reads = new List<double>();
    for (int i = 0; i < 50; i++)
    {
        var tick = Stopwatch.GetTimestamp();
        var loaded = (await people.LoadFullAsync(count))!.MainAccount!;
        reads.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
        Check(loaded.MoneyRows.Count == 51 && loaded.MoneyRows.Sum(x => x.Rasid) == 500.50m
              && loaded.MoneyRows.Sum(x => x.Albaqi) == 99.50m, "receipts");
    }
    using var check = src.Create();
    Check(check.DebtRows.Count() == count + 50 && new SyncStore(src).Pending() == 50, "queue or receipt count");
    var values = check.DebtRows.AsNoTracking().Select(r => r.Albaqi).AsEnumerable().Sum();
    Check(values == 600m * count - 500.50m, "net amount");
    Log(new { count, receipts = 50, values, remaining = 99.50m, writeSec, writeMs = Stats(elapsed), readMs = Stats(reads) });
}
if (args[0] == "lookup")
{
    // Populate unrelated accounts in bounded chunks. Measure the EF service, not the raw insert loop.
    using (var db = src.Create())
    {
        db.Database.OpenConnection();
        db.Database.ExecuteSqlRaw("CREATE TEMP TABLE seq(n INTEGER PRIMARY KEY); WITH RECURSIVE s(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<1000) INSERT INTO seq SELECT x FROM s;");
        for (int i = 0; i < count; i += 1000)
        {
            db.Database.ExecuteSqlInterpolated($"INSERT INTO Debtors(Id,LegacyId,Name,IsNoInvoice,NoAlerts,CreatedAt,UpdatedAt,SyncUid) SELECT n+{i},'x'||(n+{i}),printf('customer%07d',n+{i}),0,0,'2026-01-01','2026-01-01',printf('d%031d',n+{i}) FROM seq");
            db.Database.ExecuteSqlInterpolated($"INSERT INTO DebtAccounts(Id,MainOfDebtorId,Mode,RasidFuelPetrol,RasidFuelDiesel,RasidMoneyPetrol,RasidMoneyDiesel,ReceiptsMigrated,CreatedAt,UpdatedAt,SyncUid) SELECT n+{i},n+{i},0,'0.0','0.0','0.0','0.0',1,'2026-01-01','2026-01-01',printf('a%031d',n+{i}) FROM seq");
        }
    }
    var people = new DebtorService(src, perm, trash);
    var search = new List<double>();
    for (int i = 0; i < 15; i++)
    {
        var timer = Stopwatch.StartNew();
        var found = await people.ListAsync(false, "customer" + (count - i).ToString("D7"));
        search.Add(timer.Elapsed.TotalMilliseconds); Check(found.Count == 1, "bad search");
    }
    Log(new { count, search = Stats(search) });
    var wq = new WaraqService();
    var post = new WaraqPostingService(src, perm, wq, new ShiftWaraqSyncService(src, perm, wq, settings));
    var w = await new WaraqDataService(src, perm, trash).OpenOrCreateAsync("1405/01/03", "test");
    var sync = new List<double>();
    for (int i = 0; i < 8; i++)
    {
        var t = Stopwatch.StartNew(); var r = await post.SyncAsync(w.Id); sync.Add(t.Elapsed.TotalMilliseconds); Check(r.Posted == 0, "empty post");
    }
    Log(new { count, emptyPosting = Stats(sync) });
}
