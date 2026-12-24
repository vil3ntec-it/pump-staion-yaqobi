using PumpYaqobi.Application.Services;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PumpYaqobi.Domain;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Persistence;

namespace PumpYaqobi.Services.Data;

/// <summary>یک opی که از سرور رسیده — همان شکلِ <c>GET /api/sync/v1/pull</c>.</summary>
public sealed record IncomingOp(string OpId, string Table, string RowUid, string Type,
                                JsonElement Fields, long ServerSeq);

/// <summary>نتیجهٔ اعمالِ یک دسته opِ رسیده.</summary>
public sealed record ApplyReport(int Applied, int Skipped, int Failed, string LastWhy)
{
    /// <summary>
    /// opهایی که ننشستند (پدرِ نرسیده یا خطای دیگر). ⛔ مکان‌نما از رویشان رد
    /// می‌شود، پس اگر کسی نگهشان ندارد برای همیشه گم می‌شوند — ‎SyncEngine‎ آن‌ها
    /// را کنار می‌گذارد و با گرفتنِ بعدی دوباره امتحان می‌کند.
    /// </summary>
    public IReadOnlyList<IncomingOp> FailedOps { get; init; } = Array.Empty<IncomingOp>();

    /// <summary>شمارِ تعارض‌هایی که همین دسته ساخت (شورا ب۱).</summary>
    public int Conflicts { get; init; }
}

/// <summary>
/// ══ دفترِ همگام‌سازی روی همین کامپیوتر ══════════════════════════════════
///
/// دو کار، و هیچ کارِ دیگری:
///   • opهای <b>ما</b> را برمی‌دارد، مهرِ «رفت» می‌زند و کهنه‌ها را هرس می‌کند؛
///   • opهای <b>دستگاه‌های دیگر</b> را روی دفتر می‌نشاند.
///
/// ⛔ <b>هیچ تصمیمِ شبکه‌ای این‌جا نیست.</b> این کلاس نمی‌داند اینترنت هست
/// یا نه و هیچ‌وقت HTTP نمی‌زند — <see cref="PumpYaqobi.App"/> این کار را
/// می‌کند. پس آزمونش بی شبکه و بی پنجره می‌دود.
///
/// ⛔ <b>اعمالِ opهای رسیده با SQLِ خام است، نه با EF.</b> عمدی: اگر از راهِ
/// <c>SaveChanges</c> می‌رفت، خودِ <see cref="OpLog"/> برایشان op می‌ساخت و
/// هر تغییرِ دستگاهِ دیگر دوباره به سرور برمی‌گشت — پژواکِ بی‌پایان.
/// ⚠️ در عوض <see cref="PumpDbContext.Bump"/> دستی زده می‌شود، همان قاعدهٔ
/// همیشگیِ نوشتنِ خام.
/// </summary>
public sealed partial class SyncStore
{
    private readonly PumpDbFactory _dbf;

    public SyncStore(PumpDbFactory dbf) => _dbf = dbf;

    /// <summary>بیشینهٔ opی که در یک دسته می‌رود — همان سقفِ سرور.</summary>
    public const int MaxBatch = 200;

    /// <summary>چند opِ رفته نگه داشته شود، برای دیدن در «جزئیات».</summary>
    public const int KeepSynced = 2_000;

    // ── حال ────────────────────────────────────────────────────────────

    /// <summary>ردیفِ حال — اگر نبود، ساخته می‌شود.</summary>
    public SyncStateRow State()
    {
        using var db = _dbf.Create();
        return Load(db);
    }

    private static SyncStateRow Load(PumpDbContext db)
    {
        var row = db.SyncState.FirstOrDefault(x => x.Id == 1);
        if (row is not null) return row;
        row = new SyncStateRow { Id = 1 };
        db.SyncState.Add(row);
        Quiet(db);
        return row;
    }

    /// <summary>حال را عوض می‌کند — تنها راهِ نوشتنش.</summary>
    /// <summary>
    /// ⛔ دفتری که از کامپیوترِ <b>دیگری</b> آمده (فایلِ کاملِ برنامه یا بکاپ
    /// روی فلش) شناسهٔ همگام‌سازیِ همان کامپیوتر را با خودش می‌آورد. سرور opهای
    /// «خودِ همان دستگاه» را پس نمی‌دهد، پس دو کامپیوتر با یک شناسه تغییرهای هم
    /// را هرگز نمی‌دیدند. شناسهٔ ثبت‌شده‌ای که از این کامپیوتر نیست برداشته
    /// می‌شود تا همین‌جا شناسهٔ خودش را بسازد (‎CloudLink.SyncDeviceFor‎).
    /// ⚠️ مکان‌نما می‌ماند: دادهٔ پیش از آن در خودِ فایل است. و بازگردانیِ روی
    /// همان کامپیوتر هیچ چیزی را عوض نمی‌کند. ‎true‎ یعنی برداشته شد.
    /// </summary>
    public bool ForgetForeignDevice(string myDeviceUid)
    {
        if (string.IsNullOrWhiteSpace(myDeviceUid)) return false;
        var id = (State().DeviceId ?? "").Trim();
        if (id.Length == 0 || id.StartsWith(myDeviceUid.Trim(), StringComparison.Ordinal)) return false;
        Update(x => x.DeviceId = "");
        return true;
    }

    public void Update(Action<SyncStateRow> edit)
    {
        using var db = _dbf.Create();
        var row = Load(db);
        edit(row);
        Quiet(db);
    }

    /// <summary>
    /// ذخیره بی ساختنِ op.
    ///
    /// ⚠️ حالِ همگام‌سازی دادهٔ کاربر نیست؛ اگر op می‌ساخت، هر push خودش
    /// یک opِ تازه می‌زد و صف هیچ‌وقت خالی نمی‌شد.
    /// </summary>
    private static void Quiet(PumpDbContext db)
    {
        db.SuppressOps = true;
        try { db.SaveChanges(); } finally { db.SuppressOps = false; }
    }

    // ── حسابِ صاحبِ این دفتر ────────────────────────────────────────────

    /// <summary>نتیجهٔ یک بند شدن به حساب.</summary>
    /// <param name="Rebound">حساب واقعاً عوض شد و دفتر از نو بسته شد.</param>
    /// <param name="Dropped">چند opِ حسابِ قبلی برداشته شد.</param>
    public sealed record BindReport(bool Rebound, int Dropped);

