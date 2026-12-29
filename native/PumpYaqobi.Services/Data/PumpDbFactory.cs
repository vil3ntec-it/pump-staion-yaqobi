using PumpYaqobi.Domain.Entities;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ شمارندهٔ دستورهای دیتابیس ═══════════════════════════════════════════════
///
/// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۶/۲۶): «اگر توی بخشی نیستم، آن بخش فعال
/// نباشد و هیچ مصرفی نداشته باشد — حتی یک درصد.» «مصرف» را نمی‌شود با نگاه
/// کردن به کد ثابت کرد؛ این‌جا هر دستوری که واقعاً به SQLite می‌رسد شمرده
/// می‌شود و سنجشِ ‎idle‎ روی همین عدد قضاوت می‌کند.
///
/// ⚠️ هزینه‌اش یک ‎Interlocked.Increment‎ در هر دستور است — در برابرِ خودِ
/// پرس‌وجو هیچ. برای همین همیشه روشن است و لازم نیست کسی یادش بماند روشنش کند.
/// </summary>
public sealed class DbWatch : DbCommandInterceptor
{
    public static readonly DbWatch Instance = new();

    private static long _count;

    /// <summary>چند دستور تا حالا به دیتابیس رفته.</summary>
    public static long Count => Interlocked.Read(ref _count);

    /// <summary>آخرین دستورها — فقط وقتی <see cref="Recording"/> روشن باشد.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentQueue<string> Log = new();

    /// <summary>ضبطِ متنِ دستورها برای سنجش‌ها. در برنامهٔ واقعی خاموش است.</summary>
    public static bool Recording;

    /// <summary>سنجه‌ها: هر نوشتن این‌قدر دیر می‌شود (دیسکِ کندِ ویندوز). صفر در برنامهٔ واقعی.</summary>
    public static int WriteDelayMs;

    private static void Seen(DbCommand cmd)
    {
        Interlocked.Increment(ref _count);
        if (WriteDelayMs > 0 && (cmd.CommandText.Contains("UPDATE ") || cmd.CommandText.Contains("INSERT ")))
            Thread.Sleep(WriteDelayMs);
        if (!Recording) return;
        Log.Enqueue(cmd.CommandText.Length > 160 ? cmd.CommandText[..160] : cmd.CommandText);
        while (Log.Count > 400) Log.TryDequeue(out _);
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    { Seen(command); return base.ReaderExecuting(command, eventData, result); }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    { Seen(command); return base.ReaderExecutingAsync(command, eventData, result, cancellationToken); }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    { Seen(command); return base.ScalarExecuting(command, eventData, result); }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    { Seen(command); return base.ScalarExecutingAsync(command, eventData, result, cancellationToken); }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    { Seen(command); return base.NonQueryExecuting(command, eventData, result); }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    { Seen(command); return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken); }
}

/// <summary>
/// یک‌جا ساختنِ اتصالِ دیتابیس. مسیرِ فایل کنارِ دادهٔ کاربر است، نه کنارِ EXE،
/// تا نصبِ دوباره یا به‌روزرسانی داده را نبَرد.
/// </summary>
/// <summary>
/// ══ «قفل بود، کمی صبر کن» — روی هر اتصال ═══════════════════════════════════
///
/// ‎busy_timeout‎ یک تنظیمِ **هر اتصال** است، پس نوشتنش یک بار در
/// ‎EnsureReady‎ هیچ اثری روی اتصال‌های بعدیِ برنامه ندارد (سنجیده شد: صفر).
/// این شنونده با هر بار باز شدنِ اتصال همان را می‌گذارد — پنج ثانیه، که برای
/// نوشتنِ کوتاهِ یک دفتر زیاد هم هست.
/// </summary>
public sealed class BusyWait : DbConnectionInterceptor
{
    public static readonly BusyWait Instance = new();