    /// <summary>
    /// ══ «این کامپیوتر حالا به حسابِ دیگری همگام می‌شود» ═════════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو: «یارو اگه حساب نداره و اطلاعاتِ خیلی زیاد
    /// روی برنامه داشته و می‌خواد حسابِ جدید برای خودش افتتاح کنه، جوری
    /// نشه که اطلاعات همه از سر بشن؛ همون اطلاعاتی که اول بی حساب داشت
    /// توی حسابِ جدیدش بیاد… برای افتتاحِ حساب نباید اطلاعات حذف یا از سر
    /// یا ریست بشن.»
    ///
    /// ⛔ <b>یک بیت از دفتر لمس نمی‌شود.</b> این تابع فقط <c>SyncOps</c> و
    /// ردیفِ حال را دست می‌زند — همان دو چیزی که «تا کجای دفترِ <b>سرور</b>
    /// آمده‌ایم» را نگه می‌دارند. هیچ جدولِ داده‌ای، هیچ ردیفِ حساب، هیچ
    /// ردیفِ دفتر.
    ///
    /// ⛔ و <see cref="SyncStateRow.UidSeed"/> <b>عوض نمی‌شود</b>: شناسهٔ
    /// هر ردیفِ قدیمی از همان ساخته شده و روی دیسک نشسته. عوض کردنش یعنی
    /// همان ردیف‌ها بارِ دوم با شناسهٔ دیگری بروند — یعنی دفترِ سرور دو
    /// برابر.
    ///
    /// سه کاری که می‌کند، و چرا هر سه لازم‌اند:
    ///   • <b>opهای حسابِ قبلی برداشته می‌شوند</b> — وگرنه تغییرهای نرفتهٔ
    ///     حسابِ قبلی در دفترِ حسابِ تازه می‌نشستند. ⚠️ دادهٔ آن‌ها گم
    ///     نمی‌شود: خودِ ردیف‌ها سرِ جایشان‌اند و «بارِ اول» همه را دوباره
    ///     می‌فرستد.
    ///   • <c>SeededAt = 0</c> — تا «بارِ اول» از نو بدود و <b>همهٔ</b>
    ///     دفترِ همین کامپیوتر به حسابِ تازه برود. همین است که خواستهٔ
    ///     «اطلاعاتِ بی‌حسابش توی حسابِ جدید بیاید» را انجام می‌دهد.
    ///   • <c>Cursor = 0</c> — تا کلِ دفترِ حسابِ تازه از اول گرفته شود.
    ///     ⚠️ گرفتن هیچ‌وقت چیزی را پاک نمی‌کند (قاعدهٔ «بازیابی از سرور
    ///     هیچ ردیفی را پاک نمی‌کند»)، پس این یعنی <b>ادغام</b>: دادهٔ این
    ///     کامپیوتر می‌ماند و دادهٔ حساب هم رویش می‌آید.
    ///
    /// ⚠️ <b>حسابِ ناشناس چیزی را از نو نمی‌کند.</b> فقط وقتی که شناسهٔ
    /// کهنه را <b>داریم</b> و با تازه <b>یکی نیست</b>. پس نصبِ پیش از این
    /// نسخه (شناسه‌اش خالی است) و ورودِ دوبارهٔ همان حساب هیچ هزینه‌ای
    /// ندارند.
    /// </summary>
    public BindReport BindTo(string? accountId)
    {
        accountId = (accountId ?? "").Trim();
        if (accountId.Length == 0) return new BindReport(false, 0);

        using var db = _dbf.Create();
        var state = Load(db);
        var old = (state.AccountId ?? "").Trim();

        if (string.Equals(old, accountId, StringComparison.Ordinal))
            return new BindReport(false, 0);

        if (old.Length == 0)
        {
            //  نمی‌دانستیم مالِ کیست — حالا می‌دانیم، و همین.
            state.AccountId = accountId;
            Quiet(db);
            return new BindReport(false, 0);
        }

        var dropped = db.SyncOps.ExecuteDelete();
        state.AccountId = accountId;
        state.SeededAt = 0;
        state.SeedCursor = "";
        state.Cursor = 0;
        state.DeferredJson = "";
        //  ⛔ حسابِ تازه یعنی دفترِ تازه‌ای که هنوز نیامده — پس پردهٔ
        //  «آوردنِ اطلاعاتِ حساب» دوباره حق دارد بیاید.
        state.PrimedAt = 0;
        state.LastPushAt = 0;
        state.LastPullAt = 0;
        state.LastOkAt = 0;
        state.LastError = "";
        state.Holding = false;
        state.DeviceId = "";
        Quiet(db);
        PumpDbContext.Bump();
        return new BindReport(true, dropped);
    }

    // ── صفِ فرستادنی ───────────────────────────────────────────────────

    /// <summary>چند op هنوز نرفته.</summary>
    public int Pending()
    {
        using var db = _dbf.Create();
        return BySyncState(db, false).Count();
    }

    // A captured parameter translates to Synced = @state. NOT Synced forces
    // SQLite to walk the whole acknowledged prefix instead of seeking (Synced, Id).
    private static IQueryable<SyncOp> BySyncState(PumpDbContext db, bool state) =>
        db.SyncOps.Where(x => x.Synced == state);

    /// <summary>
    /// دستهٔ بعدی، به ترتیبِ ساخت.
    ///
    /// ⚠️ ترتیب مهم است و <c>Id</c> (نه <c>OpId</c>) ملاک است: هر دو یک
    /// ترتیب می‌دهند، ولی عدد ایندکسِ ارزان‌تری دارد.
    /// </summary>
    public IReadOnlyList<SyncOp> Take(int max = MaxBatch)
    {
        using var db = _dbf.Create();
        var list = BySyncState(db, false).AsNoTracking()
                     .OrderBy(x => x.Id)
                     .Take(Math.Clamp(max, 1, MaxBatch))
                     .ToList();

        //  ⛔ <b>دسته با بایت هم بسته می‌شود، نه فقط با شمار.</b> سنجهٔ
        //  `tensync` (۱۴۰۵/۰۷/۱۴، سرورِ حسابِ واقعی): دویست opِ جدولِ آرشیو
        //  (هر کدام صدها ردیفِ سریال‌شده) از سقفِ بدنهٔ سرور (۲ مگابایت) گذشت و
        //  سرور کلِ دسته را «حجم درخواست بیش از حد» رد کرد — و چون همان دسته
        //  سرِ صف بود، <b>صف برای همیشه ایستاد</b> و هیچ تغییرِ بعدی نرفت.
        //  ⚠️ دستِ‌کم یک op همیشه می‌رود، هر چقدر بزرگ.
        var cut = 0; long bytes = 0;
        foreach (var op in list)
        {
            bytes += System.Text.Encoding.UTF8.GetByteCount(op.FieldsJson ?? "") + OpOverheadBytes;
            if (cut > 0 && bytes > MaxBatchBytes) break;
            cut++;
        }
        var take = cut == list.Count ? list : list.Take(cut).ToList();
        AttachParents(db, take);
        return take;
    }

    /// <summary>
    /// ══ کنارِ هر کلیدِ خارجی، شناسهٔ سراسریِ پدر ══════════════════════════
    ///
    /// ⛔ سنجهٔ `tensync` (۱۴۰۵/۰۷/۱۴): حساب‌ها، ردیف‌های قرض‌دار، گزارش‌ها،
    /// حاضری و ردیف‌های شرکت روی کامپیوترِ دوم <b>هیچ‌کدام</b> نمی‌نشستند،
    /// چون کلیدِ خارجی عددِ <c>Id</c>ِ این کامپیوتر بود.
    ///
    /// ⚠️ مقدار از <b>خودِ ردیفِ روی دیسک</b> خوانده می‌شود، نه از op: ردیفی
    /// که با پدرش در یک ذخیره ساخته شد، سرِ نوشتنِ op هنوز عددِ موقتِ EF را
    /// داشت. فقط در حافظه عوض می‌شود — دفترِ op دست نمی‌خورد.
    ///
    /// ⛔ <b>یک پرس‌وجو برای هر جدول در هر دسته</b>، نه دو تا برای هر کلیدِ هر
    /// op: نمونه‌بردار روی دفترِ ده‌ساله نشان داد ۹۱٪ وقتِ هر دور همین‌جا
    /// بود (هشتصد پرس‌وجو در هر دسته، هر کدام روی جدولِ ۱۲۸ هزار ردیفی).
    /// پدر با <c>LEFT JOIN</c> روی <c>Id</c> (کلیدِ اصلی) می‌آید.
    /// </summary>
    private static void AttachParents(PumpDbContext db, List<SyncOp> ops)
    {
        if (ops.Count == 0) return;
        var map = DataTables(db).ToDictionary(x => x.Entity, x => x, StringComparer.Ordinal);
        var byTable = ops.Where(o => o.OpType != "delete" && map.TryGetValue(o.TableName, out var t) && t.Fks.Count > 0)
                         .GroupBy(o => o.TableName);

        db.Database.OpenConnection();
        try
        {
            foreach (var g in byTable)
            {
                var t = map[g.Key];
                //  ⛔ <b>همهٔ opهای یک ردیف</b>، نه فقط آخری (۱۴۰۵/۰۷/۲۰). پیش از این
                //  کلید ‎RowUid‎ بود و opِ بعدی جای قبلی را می‌گرفت: ‎insert‎ + ‎update‎ِ همان
                //  ردیف در یک دسته (ساختنِ قرض‌دار و مُهرِ ‎ReceiptsMigrated‎، یا تایپِ خانه)
                //  یعنی ‎insert‎ با کلیدِ موقتِ منفیِ EF و بی پیوندِ پدر به سرور می‌رفت. روی
                //  کامپیوترِ دوم حساب بی‌پدر می‌نشست و ردیف‌هایش زیرِ حسابی یتیم — «قرض‌دار
                //  هست، ردیف‌ها نیستند». آزمون: ‎TwoComputersSyncTests‎.
                var nodes = new Dictionary<string, List<(SyncOp Op, System.Text.Json.Nodes.JsonObject Node)>>(StringComparer.Ordinal);
                foreach (var op in g)
                {
                    System.Text.Json.Nodes.JsonObject? node;
                    try { node = System.Text.Json.Nodes.JsonNode.Parse(op.FieldsJson ?? "{}") as System.Text.Json.Nodes.JsonObject; }
                    catch { continue; }
                    if (node is null) continue;
                    if (!nodes.TryGetValue(op.RowUid, out var list)) nodes[op.RowUid] = list = new();
                    list.Add((op, node));
                }
                if (nodes.Count == 0) continue;

                //  SELECT x.SyncUid, x.fk1, p0.SyncUid, x.fk2, p1.SyncUid … FROM t x LEFT JOIN parent p0 … WHERE x.SyncUid IN (…)
                //  ⚠️ هر ستون نامِ یکتای خودش را می‌گیرد — دو «SyncUid» (خودِ ردیف و
                //  پدر) در یک نتیجه روی هم می‌نشستند
                var sel = new System.Text.StringBuilder("SELECT x.\"SyncUid\" AS u");
                var join = new System.Text.StringBuilder();
                for (var i = 0; i < t.Fks.Count; i++)
                {
                    var fk = t.Fks[i];
                    sel.Append($", x.\"{fk.Column}\" AS f{i}, p{i}.\"SyncUid\" AS p{i}");
                    join.Append($" LEFT JOIN \"{fk.ParentTable}\" p{i} ON p{i}.\"Id\" = x.\"{fk.Column}\"");
                }
                var keys = nodes.Keys.ToList();
                var marks = string.Join(", ", keys.Select((_, i) => "$u" + i));
                var sql = $"{sel} FROM \"{t.Table}\" x{join} WHERE x.\"SyncUid\" IN ({marks});";
                var rows = ReadRows(db, sql, keys.Select((k, i) => ("$u" + i, (object?)k)).ToArray());

                foreach (var row in rows)
                {
                    if (row.GetValueOrDefault("u") is not string uid || !nodes.TryGetValue(uid, out var all)) continue;
                    foreach (var e in all)
                    {
                        for (var i = 0; i < t.Fks.Count; i++)
                        {
                            var fk = t.Fks[i];
                            if (!e.Node.ContainsKey(fk.Property)) continue;
                            var id = row.GetValueOrDefault("f" + i);
                            var parentUid = row.GetValueOrDefault("p" + i) as string;
                            e.Node[fk.Property] = id is long l ? System.Text.Json.Nodes.JsonValue.Create(l)
                                                : id is null ? null : System.Text.Json.Nodes.JsonValue.Create(Convert.ToInt64(id, CultureInfo.InvariantCulture));
                            e.Node[Sidecar(fk.Property)] = string.IsNullOrEmpty(parentUid) ? null : parentUid;
                        }
                        e.Op.FieldsJson = e.Node.ToJsonString();
                    }
                }
            }
        }
        finally { db.Database.CloseConnection(); }
    }

    public const int MaxBatchBytes = 200 * 1024;

    /// <summary>کلیدها و شناسه‌های هر op جدا از خودِ ‎fields‎.</summary>
    private const int OpOverheadBytes = 200;

    /// <summary>
    /// جوابِ سرور برای یک دسته.
    ///
    /// ⛔ فقط <c>applied</c> و <c>duplicate</c> «رفته» می‌شوند — همان قاعدهٔ
    /// بندِ ۲۰٫۲. <c>rejected</c> هم دیگر فرستاده نمی‌شود (سرور همان را
    /// دوباره هم رد می‌کند) ولی دلیلش روی ردیف می‌ماند تا در «جزئیات»
    /// دیده شود؛ بی آن، صف تا ابد یک opِ خراب را پس و پیش می‌برد.
    /// </summary>
    public void MarkResults(IReadOnlyDictionary<string, string> results)
    {
        if (results.Count == 0) return;
        using var db = _dbf.Create();
        var ids = results.Keys.ToList();
        // Acknowledgements have one local outcome. Only touch confirmed IDs.
        // A mixed rejection batch still records each individual reason below.
        if (results.Values.All(status => status is "applied" or "duplicate"))
        {
            db.SyncOps.Where(x => ids.Contains(x.OpId))
                .ExecuteUpdate(set => set.SetProperty(x => x.Synced, true).SetProperty(x => x.Rejected, ""));
            return;
        }
        var rows = db.SyncOps.Where(x => ids.Contains(x.OpId)).ToList();
        foreach (var row in rows)
        {
            var status = results[row.OpId];
            if (status is "applied" or "duplicate") { row.Synced = true; row.Rejected = ""; }
            else { row.Synced = true; row.Rejected = status; }
        }
        Quiet(db);
    }

    /// <summary>
    /// ⛔ «جدولِ ناشناس» (‎unknown_table‎) قطعی نیست: سرورِ حسابی که جدولِ تازهٔ برنامه را هنوز
    /// نمی‌شناخت (حواله، مخزن‌های شماره‌دار، تقسیمِ خرید، کالیبره و تبدیلِ تیل — تا ۱۴۰۵/۰۷/۲۸)
    /// همان را رد می‌کرد و op برای همیشه «رفته» می‌ماند؛ کامپیوترِ دوم هیچ‌وقت آن‌ها را نمی‌دید.
    /// پس با هر بار روشن شدنِ همگام‌سازی دوباره در صف — سرور که شناخت، می‌نشینند.
    /// </summary>
    public int RequeueUnknownTables()
    {
        using var db = _dbf.Create();
        var rows = db.SyncOps.Where(x => x.Synced && x.Rejected == "unknown_table").ToList();
        foreach (var row in rows) { row.Synced = false; row.Rejected = ""; }
        if (rows.Count > 0) Quiet(db);
        return rows.Count;
    }