    private static void Apply(System.Data.Common.DbConnection conn)
    {
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA busy_timeout=5000;";
            cmd.ExecuteNonQuery();
        }
        catch { /* اگر نشد، همان رفتارِ قبلی — هیچ‌وقت جلوی کار را نمی‌گیرد */ }
    }

    public override void ConnectionOpened(System.Data.Common.DbConnection connection,
                                          ConnectionEndEventData eventData)
    {
        Apply(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override Task ConnectionOpenedAsync(System.Data.Common.DbConnection connection,
                                               ConnectionEndEventData eventData,
                                               CancellationToken cancellationToken = default)
    {
        Apply(connection);
        return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }
}

public sealed class PumpDbFactory
{
    public PumpDbFactory(string? dbPath = null)
    {
        _ledger = ConfigureLedger(dbPath ?? DefaultPath);
        var dir = Path.GetDirectoryName(DbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    /// <summary>
    /// دفتری که همین حالا باز است.
    ///
    /// ⚠️ <b>عوض می‌شود</b> — با عوض شدنِ حسابِ کاربر
    /// (<see cref="SwitchTo"/>). همهٔ سرویس‌های برنامه همین یک کارخانه را
    /// نگه می‌دارند و مسیر را سرِ <see cref="Create"/> می‌خوانند، پس هیچ‌کدام
    /// لازم نیست چیزی بداند یا دوباره ساخته شود.
    /// </summary>
    public string DbPath => _ledger.Path;

    public static string DefaultPath => Path.Combine(DataHome.Root, "pump.db");

    /// <summary>
    /// ══ رفتن به دفترِ یک حسابِ دیگر ════════════════════════════════════════
    ///
    /// خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۱): «حساب‌ها عوض می‌شه و اطلاعاتِ همون
    /// حساب نشون داده بشه.» مسیر را <see cref="AccountLedger"/> می‌گوید.
    ///
    /// ⛔ <b>هیچ فایلی پاک، کپی یا جابه‌جا نمی‌شود</b> — فقط فایلِ دیگری باز
    /// می‌شود. دفترِ حسابِ قبلی سرِ جایش، دست‌نخورده، منتظرِ برگشتنِ اوست.
    ///
    /// ⚠️ <b>استخرِ اتصال خالی می‌شود</b> و این لازم است، نه تجمل: رشتهٔ
    /// اتصال <c>Pooling=True</c> دارد، پس اتصال‌های بازِ دفترِ قبلی زنده
    /// می‌مانند و فایلِ آن (به‌علاوهٔ ‎-wal‎ و ‎-shm‎ش) روی ویندوز قفل
    /// می‌ماند — یعنی پشتیبان گرفتن و پاک کردنِ همان پوشه شکست می‌خورد.
    ///
    /// ⚠️ و <c>EnsureReady</c> دوباره می‌دود، چون دفترِ تازه ممکن است اصلاً
    /// وجود نداشته باشد یا اسکیمایش کهنه باشد.
    /// </summary>
    /// <returns><c>true</c> یعنی واقعاً جابه‌جا شدیم.</returns>
    public bool SwitchTo(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var want = Path.GetFullPath(path);
        if (string.Equals(Path.GetFullPath(DbPath), want, StringComparison.OrdinalIgnoreCase)) return false;

        //  ⚠️ پیش از عوض کردنِ مسیر: وگرنه اتصالِ دفترِ قبلی در استخر می‌ماند.
        try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { /* رفاه */ }

        var dir = Path.GetDirectoryName(want);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _ledger = ConfigureLedger(want);
        EnsureReady();
        return true;
    }

    /// <summary>
    /// ⚠️ **چرا ‎busy_timeout‎ صریح**: سنجیده شد که روی اتصالِ واقعیِ برنامه
    /// ‎foreign_keys=1‎ است (خودِ ارائه‌دهنده روشنش می‌کند) ولی
    /// ‎busy_timeout=0‎. یعنی انتظارِ «دیتابیس قفل است» تنها به حلقهٔ تلاشِ
    /// دوبارهٔ خودِ ‎Microsoft.Data.Sqlite‎ (به اندازهٔ ‎CommandTimeout‎) سپرده
    /// بود، نه به خودِ اتصال. با نوشتنِ برنامه از یک طرف و حلقهٔ انتشارِ
    /// ایستگاه از طرفِ دیگر، این همان چیزی است که روزی «database is locked»
    /// می‌شود. ‎Pooling‎ هم صریح روشن است تا هر ‎Create()‎ اتصالِ تازه از صفر
    /// باز نکند.
    ///
    /// ⚠️ ‎journal_mode=WAL‎ این‌جا لازم نیست چون در **خودِ فایل** می‌ماند
    /// (‎EnsureReady‎ یک بار می‌نویسدش)؛ ولی ‎busy_timeout‎ مالِ هر اتصال است
    /// و باید در رشتهٔ اتصال بیاید، وگرنه فقط روی همان یک اتصالِ
    /// ‎EnsureReady‎ می‌نشیند.
    /// </summary>
    private sealed record Ledger(string Path, DbContextOptions<PumpDbContext> Options);
    private volatile Ledger _ledger;
    internal SemaphoreSlim LedgerInserts { get; } = new(1, 1);

    private static Ledger ConfigureLedger(string path)
    {
        // Before Open, SQLite reports the configured filename. Once opened
        // it reports native Windows separators. Keep both identities equal
        // without relaxing TrackEdit's check against other ledgers.
        if (OperatingSystem.IsWindows() && Path.IsPathFullyQualified(path))
            path = Path.GetFullPath(path);
        var connection = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = path, Pooling = true, DefaultTimeout = 30
        };
        var options = new DbContextOptionsBuilder<PumpDbContext>()
            .UseSqlite(connection.ToString(), o => o.CommandTimeout(30))
            .AddInterceptors(DbWatch.Instance, BusyWait.Instance)
            .Options;
        return new Ledger(path, options);
    }

    public PumpDbContext Create() => new(_ledger.Options);

    /// <summary>ساختِ دیتابیس اگر نباشد + روشن کردنِ کلیدِ خارجی و WAL.</summary>
    public void EnsureReady()
    {
        using var db = Create();
        var created = db.Database.EnsureCreated();
        db.Database.OpenConnection(); // owned by this short-lived DbContext
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys=ON;");

        // ══ وصله‌ها فقط یک بار برای هر ساختِ برنامه ══════════════════════════
        // هر سه وصله نقشهٔ کاملِ EF را می‌سازند و ده‌ها دستور را با استثنای
        // «از پیش هست» می‌دوانند — با هر بار باز شدنِ برنامه، حتی وقتی هیچ
        // چیزی عوض نشده. مهرِ ساخت (‎ModuleVersionId‎ی همین اسمبلی، که با هر
        // کامپایل عوض می‌شود) در جدولِ تنظیمات می‌نشیند؛ تا وقتی همان است،
        // دیتابیس همان است که همین ساخت یک بار وصله زده. نسخهٔ تازه ⇒ مهرِ
        // تازه ⇒ یک بارِ دیگر، و بعد دوباره آرام.
        // مهر شمارِ جدول‌ها و ایندکس‌های خودِ فایل را هم دارد: جدولی که (به هر
        // دلیل) افتاده باشد شمار را عوض می‌کند و وصله دوباره می‌رود.
        var stamp = typeof(PumpDbFactory).Assembly.ManifestModule.ModuleVersionId.ToString("N")
                    + ":" + SchemaObjects(db);
        if (ReadStamp(db) == stamp) { MigrateSrcKeys(db); return; }

        // EF just created every model table and index in a fresh database.
        // Existing files still get both repair passes from the same DDL.
        var script = created ? null : db.Database.GenerateCreateScript();
        if (script != null) PatchTables(db, script);
        PatchColumns(db);
        PatchSyncUid(db);
        if (script != null) PatchIndexes(db, script);
        MigrateSrcKeys(db);
        // LIKE ... ESCAPE uses NOCASE. Keep the index sparse on manual ledgers.
        // Commit all supplemental indexes before recording a successful upgrade.
        using (var batch = db.Database.BeginTransaction())
        {
            db.Database.ExecuteSqlRaw("""
            CREATE INDEX IF NOT EXISTS IX_RetailRows_ActiveMonthDate ON RetailRows(MonthKey, DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_RetailRows_ActiveYearDate ON RetailRows(substr(MonthKey,1,5), DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Expenses_LiveAmount ON Expenses(Amount) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Expenses_ActiveMonthDate ON Expenses(MonthKey, DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_ShiftDataSet_LivePump ON ShiftDataSet(PumpNum) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Reports_LiveFuel ON Reports(Fuel) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_FuelPurchases_LiveFuelDate ON FuelPurchases(Fuel,DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Invoices_ActiveStatusNumber ON Invoices(Status, InvoiceNumber) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Invoices_ActiveAccount ON Invoices(DebtAccountId) WHERE DeletedAt IS NULL AND DebtAccountId IS NOT NULL;
            CREATE INDEX IF NOT EXISTS IX_Invoices_ActiveAlias ON Invoices(DebtAlias) WHERE DeletedAt IS NULL AND DebtAlias IS NOT NULL;
            CREATE INDEX IF NOT EXISTS IX_Expenses_ActiveHistory ON Expenses(DeletedAt, DateKey DESC) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Expenses_ActiveYearDate ON Expenses(substr(MonthKey,1,5), DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_SafeEntries_ActiveMonthDate ON SafeEntries(MonthKey, DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_SafeEntries_ActiveYearDate ON SafeEntries(substr(MonthKey,1,5), DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_ExchangeRows_ActiveMonthDate ON ExchangeRows(MonthKey, DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_TankDips_Adjustments ON TankDips(Fuel,DateKey,Id)
                WHERE DeletedAt IS NULL AND BookAdjust NOT IN ('0','0.0');
            CREATE INDEX IF NOT EXISTS IX_CompanyRows_LiveOwner ON CompanyRows(CompanyId,Id) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_RateHistory_LiveFuelId ON RateHistory(Fuel,Id) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_TankerUnloads_ActiveDate ON TankerUnloads(DateKey,Id) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_WaraqTransactions_LiveShiftId ON WaraqTransactions(ShiftId,Id) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_AmanatRows_History ON AmanatRows(DateKey,AccountId,Id) WHERE DeletedAt IS NULL AND CAST(Liters AS NUMERIC)>0;
            CREATE INDEX IF NOT EXISTS IX_ExchangeRows_ActiveYearDate ON ExchangeRows(substr(MonthKey,1,5), DateKey) WHERE DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_RetailRows_SrcPrefix
                ON RetailRows(SrcKey COLLATE NOCASE) WHERE SrcKey IS NOT NULL;
            CREATE INDEX IF NOT EXISTS IX_RetailRows_Blanks
                ON RetailRows(MonthKey,DateKey,Id) WHERE (SrcKey IS NULL OR SrcKey='')
                    AND (Name IS NULL OR Name='') AND DeletedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_Debtors_ActiveSearch
                ON Debtors(IsNoInvoice,Name,Phone) WHERE DeletedAt IS NULL;
            """);
            // Static predicates, shared with the history query. No user input.
            const string historyIndexes =
                "CREATE INDEX IF NOT EXISTS IX_RetailRows_HistoryHidden ON RetailRows(Id) WHERE "
                + HistoryService.HiddenRetail + ";"
                + "CREATE INDEX IF NOT EXISTS IX_DebtRows_HistoryHidden ON DebtRows(Id) WHERE "
                + HistoryService.HiddenDebt + ";";
            db.Database.ExecuteSqlRaw(historyIndexes);
            db.Database.ExecuteSqlRaw(DailyIndex.Schema);
            batch.Commit();
        }
        WriteStamp(db, typeof(PumpDbFactory).Assembly.ManifestModule.ModuleVersionId.ToString("N")
                       + ":" + SchemaObjects(db));
    }

    /// <summary>نشانِ «کلیدهای منبعِ این دفتر شناسهٔ سراسری دارند» (شورا ب۲).</summary>
    public const string SrcKeysFlag = "srckey.v2";

    /// <summary>
    /// ══ شورا، ب۲ — مهاجرتِ یک‌بارهٔ کلیدهای منبع به شناسهٔ سراسری ══════════
    ///
    /// هر ‎SrcKey‎ی که هنوز شمارهٔ محلی دارد (<see cref="SrcKeys.IsLocal"/>) با
    /// <see cref="SrcKeys.Migrate"/> ترجمه می‌شود — در پنج دفتر و داخلِ ‎RowsJson‎ِ
    /// جدول‌های آرشیوِ قرض‌داران، و ردیف‌های پاک‌شده هم (سطلِ زباله با همین
    /// کلیدها برمی‌گرداند).
    ///
    /// ⛔ <b>با SQLِ خام و بی op</b>: هر کامپیوتر ردیف‌های خودش را با همان
    /// قاعده ترجمه می‌کند و چون شناسهٔ سراسری بینِ دو کامپیوتر یکی است، نتیجه
    /// هم یکی است — بی آن‌که صدها هزار op به سرور برود.
    /// ⛔ پیش از نوشتن یک عکسِ ایمنیِ رمزشده (‎pre-srckey‎)، و همه در یک تراکنش.
    /// منبعی که دیگر نیست ⇒ کلید دست نمی‌خورد. هیچ عدد و هیچ ردیفی عوض نمی‌شود.
    /// </summary>
    private void MigrateSrcKeys(PumpDbContext db)
    {
        try
        {
            if (!TableExists(db, "Settings")) return;
            if (db.Settings.AsNoTracking().Any(x => x.Key == SrcKeysFlag)) return;

            var conn = db.Database.GetDbConnection();
            var opened = conn.State != System.Data.ConnectionState.Open;
            if (opened) conn.Open();
            try
            {
                var maps = new Dictionary<string, Dictionary<long, string>>(StringComparer.Ordinal);
                foreach (var t in new[] { "WaraqEntries", "Reports", "ParchaReceipts" })
                {
                    var m = new Dictionary<long, string>();
                    if (TableExists(db, t) && ColumnExists(db, t, "SyncUid"))
                    {
                        using var cmd = conn.CreateCommand();
                        cmd.CommandText = $"SELECT Id, SyncUid FROM \"{t}\" WHERE SyncUid IS NOT NULL AND SyncUid <> ''";
                        using var r = cmd.ExecuteReader();
                        while (r.Read()) m[r.GetInt64(0)] = r.GetString(1);
                    }
                    maps[t] = m;
                }
                string? UidOf(string t, long id) => maps.TryGetValue(t, out var m) && m.TryGetValue(id, out var u) ? u : null;

                var changes = new List<(string Table, long Id, string Key)>();
                foreach (var t in new[] { "DebtRows", "Expenses", "RetailRows", "SafeEntries", "WaraqPumps" })
                {
                    if (!TableExists(db, t) || !ColumnExists(db, t, "SrcKey")) continue;
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"SELECT Id, SrcKey FROM \"{t}\" WHERE SrcKey IS NOT NULL AND SrcKey <> ''";
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        var key = r.GetString(1);
                        if (!SrcKeys.IsLocal(key)) continue;
                        var nk = SrcKeys.Migrate(key, UidOf);
                        if (nk != key) changes.Add((t, r.GetInt64(0), nk));
                    }
                }

                var archives = new List<(long Id, string Json)>();
                if (TableExists(db, "DebtTableArchives"))
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT Id, RowsJson FROM \"DebtTableArchives\" WHERE RowsJson LIKE '%SrcKey%'";
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        if (r.IsDBNull(1)) continue;
                        var json = r.GetString(1);
                        if (MigrateRowsJson(json, UidOf) is { } nj) archives.Add((r.GetInt64(0), nj));
                    }
                }

                if (changes.Count > 0 || archives.Count > 0)
                {
                    SyncBackup.Write(this, label: "pre-srckey");
                    using var tx = conn.BeginTransaction();
                    foreach (var (t, id, key) in changes)
                    {
                        using var u = conn.CreateCommand();
                        u.Transaction = tx;
                        u.CommandText = $"UPDATE \"{t}\" SET SrcKey = $k WHERE Id = $i";
                        AddParam(u, "$k", key); AddParam(u, "$i", id);
                        u.ExecuteNonQuery();
                    }
                    foreach (var (id, json) in archives)
                    {
                        using var u = conn.CreateCommand();
                        u.Transaction = tx;
                        u.CommandText = "UPDATE \"DebtTableArchives\" SET RowsJson = $j WHERE Id = $i";
                        AddParam(u, "$j", json); AddParam(u, "$i", id);
                        u.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
                //  نشان پس از تراکنش: اگر برق میانشان رفت، دوباره می‌رود و کاری نمی‌کند
                //  (کلیدِ ترجمه‌شده دیگر «محلی» نیست).
                db.Settings.Add(new Setting { Key = SrcKeysFlag, Value = "1" });
                db.SaveChanges();
                SrcKeysMigrated = changes.Count + archives.Count;
            }
            finally { if (opened) conn.Close(); }
        }
        catch { /* نشد ⇒ نشان نمی‌خورد و بارِ بعد دوباره؛ کلیدِ کهنه هنوز خوانده می‌شود */ }
    }

    /// <summary>شمارِ ردیف‌ها/آرشیوهایی که آخرین مهاجرتِ ب۲ عوض کرد (برای سنجه).</summary>
    public int SrcKeysMigrated { get; private set; }

    private static void AddParam(System.Data.Common.DbCommand c, string name, object v)
    {
        var p = c.CreateParameter(); p.ParameterName = name; p.Value = v; c.Parameters.Add(p);
    }

    /// <summary>‎SrcKey‎ِ ردیف‌های یک جدولِ آرشیو؛ چیزی عوض نشد ⇒ ‎null‎.</summary>
    public static string? MigrateRowsJson(string json, Func<string, long, string?> uidOf)
    {
        try
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(json);
            if (node is not System.Text.Json.Nodes.JsonArray arr) return null;
            var changed = false;
            foreach (var el in arr)
            {
                if (el is not System.Text.Json.Nodes.JsonObject o) continue;
                if (o["SrcKey"] is not System.Text.Json.Nodes.JsonValue v || !v.TryGetValue<string>(out var key)) continue;
                if (!SrcKeys.IsLocal(key)) continue;
                var nk = SrcKeys.Migrate(key, uidOf);
                if (nk == key) continue;
                o["SrcKey"] = nk; changed = true;
            }
            return changed ? arr.ToJsonString() : null;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>شمارِ جدول‌ها و ایندکس‌های فایل — بخشِ دومِ مهر.</summary>
    private static long SchemaObjects(PumpDbContext db)
    {
        try
        {
            using var cmd = db.Database.GetDbConnection().CreateCommand();
            var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
            if (opened) cmd.Connection.Open();
            try
            {
                cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type IN ('table','index') OR (type='trigger' AND name GLOB 'FbDaily1_*');";
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
            finally { if (opened) cmd.Connection.Close(); }
        }
        catch { return -1; }
    }

    private const string StampKey = "schema.stamp";

    private static string? ReadStamp(PumpDbContext db)
    {
        try
        {
            using var cmd = db.Database.GetDbConnection().CreateCommand();
            var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
            if (opened) cmd.Connection.Open();
            try
            {
                cmd.CommandText = "SELECT \"Value\" FROM \"Settings\" WHERE \"Key\" = @k LIMIT 1;";
                var prm = cmd.CreateParameter(); prm.ParameterName = "@k"; prm.Value = StampKey;
                cmd.Parameters.Add(prm);
                return cmd.ExecuteScalar() as string;
            }
            finally { if (opened) cmd.Connection.Close(); }
        }
        catch { return null; }   // جدولِ تنظیمات هنوز نیست ⇒ وصله بزن
    }

    private static void WriteStamp(PumpDbContext db, string stamp)
    {
        try
        {
            var row = db.Settings.FirstOrDefault(s => s.Key == StampKey);
            if (row is null) db.Settings.Add(new Setting { Key = StampKey, Value = stamp });
            else row.Value = stamp;
            db.SaveChanges();
        }
        catch { /* دفعهٔ بعد دوباره وصله می‌زند — بی‌ضرر */ }
    }

    /// <summary>
    /// ══ ایندکس‌های تازه روی دیتابیسِ قدیمی ═══════════════════════════════════
    ///
    /// ‎PatchTables‎ عمداً هر دستوری را که جدولش از پیش هست رد می‌کند — و
    /// ‎CREATE INDEX‎ هم یکی از همان‌هاست. نتیجه‌اش این بود که هر ایندکسی که
    /// بعد از انتشارِ اول به مدل اضافه شده، روی دیتابیسِ کاربر **ساخته
    /// نمی‌شد**. برنامه کار می‌کرد ولی هر جست‌وجو کلِ جدول را می‌خواند؛ با
    /// صدهزار ردیف همان می‌شود مکثی که کاربر حس می‌کند.
    ///
    /// این‌جا هر ‎CREATE INDEX‎ی که در نقشهٔ EF هست اجرا می‌شود. اگر ایندکس از
    /// پیش باشد، SQLite خطا می‌دهد و همان‌جا بی‌صدا رد می‌شود — هیچ داده‌ای
    /// لمس نمی‌شود.
    /// </summary>
    private static void PatchIndexes(PumpDbContext db, string script)
    {
        foreach (var raw in script
                              .Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var stmt = raw.Trim();
            const string regular = "CREATE INDEX ";
            const string unique = "CREATE UNIQUE INDEX ";
            var offset = stmt.StartsWith(regular, StringComparison.OrdinalIgnoreCase) ? regular.Length
                : stmt.StartsWith(unique, StringComparison.OrdinalIgnoreCase) ? unique.Length : 0;
            if (offset == 0) continue;
            if (!stmt.AsSpan(offset).StartsWith("IF NOT EXISTS ", StringComparison.OrdinalIgnoreCase))
                stmt = stmt.Insert(offset, "IF NOT EXISTS ");

            try { db.Database.ExecuteSqlRaw(stmt + ";"); }
            catch { /* از پیش هست */ }
        }
    }

    /// <summary>
    /// ══ جدول‌های تازه روی دیتابیسِ قدیمی ═══════════════════════════════════
    /// <c>EnsureCreated()</c> یا کلِ دیتابیس را می‌سازد یا — اگر از پیش باشد —
    /// هیچ نمی‌کند. پس موجودیتی که بعداً اضافه شود، روی نصبِ کاربر جدولی
    /// ندارد و اولین Query با «no such table» می‌شکند.
    ///
    /// این‌جا خودِ EF نقشهٔ کاملِ ساخت را می‌دهد
    /// (<c>GenerateCreateScript</c>) و فقط دستورهای مربوط به جدول‌هایی که
    /// **نیستند** اجرا می‌شوند. جدولِ موجود اصلاً لمس نمی‌شود، پس هیچ داده‌ای
    /// در خطر نیست.
    /// </summary>
    private static void PatchTables(PumpDbContext db, string script)
    {
        var have = ExistingTables(db);

        foreach (var raw in script.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var stmt = raw.Trim();
            if (stmt.Length == 0) continue;

            var table = TableOf(stmt);
            if (table is null || have.Contains(table)) continue;

            try { db.Database.ExecuteSqlRaw(stmt + ";"); }
            catch { /* دستورِ تکراری یا ناشناخته نباید برنامه را بشکند */ }
        }
    }

    private const RegexOptions RxOpts = RegexOptions.IgnoreCase | RegexOptions.Singleline;

    /// <summary>نامِ جدولِ یک دستورِ ‎CREATE TABLE‎ یا ‎CREATE INDEX … ON‎.</summary>
    private static string? TableOf(string stmt)
    {
        var m = Regex.Match(stmt, "^CREATE\\s+TABLE\\s+\"(?<t>[^\"]+)\"", RxOpts);
        if (m.Success) return m.Groups["t"].Value;

        m = Regex.Match(stmt,
            "^CREATE\\s+(?:UNIQUE\\s+)?INDEX\\s+\"[^\"]+\"\\s+ON\\s+\"(?<t>[^\"]+)\"", RxOpts);
        return m.Success ? m.Groups["t"].Value : null;
    }

    private static HashSet<string> ExistingTables(PumpDbContext db)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table';";
            using var r = cmd.ExecuteReader();
            while (r.Read()) set.Add(r.GetString(0));
        }
        finally { if (opened) cmd.Connection.Close(); }
        return set;
    }

    /// <summary>
    /// ══ ستون‌های تازه روی دیتابیسِ قدیمی ══════════════════════════════════
    /// <c>EnsureCreated()</c> فقط جدولِ **نبوده** را می‌سازد؛ به جدولِ موجود
    /// دست نمی‌زند. پس اگر روزی ستونی به یک موجودیت اضافه شود، دیتابیسِ
    /// کاربری که از پیش برنامه را دارد آن ستون را ندارد و هر Query با
    /// «no such column» می‌شکند — دادهٔ کاربر سالم است ولی برنامه بالا نمی‌آید.
    ///
    /// این‌جا همان ستون‌ها با <c>ALTER TABLE … ADD COLUMN</c> اضافه می‌شوند.
    /// در SQLite افزودنِ ستونِ nullable کارِ لحظه‌ای است و هیچ داده‌ای را
    /// بازنویسی نمی‌کند. هر ورودی «یک‌بار مصرف» است: اگر ستون باشد، رد می‌شود.
    /// </summary>
    private static void PatchColumns(PumpDbContext db)
    {
        // (جدول، ستون، نوع) — هر ستونی که پس از انتشارِ اول اضافه شده
        var wanted = new (string Table, string Column, string Type)[]
        {
            // ستونِ «واحد»ِ تراکنش‌های ورق — ‎t.unit‎ی سایت. صفر یعنی «تیل»،
            // پس دادهٔ کهنه بی هیچ کاری همان پیش‌فرضِ درست را می‌گیرد.
            ("WaraqTransactions", "Unit", "INTEGER NOT NULL DEFAULT 0"),
            ("WaraqPumps", "SrcKey", "TEXT"),
            ("WaraqPumps", "Worker", "TEXT"),
            ("WaraqPumps", "DateShamsi", "TEXT"),
            ("SafeEntries", "SrcKey", "TEXT"),
            ("Expenses", "SrcKey", "TEXT"),
            ("TankDips", "BookAdjust", "TEXT NOT NULL DEFAULT '0'"),
            ("TankDips", "Water", "TEXT NOT NULL DEFAULT '0'"),
            ("TankerUnloads", "Manifest", "TEXT NOT NULL DEFAULT '0'"),
            ("TankerUnloads", "Actual", "TEXT NOT NULL DEFAULT '0'"),
            ("DebtAccounts", "MoneyDeposit", "TEXT"),
            ("DebtAccounts", "CreditLimit", "TEXT"),
            ("DebtAccounts", "ReceiptsMigrated", "INTEGER NOT NULL DEFAULT 0"),
            ("ExchangeRows", "LegacyId", "TEXT"),
            ("CompanyRows", "SourceExchangeId", "TEXT"),
            ("Expenses", "SalaryStaffId", "INTEGER"),
            ("Expenses", "SalaryMonth", "TEXT"),
            // «جدول جدید»ِ شرکت — نقطهٔ شمارشِ خریدهای هر تیل (‎purchaseCheckpoint‎)
            ("TilCompanies", "PurchaseCheckpointPetrol", "INTEGER NOT NULL DEFAULT 0"),
            ("TilCompanies", "PurchaseCheckpointDiesel", "INTEGER NOT NULL DEFAULT 0"),
            // کیو‌آرِ زنده — رمزِ هر حساب؛ خالی یعنی کیو‌آری ساخته نشده
            ("DebtAccounts", "QrKey", "TEXT"),
            // شماره و «فیِ خرید»ِ هر حسابِ فرعی — دیگر با حسابِ اصلی مشترک نیست
            ("DebtAccounts", "Phone", "TEXT"),
            ("DebtAccounts", "BuyFeeNote", "TEXT"),
            // «بی‌هشدار» — حسابِ خودِ صاحبِ پمپ؛ پیش‌فرض ۰ یعنی همه مثلِ همیشه
            ("Debtors", "NoAlerts", "INTEGER NOT NULL DEFAULT 0"),
            // ردیفِ چکنه‌ای که ورق با «/چکنه» ساخته؛ خالی یعنی دستی
            ("RetailRows", "SrcKey", "TEXT"),
            ("TilCompanies", "QrKey", "TEXT"),
            // واحدِ رسیدِ قرض‌داران — ۲ یعنی ‎LedgerMode.Money‎، پس هر ردیفِ
            // کهنه بی هیچ کاری همان «پول»ِ درست را می‌گیرد؛ ۱ یعنی پطرول.
            ("DebtQuickReceipts", "Unit", "INTEGER NOT NULL DEFAULT 2"),
            ("DebtQuickReceipts", "Fuel", "INTEGER NOT NULL DEFAULT 1"),
            // نوعِ تیلِ ردیفِ «رسید پارچه‌ها». ⛔ ‎NULL‎پذیر است و پیش‌فرض ندارد:
            // ‎NULL‎ یعنی «خودکار». با ‎DEFAULT 1‎ هر رسیدِ دیزلیِ ثبت‌شده یک‌شبه پطرول می‌شد.
            ("ParchaReceipts", "Fuel", "INTEGER"),
            // نشانِ «شروعِ پایه از پایهٔ قبلی کمتر بود» روی ردیفِ ورق — فقط رنگ،
            // هیچ محاسبه‌ای از آن نمی‌گذرد. ۰ یعنی سالم، پس ردیفِ کهنه سرخ نمی‌شود.
            ("WaraqPumps", "LowBase", "INTEGER NOT NULL DEFAULT 0"),
            // ⛔ «این دفترِ همگام‌سازی مالِ کدام حساب است» — بی این، ورود با
            // حسابِ دیگر روی همین نصب دادهٔ این کامپیوتر را هیچ‌وقت به حسابِ
            // تازه نمی‌رساند. خالی یعنی «نمی‌دانیم» و هیچ چیزی را از نو
            // نمی‌کند، پس نصبِ امروزی بی‌دردسر بالا می‌آید. (`SyncStore.BindTo`)
            ("SyncState", "AccountId", "TEXT NOT NULL DEFAULT ''"),
            // ⛔ «نخستین گرفتنِ کاملِ دفترِ این حساب تمام شد یا نه» — پردهٔ
            // «آوردنِ اطلاعاتِ حساب» از همین می‌آید. صفر یعنی هنوز نه، ولی
            // نصبِ امروزی که از قبل همگام است ‎Cursor > 0‎ دارد و پرده‌ای
            // نمی‌بیند (`SyncEngine.PrimeWanted`).
            ("SyncState", "PrimedAt", "INTEGER NOT NULL DEFAULT 0"),
        };

        // Read each table definition once, not once per property. Keep this
        // snapshot local to the patch, including columns just added below.
        var schema = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = db.Database.GetDbConnection().CreateCommand())
        {
            cmd.CommandText = """
                SELECT m.name, p.name FROM sqlite_master m
                CROSS JOIN pragma_table_info(m.name) p WHERE m.type = 'table'
                """;
            using var rows = cmd.ExecuteReader();
            while (rows.Read())
            {
                var name = rows.GetString(0);
                if (!schema.TryGetValue(name, out var columns))
                    schema[name] = columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                columns.Add(rows.GetString(1));
            }
        }

        foreach (var (table, column, type) in wanted)
        {
            if (!schema.TryGetValue(table, out var columns) || !columns.Add(column)) continue;
            db.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {type};");
        }

        //  ══ شورا، ب۳ — هر ستونِ دیگرِ مدل، بی فهرستِ دستی ══════════════════
        //  فهرستِ بالا فقط جایی است که پیش‌فرضِ «غیرِ صفر» معنا دارد (مثلِ
        //  ‎Unit DEFAULT 2‎) و همان‌جا می‌ماند. هر ستونِ دیگری که در مدلِ EF هست
        //  و در فایل نیست، از خودِ مدل ساخته می‌شود — پس ستونِ تازه‌ای که
        //  فردا اضافه شود، بی دست زدن به هیچ فهرستی روی دیتابیسِ مشتری می‌نشیند.
        foreach (var (table, column, type) in ModelColumns(db.Model))
        {
            if (!schema.TryGetValue(table, out var columns) || !columns.Add(column)) continue;
            var sql = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {type};";
            try { db.Database.ExecuteSqlRaw(sql); }
            catch (Exception ex) { throw new InvalidOperationException("ستون از مدل ساخته نشد: " + sql, ex); }
        }
    }

    /// <summary>
    /// همهٔ ستون‌های مدلِ EF با نوع و پیش‌فرضی که <c>ADD COLUMN</c> می‌خواهد.
    /// ستونِ تهی‌پذیر بی پیش‌فرض؛ ستونِ غیرِتهی با پیش‌فرضِ مدل اگر هست، وگرنه
    /// «صفرِ» همان نوع (<see cref="ZeroOf"/>). کلیدِ اصلی بیرون است — جدولِ
    /// بی کلید هرگز «ستونِ تازه» نمی‌گیرد، <c>EnsureCreated</c> آن را می‌سازد.
    /// </summary>
    public static IEnumerable<(string Table, string Column, string Type)> ModelColumns(
        Microsoft.EntityFrameworkCore.Metadata.IModel model)
    {
        foreach (var e in model.GetEntityTypes())
        {
            var table = e.GetTableName();
            if (string.IsNullOrEmpty(table)) continue;
            var store = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(table, e.GetSchema());
            foreach (var p in e.GetProperties())
            {
                if (p.IsPrimaryKey()) continue;
                var col = p.GetColumnName(store);
                if (string.IsNullOrEmpty(col)) continue;
                var sqlType = p.GetColumnType();
                if (p.IsNullable) { yield return (table, col, sqlType); continue; }
                var def = DefaultOf(p) ?? ZeroOf(p);
                if (def is null) continue;        // نوعِ ناشناس — آزمونِ ب۳ همین را سرخ می‌کند
                yield return (table, col, $"{sqlType} NOT NULL DEFAULT {def}");
            }
        }
    }

    private static string? DefaultOf(Microsoft.EntityFrameworkCore.Metadata.IProperty p)
    {
        var sql = p.GetDefaultValueSql();
        if (!string.IsNullOrEmpty(sql)) return "(" + sql + ")";
        var v = p.GetDefaultValue();
        if (v is null) return null;
        //  EF «صفرِ» نوع را هم پیش‌فرض می‌خواند — آن کارِ ‎ZeroOf‎ است، با قالبِ درستِ SQLite
        if (v.GetType().IsValueType && v.Equals(Activator.CreateInstance(v.GetType()))) return null;
        return v switch
        {
            DateTime dt => "'" + dt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "'",
            string s => "'" + s.Replace("'", "''") + "'",
            bool b => b ? "1" : "0",
            Enum en => Convert.ToInt64(en).ToString(System.Globalization.CultureInfo.InvariantCulture),
            decimal d => "'" + d.ToString(System.Globalization.CultureInfo.InvariantCulture) + "'",
            IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    /// <summary>«صفرِ» هر نوعِ ذخیره — همان چیزی که ردیفِ کهنه بی هیچ کاری می‌گیرد.</summary>
    public static string? ZeroOf(Microsoft.EntityFrameworkCore.Metadata.IProperty p)
    {
        var clr = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
        var provider = p.GetTypeMapping().Converter?.ProviderClrType ?? clr;
        provider = Nullable.GetUnderlyingType(provider) ?? provider;
        if (provider == typeof(string)) return "''";
        if (provider == typeof(decimal)) return "'0'";
        if (provider == typeof(DateTime) || provider == typeof(DateTimeOffset)) return "'0001-01-01 00:00:00'";
        if (provider == typeof(byte[])) return "X''";
        if (provider == typeof(Guid)) return "'00000000-0000-0000-0000-000000000000'";
        if (provider.IsEnum || provider == typeof(bool) || provider == typeof(int) || provider == typeof(long)
            || provider == typeof(short) || provider == typeof(byte) || provider == typeof(double)
            || provider == typeof(float)) return "0";
        return null;
    }

    /// <summary>
    /// ══ ستونِ <c>SyncUid</c> روی هر جدولِ داده — مهاجرتِ Sync v1 ═══════════
    ///
    /// بندِ ۲۰٫۱ پرامپت شناسهٔ ULID برای هر ردیف می‌خواهد. کلیدِ اصلیِ این
    /// برنامه شمارهٔ خودافزا است و <b>عوض نمی‌شود</b> (چرایش در
    /// <c>native/docs/SYNC-fa.md</c>)؛ به‌جایش هر ردیف یک شناسهٔ رشته‌ایِ
    /// ثابت می‌گیرد که کنارِ کلید می‌نشیند.
    ///
    /// ── چرا هیچ داده‌ای در خطر نیست ────────────────────────────────────
    /// افزودنِ ستونِ nullable در SQLite جدول را بازنویسی نمی‌کند و لحظه‌ای
    /// است؛ و پر کردنش <b>یک</b> <c>UPDATE</c> برای هر جدول است، نه یکی
    /// برای هر ردیف: شناسهٔ ردیف‌های کهنه از «ریشهٔ همین نصب + شمارهٔ ردیف»
    /// ساخته می‌شود. یکتا در جدول (چون <c>Id</c> یکتاست) و یکتا میانِ
    /// دستگاه‌ها (چون ریشه تصادفی و مالِ همین نصب است).
    ///
    /// ⚠️ ردیف‌های <b>تازه</b> ULIDِ واقعی می‌گیرند
    /// (<see cref="PumpYaqobi.Domain.Ulid"/>). ردیف‌های کهنه ترتیبِ زمانی
    /// ندارند، و لازم هم ندارند: ترتیب را <c>server_seq</c>ِ سرور می‌گوید.
    ///
    /// ⛔ ریشه یک بار ساخته می‌شود و <b>هیچ‌وقت عوض نمی‌شود</b>. عوض شدنش
    /// یعنی همان ردیف‌ها بارِ دوم با شناسهٔ دیگری به سرور می‌روند — یعنی
    /// کلِ دفتر دو برابر.
    /// </summary>
    private void PatchSyncUid(PumpDbContext db)
    {
        var seed = SyncUidSeed(db);
        if (seed.Length == 0) return;

        //  ⛔ **پشتیبانِ رمزشده پیش از مهاجرت** (بندِ ۹ی پرامپتِ ۲۲). فقط
        //  وقتی واقعاً کاری در پیش است: اگر ستون از پیش هست، مهاجرتی در
        //  کار نیست و یک نسخهٔ تکراری فقط دیسک می‌خورد.
        if (NeedsSyncUid(db)) SyncBackup.Write(this, label: "pre-sync");

        // One durable commit for the per-table UID backfills and indexes.
        using var batch = db.Database.BeginTransaction();

        foreach (var et in db.Model.GetEntityTypes())
        {
            if (!typeof(EntityBase).IsAssignableFrom(et.ClrType)) continue;
            var table = et.GetTableName();
            if (string.IsNullOrEmpty(table) || !TableExists(db, table)) continue;

            try
            {
                if (!ColumnExists(db, table, "SyncUid"))
                    db.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" ADD COLUMN \"SyncUid\" TEXT;");

                //  یک دستور برای کلِ جدول — نه یکی برای هر ردیف
                db.Database.ExecuteSqlRaw(
                    $"UPDATE \"{table}\" SET \"SyncUid\" = '{seed}' || \"Id\" " +
                    "WHERE \"SyncUid\" IS NULL OR \"SyncUid\" = '';");

                //  «این ردیف کدام است؟» — پرس‌وجوی هر opی که از سرور می‌آید
                db.Database.ExecuteSqlRaw(
                    $"CREATE INDEX IF NOT EXISTS \"IX_{table}_SyncUid\" ON \"{table}\" (\"SyncUid\");");
            }
            catch { /* جدولی که ستونِ Id ندارد یا دستِ سیستم است — بی‌ضرر رد شود */ }
        }
        batch.Commit();
    }

    /// <summary>جدولی هست که هنوز ستونِ <c>SyncUid</c> ندارد؟</summary>
    private static bool NeedsSyncUid(PumpDbContext db)
    {
        foreach (var et in db.Model.GetEntityTypes())
        {
            if (!typeof(EntityBase).IsAssignableFrom(et.ClrType)) continue;
            var table = et.GetTableName();
            if (string.IsNullOrEmpty(table) || !TableExists(db, table)) continue;
            if (!ColumnExists(db, table, "SyncUid")) return true;
        }
        return false;
    }

    /// <summary>
    /// ریشهٔ شناسه‌های کهنه. یک بار ساخته و در <c>SyncState</c> نگه داشته
    /// می‌شود؛ بارهای بعد همان برمی‌گردد.
    /// </summary>
    /// <summary>
    /// ⛔ ریشهٔ شناسه‌های دفترِ <b>پیشین</b> هنگامِ بازگردانیِ بکاپی که هنوز ریشه
    /// نداشت (پیش از همگام‌سازی گرفته شده). بی این، همان ردیف‌ها با ریشهٔ
    /// تازه شناسهٔ تازه می‌گرفتند و روی سرور <b>دو برابر</b> می‌شدند — همان
    /// «ریشه هیچ‌وقت عوض نمی‌شود»ِ ۱۴۰۵/۰۷/۰۴. فقط ‎BackupService.Restore‎ پرش می‌کند.
    /// </summary>
    public static string? RestoreSeedHint { get; set; }

    private static string SyncUidSeed(PumpDbContext db)
    {
        try
        {
            var row = db.SyncState.FirstOrDefault(x => x.Id == 1);
            if (row is not null && !string.IsNullOrEmpty(row.UidSeed)) return row.UidSeed;
            if (RestoreSeedHint is { Length: > 10 } hint)
            {
                if (row is null) db.SyncState.Add(new SyncStateRow { Id = 1, UidSeed = hint });
                else row.UidSeed = hint;
                db.SuppressOps = true;
                try { db.SaveChanges(); } finally { db.SuppressOps = false; }
                return hint;
            }

            //  بیست‌وشش نویسهٔ ULID + یک خطِ تیره ⇒ شناسه‌ای که با ULIDهای
            //  تازه قاطی نمی‌شود و از هشتاد نویسهٔ سقفِ سرور هم نمی‌گذرد.
            var seed = PumpYaqobi.Domain.Ulid.New() + "-";
            if (row is null) db.SyncState.Add(new SyncStateRow { Id = 1, UidSeed = seed });
            else row.UidSeed = seed;
            //  ⚠️ دفترِ تغییرات این‌جا خاموش است: مهاجرت خودش «تغییرِ کاربر»
            //  نیست و صدهزار opِ بی‌مصرف می‌ساخت.
            db.SuppressOps = true;
            try { db.SaveChanges(); } finally { db.SuppressOps = false; }
            return seed;
        }
        catch { return ""; }
    }

    private static bool TableExists(PumpDbContext db, string table)
    {
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name=$n LIMIT 1;";
            var p = cmd.CreateParameter(); p.ParameterName = "$n"; p.Value = table; cmd.Parameters.Add(p);
            return cmd.ExecuteScalar() is not null;
        }
        finally { if (opened) cmd.Connection.Close(); }
    }

    private static bool ColumnExists(PumpDbContext db, string table, string column)
    {
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = $"PRAGMA table_info(\"{table}\");";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
        finally { if (opened) cmd.Connection.Close(); }
    }
}