    /// <summary>تلاشِ ناموفق — فقط شمرده می‌شود، هیچ opی دور ریخته نمی‌شود.</summary>
    public void CountAttempt(IEnumerable<string> opIds)
    {
        var ids = opIds.ToList();
        if (ids.Count == 0) return;
        using var db = _dbf.Create();
        db.SyncOps.Where(x => ids.Contains(x.OpId))
            .ExecuteUpdate(set => set.SetProperty(x => x.Attempts, x => x.Attempts + 1));
    }

    /// <summary>
    /// هرسِ دفتر — فقط opهای <b>رفته</b>، و همیشه تازه‌ترین‌ها می‌مانند.
    /// ⛔ opی که نرفته هیچ‌وقت پاک نمی‌شود، هر چقدر هم کهنه باشد.
    /// </summary>
    public int Prune(int keep = KeepSynced)
    {
        using var db = _dbf.Create();
        var cut = db.SyncOps.Where(x => x.Synced).OrderByDescending(x => x.Id)
                    .Skip(Math.Max(0, keep)).Select(x => x.Id).FirstOrDefault();
        if (cut == 0) return 0;
        var n = db.SyncOps.Where(x => x.Synced && x.Id <= cut).ExecuteDelete();
        if (n > 0) PumpDbContext.Bump();
        return n;
    }

    // ── بارِ اول: ردیف‌هایی که پیش از Sync وجود داشتند ─────────────────

    /// <summary>نتیجهٔ یک دورِ «بارِ اول».</summary>
    public sealed record SeedReport(bool Done, int Made, string Table);

    /// <summary>
    /// ══ ردیف‌های از پیش موجود را یک بار به دفتر می‌برد ═══════════════════
    ///
    /// دیتابیسِ یک پمپِ واقعی پنج سال داده دارد و هیچ‌کدام op ندارند، چون
    /// پیش از این نسخه ساخته شده‌اند. بی این پاس، «همگام‌سازی» یعنی فقط
    /// چیزهایی که از فردا عوض شوند — و گوشیِ تازه دفترِ خالی می‌دید.
    ///
    /// ⚠️ <b>تکه‌تکه</b> و از بیرون صدا زده می‌شود، نه یک‌جا: صدهزار ردیف
    /// در یک تراکنش یعنی چند ثانیه قفلِ دیتابیس، درست وسطِ کارِ کاربر.
    /// هر بار یک تکه، و <c>SeedCursor</c> می‌گوید کجا بودیم.
    ///
    /// ⚠️ هر ردیف یک <c>insert</c> می‌گیرد — همان چیزی که سرور با
    /// <c>op_id</c>ِ یکتا یک بار می‌نشاند؛ اجرای دوباره چیزی را دو بار
    /// نمی‌کند.
    /// </summary>
    public SeedReport SeedStep(int batch = 300)
    {
        using var db = _dbf.Create();
        var state = Load(db);
        //  ⛔ بذرِ ترمیم — یک بار برای هر دفتر (شرحش بالای ‎SyncStateRow.RepairSeed‎).
        //  دفترِ تازه (هنوز بذر نشده) ترمیم نمی‌خواهد: بذرِ عادی‌اش با قاعدهٔ درست می‌رود.
        if (state.RepairSeed < RepairVersion)
        {
            state.RepairSeed = RepairVersion;
            if (state.SeededAt > 0)
            {
                state.SeededAt = 0;
                state.SeedCursor = "";
                state.SeedFrom = AppClock.UnixMs;
            }
            Quiet(db);
        }
        if (state.SeededAt > 0) return new SeedReport(true, 0, "");

        var tables = DataTables(db);
        var done = new HashSet<string>(
            state.SeedCursor.Split(',', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

        foreach (var t in tables)
        {
            if (done.Contains(t.Entity)) continue;

            var made = SeedTable(db, t, batch, state.SeedFrom);
            if (made > 0)
            {
                Quiet(db);
                return new SeedReport(false, made, t.Entity);
            }

            //  این جدول تمام شد
            done.Add(t.Entity);
            state.SeedCursor = string.Join(',', done);
            Quiet(db);
            return new SeedReport(false, 0, t.Entity);
        }

        state.SeededAt = AppClock.UnixMs;
        state.SeedCursor = "";
        state.SeedFrom = 0;
        Quiet(db);
        return new SeedReport(true, 0, "");
    }

    /// <summary>opهای کنارگذاشتهٔ روی دیسک (‎SyncStateRow.DeferredJson‎).</summary>
    public List<IncomingOp> LoadDeferred()
    {
        var raw = State().DeferredJson;
        if (string.IsNullOrWhiteSpace(raw)) return new();
        try { return JsonSerializer.Deserialize<List<IncomingOp>>(raw) ?? new(); }
        catch { return new(); }
    }

    /// <summary>متنِ ذخیرهٔ opهای کنارگذاشته — خالی یعنی هیچ.</summary>
    public static string DeferredText(IReadOnlyCollection<IncomingOp> ops) =>
        ops.Count == 0 ? "" : JsonSerializer.Serialize(ops);

    /// <summary>نسخهٔ بذرِ ترمیم — بالا بردنش یعنی هر دفتر یک بار دیگر کامل می‌رود.</summary>
    public const int RepairVersion = 1;

    private static int SeedTable(PumpDbContext db, TableInfo t, int batch, long seedFrom = 0)
    {
        var repair = seedFrom > 0;
        //  ⛔ بذرِ عادی: ردیف‌هایی که هنوز <b>opِ insert</b> ندارند — نه «هیچ opی».
        //  ردیفی که پیش از بذر فقط ویرایش شده بود (opِ ‎update‎ داشت) با قاعدهٔ قبلی
        //  هرگز کامل نمی‌رفت و روی کامپیوترِ دوم نیمه و بی‌پدر می‌نشست (۱۴۰۵/۰۷/۲۰).
        //  ⛔ بذرِ ترمیم: فقط ردیف‌های <b>همین دفتر</b> (opِ محلی دارند) — ردیفی که از
        //  کامپیوترِ دیگر رسیده op ندارد و از این‌جا دوباره فرستاده نمی‌شود.
        var where = repair
            ? $"AND \"SyncUid\" IN (SELECT \"RowUid\" FROM \"SyncOps\" WHERE \"TableName\" = $t) " +
              $"AND \"SyncUid\" NOT IN (SELECT \"RowUid\" FROM \"SyncOps\" WHERE \"TableName\" = $t AND \"OpType\" = 'insert' AND \"ClientTs\" >= $from) "
            : $"AND \"SyncUid\" NOT IN (SELECT \"RowUid\" FROM \"SyncOps\" WHERE \"TableName\" = $t AND \"OpType\" = 'insert') ";
        var rows = ReadRows(db,
            $"SELECT * FROM \"{t.Table}\" WHERE \"SyncUid\" IS NOT NULL AND \"SyncUid\" <> '' " +
            where +
            $"ORDER BY \"Id\" LIMIT {Math.Clamp(batch, 1, 2000)};",
            ("$t", t.Entity), ("$from", seedFrom));
        var fkProps = t.Fks.Select(f => f.Property).ToHashSet(StringComparer.Ordinal);

        var now = AppClock.UnixMs;
        var made = 0;
        foreach (var row in rows)
        {
            if (!row.TryGetValue("SyncUid", out var uidRaw) || uidRaw is not string uid || uid.Length == 0) continue;

            var fields = new SortedDictionary<string, object?>(StringComparer.Ordinal);
            foreach (var col in t.Columns)
            {
                if (col.Name is "Id" or "SyncUid") continue;
                if (!row.TryGetValue(col.Column, out var v)) continue;
                //  ⛔ در ترمیم، پیوندِ تهی فرستاده نمی‌شود: ردیفی که این‌جا (به‌خاطرِ همان
                //  باگ) بی‌پدر مانده، نباید پیوندِ درستِ کامپیوترِ دیگر را روی سرور پاک کند.
                if (repair && fkProps.Contains(col.Name) && (v is null || v is DBNull)) continue;
                fields[col.Name] = OpLog.Plain(FromDb(v, col.Clr));
            }

            var json = JsonSerializer.Serialize(fields);
            db.SyncOps.Add(new SyncOp
            {
                OpId = Ulid.New(now),
                TableName = t.Entity,
                RowUid = uid,
                OpType = "insert",
                FieldsJson = json,
                Hash = OpLog.HashOf(t.Entity, uid, "insert", json),
                ClientTs = now,
                SchemaVersion = OpLog.SchemaVersion,
            });
            made++;
        }
        return made;
    }

    // ── opهای رسیده ────────────────────────────────────────────────────

    /// <summary>
    /// opهای دستگاه‌های دیگر را می‌نشاند — <b>به ترتیب</b>، و هر کدام جدا.
    ///
    /// ⛔ یک opِ خراب کلِ دسته را نمی‌خواباند: هر کدام تنها است و شکستش
    /// شمرده می‌شود. وگرنه یک ردیفِ ناجور، همگام‌سازی را برای همیشه
    /// می‌ایستاند.
    /// </summary>
    /// <param name="cursor">
    /// مکان‌نمای گرفتن <b>پیش از</b> همین دسته. ⛔ شورا د۱: opِ رفته‌ای که شماره‌اش از این
    /// بزرگ‌تر است هنوز «همین حالا رفته» شمرده می‌شود — هر چند دور یا بسته و باز شدن
    /// گذشته باشد. پیش‌فرض (‎long.MaxValue‎) یعنی «هیچ»، همان رفتارِ آوردنِ فایل.
    /// </param>
    public ApplyReport ApplyIncoming(IReadOnlyList<IncomingOp> ops, long cursor = long.MaxValue)
    {
        if (ops.Count == 0) return new ApplyReport(0, 0, 0, "");

        using var db = _dbf.Create();
        var map = DataTables(db).ToDictionary(x => Norm(x.Entity), x => x, StringComparer.Ordinal);
        var now = AppClock.UtcNow;
        int applied = 0, skipped = 0, failed = 0;
        var why = "";

        //  ⚠️ opی که پدرش هنوز نرسیده کنار گذاشته و پس از بقیهٔ دسته دوباره
        //  امتحان می‌شود — تا وقتی پیشرفتی هست (عکسِ سرور ترتیبِ جدول ندارد).
        var pending = new List<(IncomingOp Op, TableInfo T)>();
        foreach (var op in ops)
        {
            if (!map.TryGetValue(Norm(op.Table), out var t) || op.RowUid.Length == 0) { skipped++; continue; }
            pending.Add((op, t));
        }

        //  ⛔ شورا ب۱ — تعارض‌ها دیده و نگه داشته می‌شوند، نه «آخرین نوشتن» بی‌صدا
        // Read conflicts, apply this page and reconcile the local queue in
        // one SQLite transaction. Missing parents still use the deferred path.
        using var page = db.Database.BeginTransaction();
        var cx = new ConflictCtx(db, pending.Select(p => (p.T.Entity, p.Op.RowUid)), cursor, now);

        var missing = new Dictionary<string, string>(StringComparer.Ordinal);
        var failedOps = new List<IncomingOp>();
        var touchedDebt = new HashSet<string>(StringComparer.Ordinal);
        while (pending.Count > 0)
        {
            var later = new List<(IncomingOp Op, TableInfo T)>();
            var progress = false;
            foreach (var (op, t) in pending)
            {
                try
                {
                    if (ApplyOne(db, t, op, now, cx))
                    {
                        applied++;
                        if (t.Entity == nameof(DebtRow) && op.Type != "delete") touchedDebt.Add(op.RowUid);
                    }
                    else skipped++;
                    progress = true;
                }
                catch (MissingParentException mp)
                {
                    later.Add((op, t));
                    missing[op.OpId + "|" + op.RowUid] = $"{t.Entity}: {mp.Parent} نرسیده";
                }
                catch (Exception ex)
                {
                    failed++;
                    failedOps.Add(op);
                    progress = true;
                    //  ⚠️ پیامِ خام به کاربر نمی‌رسد؛ فقط نوعش، برای «جزئیات»
                    why = $"{t.Entity}: {ex.GetType().Name}";
                }
            }
            if (!progress || later.Count == pending.Count) { pending = later; break; }
            pending = later;
        }
        foreach (var (op, _) in pending)
        {
            failed++;
            failedOps.Add(op);
            why = missing.GetValueOrDefault(op.OpId + "|" + op.RowUid, why);
        }

        cx.Save();
        RenormalizeDebtRows(db, touchedDebt);
        page.Commit();
        Conflicts += cx.Made;
        if (applied > 0) PumpDbContext.Bump();
        return new ApplyReport(applied, skipped, failed, why) { FailedOps = failedOps, Conflicts = cx.Made };
    }

    /// <summary>
    /// ⛔ شورا د۲ — «برد» و «الباقی»ِ ردیفی که op به آن رسید، از روی خودِ ردیف (همان
    /// <see cref="DebtCalculationService.Normalize"/>ِ صفحهٔ حساب). وقتی یک فیلدِ ورودی
    /// (مثلاً «رسید») از کامپیوترِ دیگر برنده می‌شود و عددِ مشتقِ همان op از رسیدِ ما
    /// حساب شده بود، دو کامپیوتر تا دورِ شبانهٔ برابری دو «الباقی» داشتند. عددِ مشتق
    /// تابعِ ورودی‌هاست، پس هر کامپیوتر خودش آن را از ورودی‌های نشسته می‌سازد — بی op،
    /// چون هر کامپیوتر همین کار را می‌کند. ورودی‌ها (لیتر، فی، رسید) دست نمی‌خورند.
    /// </summary>
    private static void RenormalizeDebtRows(PumpDbContext db, IReadOnlyCollection<string> uids)
    {
        if (uids.Count == 0) return;
        var any = false;
        foreach (var chunk in uids.Chunk(500))
            foreach (var r in db.DebtRows.Where(x => x.SyncUid != null && chunk.Contains(x.SyncUid)).ToList())
                any |= DebtCalculationService.Normalize(r);
        if (any) Quiet(db);
    }

    private static bool ApplyOne(PumpDbContext db, TableInfo t, IncomingOp op, DateTime now, ConflictCtx? cx = null)
    {
        var id = ScalarLong(db, $"SELECT \"Id\" FROM \"{t.Table}\" WHERE \"SyncUid\" = $u LIMIT 1;", ("$u", op.RowUid));

        if (op.Type == "delete")
        {
            if (id is null) return false;
            Exec(db, $"UPDATE \"{t.Table}\" SET \"DeletedAt\" = {{0}}, \"UpdatedAt\" = {{1}} WHERE \"Id\" = {{2}};",
                 DbTime(now), DbTime(now), id.Value);
            return true;
        }

        //  ⛔ کلیدِ خارجی ⇒ عددِ <b>همین</b> کامپیوتر، از شناسهٔ سراسریِ پدر
        //  (`<ستون>@`). opِ کهنه‌ای که آن را ندارد همان عدد را می‌گیرد.
        var parents = ResolveParents(db, t, op);

        if (id is null)
        {
            //  ردیفِ تازه از دستگاهِ دیگر
            var cols = new List<string> { "\"SyncUid\"", "\"CreatedAt\"", "\"UpdatedAt\"" };
            var marks = new List<string>();
            var ins = new List<object?> { op.RowUid, DbTime(now), DbTime(now) };
            for (var i = 0; i < 3; i++) marks.Add("{" + i + "}");

            if (op.Fields.ValueKind == JsonValueKind.Object)
            {
                foreach (var f in op.Fields.EnumerateObject())
                {
                    var col = t.Columns.FirstOrDefault(c => string.Equals(c.Name, f.Name, StringComparison.Ordinal));
                    if (col is null || col.Name is "Id" or "SyncUid" or "CreatedAt" or "UpdatedAt") continue;
                    marks.Add("{" + ins.Count + "}");
                    cols.Add($"\"{col.Column}\"");
                    ins.Add(parents.TryGetValue(col.Name, out var pid) ? pid : Value(db, t, col, null, f.Value));
                }
            }

            //  ⛔ **ستونِ اجباری که در op نیامده، باید مقدارِ خالی بگیرد.**
            //  جدول‌های EF برای هر ویژگیِ غیرقابل‌تهی `NOT NULL` می‌سازند و
            //  هیچ پیش‌فرضی ندارند؛ بی این، هر ردیفِ تازه‌ای که از دستگاهِ
            //  دیگر می‌آمد با «NOT NULL constraint failed» رد می‌شد — یعنی
            //  ردیفی که روی یک گوشی ساخته شده هیچ‌وقت این‌جا نمی‌نشست.
            var have = new HashSet<string>(cols.Select(c => c.Trim('"')), StringComparer.Ordinal);
            foreach (var col in t.Columns)
            {
                if (col.Nullable || col.Name == "Id" || have.Contains(col.Column)) continue;
                marks.Add("{" + ins.Count + "}");
                cols.Add($"\"{col.Column}\"");
                ins.Add(Blank(col.Clr, now));
            }

            Exec(db, $"INSERT INTO \"{t.Table}\" ({string.Join(", ", cols)}) VALUES ({string.Join(", ", marks)});",
                 ins.ToArray());
            return true;
        }

        //  ویرایشی که هیچ ستونِ شناخته‌شده‌ای ندارد، چیزی برای نوشتن ندارد
        //  فیلدها ⇒ ستون‌های واقعیِ همین جدول. هر نامِ ناشناس نادیده می‌رود.
        var sets = new List<string>();
        var args = new List<object?>();
        if (op.Fields.ValueKind == JsonValueKind.Object)
        {
            foreach (var f in op.Fields.EnumerateObject())
            {
                var col = t.Columns.FirstOrDefault(c => string.Equals(c.Name, f.Name, StringComparison.Ordinal));
                if (col is null || col.Name is "Id" or "SyncUid") continue;
                //  ⛔ شورا ب۱: مالِ ما پس از این op به سرور رفته ⇒ همین‌جا می‌ماند (ردپا نگه داشته می‌شود)
                if (cx is not null && !cx.TakeRemote(t.Entity, op, col.Name, f.Value)) continue;

                var value = parents.TryGetValue(col.Name, out var pid) ? pid : Value(db, t, col, id, f.Value);
                sets.Add($"\"{col.Column}\" = {{{args.Count}}}");
                args.Add(value);
            }
        }

        if (sets.Count == 0) return false;

        //  ⚠️ **ویرایشِ پس از حذف، ردیف را زنده می‌کند** — همان قاعدهٔ بندِ
        //  ۲۰٫۴ی سرور. بی این، دو دستگاه می‌توانستند سرِ یک ردیف به دو حالِ
        //  جدا برسند.
        //  ⛔ مگر خودِ op از «DeletedAt» بگوید (حذفِ نرم با نوشتنِ همان ستون — تقسیمِ
        //  خرید روی مخزن‌ها، حذفِ مخزن، یادداشت؛ و «بارِ اول»): در ‎UPDATE‎ِ SQLite
        //  آخرین مقدارِ یک ستون برنده است، پس این ‎NULL‎ حذف را روی کامپیوترِ دیگر
        //  پس می‌گرفت (۱۴۰۵/۰۷/۲۸). مقدارِ خودِ op (یا ماندنِ مالِ ما) تصمیم است.
        if (!(op.Fields.ValueKind == JsonValueKind.Object && op.Fields.TryGetProperty("DeletedAt", out _)))
            sets.Add("\"DeletedAt\" = NULL");
        sets.Add($"\"UpdatedAt\" = {{{args.Count}}}");
        args.Add(DbTime(now));

        Exec(db, $"UPDATE \"{t.Table}\" SET {string.Join(", ", sets)} WHERE \"Id\" = {{{args.Count}}};",
             args.Append((object?)id.Value).ToArray());
        return true;
    }

    /// <summary>پدرِ یک op هنوز روی این کامپیوتر نیست — بعداً دوباره.</summary>
    private sealed class MissingParentException(string parent) : Exception(parent)
    {
        public string Parent { get; } = parent;
    }

    /// <summary>
    /// <c>&lt;ستون&gt;@</c> ⇒ <c>Id</c>ِ پدر روی همین کامپیوتر.
    /// ⛔ پدری که هنوز نرسیده هیچ‌وقت با عددِ حدسی نمی‌نشیند — ردیفی که به
    /// حسابِ اشتباه وصل شود از ردیفی که دیرتر برسد بدتر است.
    /// </summary>
    private static Dictionary<string, object?> ResolveParents(PumpDbContext db, TableInfo t, IncomingOp op)
    {
        var got = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (t.Fks.Count == 0 || op.Fields.ValueKind != JsonValueKind.Object) return got;
        foreach (var fk in t.Fks)
        {
            if (!op.Fields.TryGetProperty(Sidecar(fk.Property), out var v)) continue;
            if (v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } uid)
            {
                var pid = ScalarLong(db, $"SELECT \"Id\" FROM \"{fk.ParentTable}\" WHERE \"SyncUid\" = $u LIMIT 1;", ("$u", uid));
                if (pid is null) throw new MissingParentException(fk.ParentEntity);
                got[fk.Property] = pid.Value;
            }
            //  پدری نداشت (خالی، یا عددی که پدرش دیگر نیست): ستونِ تهی‌پذیر تهی
            //  می‌شود؛ ستونِ اجباری (مرزِ بازه، ۰) همان عددِ خودش را نگه می‌دارد
            else if (v.ValueKind == JsonValueKind.Null
                     && t.Columns.FirstOrDefault(c => c.Name == fk.Property) is { Nullable: true })
                got[fk.Property] = null;
        }
        return got;
    }

    /// <summary>
    /// مقدارِ یک فیلدِ رسیده، آمادهٔ نشستن در ستون.
    ///
    /// ⚠️ <c>{"$inc": n}</c> دلتا است (بندِ ۲۰٫۴): «مقدارِ تازه» نیست، بلکه
    /// «این‌قدر کم/زیاد شد». پس مقدارِ فعلی خوانده و جمع می‌شود.
    /// ⛔ جمعش در C# است، نه <c>CAST(... AS REAL)</c>ی SQLite — مبالغ متن
    /// ذخیره می‌شوند و شناور کردنشان برای حساب‌داری خطرناک است.
    /// </summary>
    private static object? Value(PumpDbContext db, TableInfo t, ColumnInfo col, long? id, JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("$inc", out var inc)
            && inc.ValueKind == JsonValueKind.Number)
        {
            var delta = inc.GetDecimal();
            var current = 0m;
            if (id is not null)
            {
                var raw = Scalar(db, $"SELECT \"{col.Column}\" FROM \"{t.Table}\" WHERE \"Id\" = {{0}};", id.Value);
                if (raw is string rs) decimal.TryParse(rs, NumberStyles.Any, CultureInfo.InvariantCulture, out current);
                else if (raw is long rl) current = rl;
                else if (raw is double rd) current = (decimal)rd;
            }
            var sum = current + delta;
            return col.Clr == typeof(decimal) || col.Clr == typeof(decimal?)
                ? sum.ToString(CultureInfo.InvariantCulture)
                : (object)(double)sum;
        }

        return Raw(v, col.Clr);
    }

    /// <summary>JSON ⇒ چیزی که SQLite می‌پذیرد، با نگاه به نوعِ خودِ ستون.</summary>
    private static object? Raw(JsonElement v, Type clr)
    {
        var bare = Nullable.GetUnderlyingType(clr) ?? clr;
        switch (v.ValueKind)
        {
            case JsonValueKind.Null or JsonValueKind.Undefined:
                return null;
            case JsonValueKind.True: return 1L;
            case JsonValueKind.False: return 0L;
            case JsonValueKind.Number:
                if (bare == typeof(decimal)) return v.GetDecimal().ToString(CultureInfo.InvariantCulture);
                if (bare == typeof(double) || bare == typeof(float)) return v.GetDouble();
                return v.TryGetInt64(out var n) ? n : v.GetDouble();
            case JsonValueKind.String:
                var s = v.GetString() ?? "";
                //  ⚠️ تاریخ به شکلی می‌رود که خودِ ارائه‌دهندهٔ SQLite
                //  می‌نویسد؛ وگرنه EF سرِ خواندن همان ردیف می‌شکست.
                if (bare == typeof(DateTime)
                    && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                    return DbTime(dt);
                return s;
            default:
                return v.GetRawText();
        }
    }

    /// <summary>
    /// مقدارِ «خالی» برای یک ستونِ اجباری که در op نیامده.
    ///
    /// ⚠️ عمداً خنثی است، نه حدسی: صفر، رشتهٔ خالی، و زمانِ همین حالا. اگر
    /// همان فیلد بعداً از دستگاهِ سازنده‌اش برسد، روی همین می‌نشیند.
    /// </summary>
    private static object? Blank(Type clr, DateTime now)
    {
        var bare = Nullable.GetUnderlyingType(clr) ?? clr;
        if (bare == typeof(string)) return "";
        if (bare == typeof(decimal)) return "0";
        if (bare == typeof(DateTime)) return DbTime(now);
        if (bare == typeof(double) || bare == typeof(float)) return 0d;
        if (bare == typeof(byte[])) return Array.Empty<byte>();
        if (bare == typeof(Guid)) return Guid.Empty.ToString("N");
        //  عدد، بولی و enum — همه در SQLite عددند
        return 0L;
    }

    /// <summary>همان شکلی که ارائه‌دهندهٔ SQLite تاریخ را می‌نویسد.</summary>
    private static string DbTime(DateTime t) =>
        (t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : t)
        .ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);

    /// <summary>مقدارِ خامِ دیتابیس ⇒ چیزی که <see cref="OpLog.Plain"/> بفهمد.</summary>
    private static object? FromDb(object? v, Type clr)
    {
        if (v is null || v is DBNull) return null;
        var bare = Nullable.GetUnderlyingType(clr) ?? clr;
        if (bare == typeof(bool) && v is long bl) return bl != 0;
        if (bare == typeof(DateTime) && v is string ds
            && DateTime.TryParse(ds, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dt))
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        return v;
    }

    /// <summary>نتیجهٔ بازگردانی از عکسِ سرور.</summary>
    public sealed record RestoreReport(int Applied, int Skipped, int Failed);

    /// <summary>
    /// ══ عکسِ سرور را روی دفترِ محلی می‌نشاند — بندِ ۲۰٫۵ ═══════════════════
    ///
    /// «گوشیِ نو / کامپیوترِ تازه»: یک بار همهٔ ردیف‌های زنده، و از آن پس
    /// فقط تغییرها.
    ///
    /// ⛔ <b>هیچ ردیفی پاک نمی‌شود.</b> آن‌چه روی سرور هست می‌نشیند یا
    /// به‌روز می‌شود؛ ردیفی که فقط این‌جاست دست نمی‌خورد. پاک کردنِ دفترِ
    /// محلی بر اساسِ «روی سرور نبود» یعنی یک بار خطای شبکه = دفترِ خالی.
    ///
    /// ⚠️ صدا زننده باید <b>پیش از</b> این یک پشتیبان گرفته باشد
    /// (<see cref="SyncBackup"/>) — این تابع خودش پشتیبان نمی‌گیرد، چون
    /// از دو جا صدا زده می‌شود و دو نسخهٔ پشتیبان بی‌جا بود.
    /// </summary>
    public RestoreReport RestoreSnapshot(JsonElement snapshot)
    {
        if (snapshot.ValueKind != JsonValueKind.Object) return new RestoreReport(0, 0, 0);

        var ops = new List<IncomingOp>();
        if (snapshot.TryGetProperty("tables", out var tables) && tables.ValueKind == JsonValueKind.Object)
        {
            foreach (var t in tables.EnumerateObject())
            {
                if (t.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var row in t.Value.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object) continue;
                    var uid = row.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String
                        ? i.GetString() ?? "" : "";
                    if (uid.Length == 0) continue;
                    if (!row.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) continue;
                    //  «update» هر دو کار را می‌کند: ردیفِ نبوده ساخته می‌شود
                    ops.Add(new IncomingOp("", t.Name, uid, "update", data.Clone(), 0));
                }
            }
        }

        var applied = ApplyIncoming(ops);
        if (snapshot.TryGetProperty("cursor", out var c) && c.ValueKind == JsonValueKind.Number
            && c.TryGetInt64(out var cursor) && cursor > 0)
            Update(x => x.Cursor = cursor);

        return new RestoreReport(applied.Applied, applied.Skipped, applied.Failed);
    }

    // ── نقشهٔ جدول‌ها ──────────────────────────────────────────────────

    /// <summary>یک ستون — نامِ ویژگی، نامِ ستون، نوعش، و این‌که تهی می‌پذیرد یا نه.</summary>
    public sealed record ColumnInfo(string Name, string Column, Type Clr, bool Nullable);

    /// <summary>یک جدولِ داده — نامِ موجودیت (که سرور می‌شناسد) و جدولِ واقعی.</summary>
    public sealed record TableInfo(string Entity, string Table, IReadOnlyList<ColumnInfo> Columns)
    {
        /// <summary>کلیدهای خارجیِ این جدول به جدول‌های همگام‌شدنیِ دیگر.</summary>
        public IReadOnlyList<FkInfo> Fks { get; init; } = Array.Empty<FkInfo>();
    }

    /// <summary>
    /// یک کلیدِ خارجی: ستونِ این جدول ⇒ <c>Id</c>ِ جدولِ پدر.
    ///
    /// ⛔ <b>عددِ <c>Id</c> مالِ همین کامپیوتر است</b> و روی کامپیوترِ دیگر
    /// به ردیفِ دیگری اشاره می‌کند. پس کنارِ هر کلیدِ خارجی، شناسهٔ سراسریِ
    /// پدر (<c>SyncUid</c>) با نامِ <c>&lt;ستون&gt;@</c> می‌رود و گیرنده آن را به
    /// عددِ خودش برمی‌گرداند (<see cref="Sidecar"/>).
    /// </summary>
    public sealed record FkInfo(string Property, string Column, string ParentEntity, string ParentTable);

    /// <summary>نامِ فیلدِ همراهِ یک کلیدِ خارجی — شناسهٔ سراسریِ پدر.</summary>
    public static string Sidecar(string property) => property + "@";

    /// <summary>
    /// جدول‌هایی که همگام می‌شوند — همان‌هایی که <see cref="OpLog.Local"/>
    /// کنارشان نگذاشته.
    /// </summary>
    public static IReadOnlyList<TableInfo> DataTables(PumpDbContext db)
    {
        var list = new List<TableInfo>();
        foreach (var et in db.Model.GetEntityTypes())
        {
            if (!typeof(EntityBase).IsAssignableFrom(et.ClrType)) continue;
            var name = et.ClrType.Name;
            if (OpLog.Local.Contains(name)) continue;
            var table = et.GetTableName();
            if (string.IsNullOrEmpty(table)) continue;

            var cols = new List<ColumnInfo>();
            foreach (var p in et.GetProperties())
            {
                var column = p.GetColumnName();
                if (string.IsNullOrEmpty(column)) continue;
                cols.Add(new ColumnInfo(p.Name, column, p.ClrType, p.IsNullable));
            }

            var fks = new List<FkInfo>();
            foreach (var fk in et.GetForeignKeys())
            {
                if (fk.Properties.Count != 1) continue;
                var parent = fk.PrincipalEntityType;
                if (!typeof(EntityBase).IsAssignableFrom(parent.ClrType) || OpLog.Local.Contains(parent.ClrType.Name)) continue;
                if (fk.PrincipalKey.Properties.Count != 1 || fk.PrincipalKey.Properties[0].Name != "Id") continue;
                var ptable = parent.GetTableName();
                var column = fk.Properties[0].GetColumnName();
                if (string.IsNullOrEmpty(ptable) || string.IsNullOrEmpty(column)) continue;
                fks.Add(new FkInfo(fk.Properties[0].Name, column, parent.ClrType.Name, ptable));
            }
            foreach (var soft in OpLog.SoftParents)
            {
                if (soft.Entity != name || fks.Any(x => x.Property == soft.Property)) continue;
                var parent = db.Model.GetEntityTypes().FirstOrDefault(x => x.ClrType.Name == soft.Parent);
                var column = et.FindProperty(soft.Property)?.GetColumnName();
                var ptable = parent?.GetTableName();
                if (string.IsNullOrEmpty(column) || string.IsNullOrEmpty(ptable)) continue;
                fks.Add(new FkInfo(soft.Property, column, soft.Parent, ptable));
            }
            list.Add(new TableInfo(name, table, cols) { Fks = fks });
        }
        //  ⛔ پدر پیش از فرزند (`OpLog.Rank`)، بعد الفبایی — ترتیبِ «بارِ اول»
        var rank = OpLog.Rank(db.Model);
        return list.OrderBy(x => rank.GetValueOrDefault(x.Entity))
                   .ThenBy(x => x.Entity, StringComparer.Ordinal).ToList();
    }

    /// <summary>همان قاعدهٔ <c>normName</c>ِ سرور — حروفِ کوچک، بی جداکننده.</summary>
    public static string Norm(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s)
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    // ── SQLِ خام ───────────────────────────────────────────────────────

    /// <summary>
    /// ⛔ **از درِ خودِ اتصال، نه `ExecuteSqlRaw`.** EF برای پارامترِ خام نوعِ
    /// ستون را از نوعِ مقدار می‌سازد و برای <see cref="DBNull"/> هیچ نگاشتی
    /// ندارد («no store type mapping for DBNull»). یعنی هر ردیفِ رسیده‌ای که
    /// حتی یک فیلدِ خالی داشت — تقریباً همه — روی کامپیوترِ دوم رد می‌شد و
    /// دفترِ او خالی می‌ماند. سنجهٔ `tensync` (دو کامپیوتر، سرورِ واقعی) گرفتش.
    /// </summary>
    private static void Exec(PumpDbContext db, string sql, params object?[] args)
    {
        var text = sql;
        for (var i = args.Length - 1; i >= 0; i--) text = text.Replace("{" + i + "}", "$a" + i);
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = text;
            for (var i = 0; i < args.Length; i++) Add(cmd, "$a" + i, args[i]);
            cmd.ExecuteNonQuery();
        }
        finally { if (opened) cmd.Connection.Close(); }
    }

    private static object? Scalar(PumpDbContext db, string sql, params object?[] args)
    {
        //  ⚠️ `ExecuteSqlRaw` مقدار برنمی‌گرداند، پس این یکی از درِ خودِ
        //  اتصال می‌رود — همان الگوی `PumpDbFactory`.
        var text = sql;
        for (var i = 0; i < args.Length; i++) text = text.Replace("{" + i + "}", "$a" + i);
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = text;
            for (var i = 0; i < args.Length; i++) Add(cmd, "$a" + i, args[i]);
            var v = cmd.ExecuteScalar();
            return v is DBNull ? null : v;
        }
        finally { if (opened) cmd.Connection.Close(); }
    }

    private static long? ScalarLong(PumpDbContext db, string sql, params (string Name, object? Value)[] args)
    {
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = sql;
            foreach (var (name, value) in args) Add(cmd, name, value);
            var v = cmd.ExecuteScalar();
            if (v is null || v is DBNull) return null;
            return Convert.ToInt64(v, CultureInfo.InvariantCulture);
        }
        finally { if (opened) cmd.Connection.Close(); }
    }

    private static List<Dictionary<string, object?>> ReadRows(
        PumpDbContext db, string sql, params (string Name, object? Value)[] args)
    {
        var rows = new List<Dictionary<string, object?>>();
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        var opened = cmd.Connection!.State != System.Data.ConnectionState.Open;
        if (opened) cmd.Connection.Open();
        try
        {
            cmd.CommandText = sql;
            foreach (var (name, value) in args) Add(cmd, name, value);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var i = 0; i < r.FieldCount; i++)
                    row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                rows.Add(row);
            }
        }
        finally { if (opened) cmd.Connection.Close(); }
        return rows;
    }

    private static void Add(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }
}
