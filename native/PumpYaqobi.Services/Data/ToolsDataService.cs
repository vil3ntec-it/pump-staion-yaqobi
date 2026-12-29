using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Domain;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ══ ابزارهای «فقط نگاه» و دفترهای کوچکشان ══════════════════════════════════
/// خوراکِ چهار بخشی که هیچ‌کدام دفترِ تازه‌ای نمی‌سازند و همه‌شان خلاصهٔ ثبت‌های
/// موجودند: قرض‌های کهنه، کمبودیِ کارمندان، تاریخچهٔ نرخ و گزارشِ ماهانه —
/// به‌علاوهٔ دو دفترِ کوچکی که خودشان می‌نویسند: تخلیهٔ تانکر و تسویهٔ کمبودی.
///
/// ⚠️ هیچ‌کدام از این‌ها به حسابِ کسی دست نمی‌زنند. اگر روزی عددی این‌جا با
/// بخشِ خودش فرق کرد، اشتباه از این‌جاست نه از آن‌جا.
/// </summary>
public sealed partial class ToolsDataService
{
    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;
    private readonly TrashService _trash;
    private readonly AgingService _aging;
    private readonly MembershipService _member;
    private readonly DebtSummaryService _summary;
    private readonly StaffShortService _staff;
    private readonly MonthReportService _month;

    public ToolsDataService(PumpDbFactory dbf, PermissionService perm, TrashService trash,
                            AgingService aging, StaffShortService staff, MonthReportService month,
                            MembershipService member, DebtSummaryService summary)
    {
        _dbf = dbf; _perm = perm; _trash = trash; _aging = aging; _staff = staff; _month = month;
        _member = member; _summary = summary;
    }

    // ── قرض‌های کهنه ────────────────────────────────────────────────────────
    /// <summary>
    /// همهٔ قرض‌داران با همهٔ حساب‌ها و ردیف‌هایشان، سنجیده با تاریخِ امروز.
    ///
    /// ⚠️ ردیف‌ها لازم‌اند و کنار گذاشته نمی‌شوند: هم الباقی از آن‌ها می‌آید و
    /// هم «چند روز بی‌حرکت» از تاریخِ آخرین ردیف.
    /// </summary>
    public async Task<List<AgingRow>> AgingAsync(AgingFilter filter, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        var people = await LoadSummarisedAsync(ct);
        return _aging.Rows(people, filter, Shamsi.Today());
    }

    /// <summary>
    /// ══ همان سه بخش، بی خواندنِ حتی یک ردیف ═══════════════════════════════
    ///
    /// «قرض‌های کهنه» و «خلاصهٔ قرض‌داران» هر دو ‎LoadDebtorsAsync‎ را صدا
    /// می‌زدند، یعنی **همهٔ ردیف‌های همهٔ حساب‌ها** را می‌خواندند. سنجش نشان داد
    /// ۱٬۹۰۲ و ۱٬۸۹۸ میلی‌ثانیه.
    ///
    /// ولی هیچ‌کدام به خودِ ردیف‌ها کاری ندارند. آن‌ها فقط سه چیز می‌خواهند:
    ///
    ///   ۱) جمع‌های هر حساب — که ‎AccountTotals‎ از ردیف‌ها می‌سازد،
    ///   ۲) تازه‌ترین تاریخ (برای «چند روز بی‌حرکت»)،
    ///   ۳) قدیمی‌ترین تاریخ (برای «مدت عضویت» در همان ردیف).
    ///
    /// هر سه را خودِ دیتابیس با ‎SUM‎/‎MIN‎/‎MAX‎ می‌دهد. بعد به ازای هر حساب
    /// **دو ردیفِ ساختگی** گذاشته می‌شود که همان جمع‌ها و همان دو تاریخ را
    /// دارند، و از آن‌جا به بعد همان کدِ همیشگی کار می‌کند.
    ///
    /// ⚠️ چرا نتیجه مو‌به‌مو همان است — این را با خودِ ‎AccountTotals‎ سنجیدم:
    ///   • ‎.All‎ (که این دو بخش می‌خوانند) جمعِ پطرول و دیزل است، پس تفکیکِ
    ///     سوخت در آن حذف می‌شود و جمعِ ساده می‌ماند.
    ///   • ردیف‌های دفترِ تیل در ‎Liters/Rasid/RasidFuel/Albaqi/Bardagi‎ جمع
    ///     می‌شوند و ردیف‌های دفترِ پول فقط در ‎Rasid/Albaqi/Bardagi‎ — همان
    ///     تفکیکی که این‌جا هم با دو ‎SUM‎ی جدا نگه داشته شده.
    ///   • ستون‌های خودِ حساب (‎RasidFuelPetrol‎ و مانندِ آن) دست‌نخورده‌اند،
    ///     چون خودِ رکوردِ حساب کامل خوانده می‌شود.
    ///   • بیشینه/کمینهٔ تاریخ هم عیناً همان چیزی است که آن حلقه‌ها می‌گرفتند.
    ///
    /// یعنی هیچ محاسبه‌ای عوض نشد؛ فقط جمع‌زدن از حافظه به دیتابیس رفت.
    /// </summary>
    private async Task<List<Debtor>> LoadSummarisedAsync(CancellationToken ct)
    {
        await using var db = _dbf.Create();
        await db.Database.OpenConnectionAsync(ct);
        var connection = (Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection();
        using var snapshot = connection.BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);

        var people = await db.Debtors.AsNoTracking().Where(d => !d.IsNoInvoice)
                             .OrderBy(d => d.Name).ToListAsync(ct);
        if (people.Count == 0) return people;

        var byId = people.ToDictionary(p => p.Id);
        var byAccount = new Dictionary<long, DebtAccount>();
        foreach (var a in await db.DebtAccounts.AsNoTracking().ToListAsync(ct))
        {
            if (a.MainOfDebtorId is { } m && byId.TryGetValue(m, out var o1)) o1.MainAccount = a;
            else if (a.DebtorId is { } sid && byId.TryGetValue(sid, out var o2)) o2.SubAccounts.Add(a);
            else continue;
            byAccount[a.Id] = a;
        }

        // ══ چرا جمع در حافظه و نه ‎SUM‎ی خودِ SQL ═══════════════════════════
        //
        // اول با ‎GroupBy(...).Select(g => g.Sum(...))‎ نوشته شد و EF آن را
        // ترجمه نکرد: در SQLite جمعِ ستونِ ‎decimal‎ پشتیبانی نمی‌شود (اعشاری
        // آن‌جا متن ذخیره می‌شود). می‌شد با ‎CAST(... AS REAL)‎ دورش زد، ولی
        // در یک برنامهٔ حسابداری این یعنی ریسکِ تغییرِ خاموشِ عددها — و قرار
        // بود هیچ محاسبه‌ای عوض نشود.
        //
        // پس جمع همان‌جا که بود می‌ماند (‎decimal‎، دقیق)، ولی از دیتابیس فقط
        // **هشت ستونِ لازم** خوانده می‌شود، نه رکوردِ کاملِ ردیف با بیست‌وچند
        // ستون و ساختِ شیءِ موجودیت. همان کارِ قبلی، با کسری از هزینه.
        // Aging and both debt summaries use the same decimal rolls. The model
        // objects returned to the UI are always constructed afresh.
        var read = new ReadSnapshot(snapshot);
        var memo = _previousRolls;
        ct.ThrowIfCancellationRequested();
        var agg = memo != null && memo.Read.Matches(read)
            ? memo.Rolls : ReadRolls(snapshot, byAccount, ct);
        ct.ThrowIfCancellationRequested();
        // Keep only a single bounded result. A miss always uses this transaction.
        if (agg.Count <= 8192) _previousRolls = new(read, agg);

        foreach (var ((acc, money), v) in agg)
        {
            if (!byAccount.TryGetValue(acc, out var a)) continue;
            var list = money ? a.MoneyRows : a.FuelRows;

            list.Add(new DebtRow
            {
                Fuel = FuelType.Petrol,
                Liters = v.Liters, Rasid = v.Rasid, RasidFuel = v.RasidFuel,
                Albaqi = v.Albaqi, Bardagi = v.Bardagi,
                DateKey = v.First, DateShamsi = Shamsi.FromKey(v.First),
            });
            if (v.Last != v.First)
                list.Add(new DebtRow
                {
                    Fuel = FuelType.Petrol,
                    DateKey = v.Last, DateShamsi = Shamsi.FromKey(v.Last),
                });
        }

        return people;
    }

    /// <summary>جمع‌های یک دفترِ یک حساب — همان چیزی که ‎AccountTotals‎ می‌سازد.</summary>
    private struct Roll
    {
        public decimal Liters, Rasid, RasidFuel, Albaqi, Bardagi;
        public int First, Last;
    }

    private sealed record SummaryMemo(ReadSnapshot Read, Dictionary<(long Account, bool Money), Roll> Rolls);
    private volatile SummaryMemo? _previousRolls;

    private static Dictionary<(long Account, bool Money), Roll> ReadRolls(
        Microsoft.Data.Sqlite.SqliteTransaction snapshot, Dictionary<long, DebtAccount> accounts,
        CancellationToken ct)
    {
        var result = new Dictionary<(long Account, bool Money), Roll>();
        using var cmd = snapshot.Connection!.CreateCommand();
        cmd.Transaction = snapshot;
        cmd.CommandText = """
            SELECT FuelAccountId, MoneyAccountId, DateKey, Liters, Rasid, RasidFuel, Albaqi, Bardagi
            FROM DebtRows WHERE DeletedAt IS NULL
            """;
        using var rows = cmd.ExecuteReader();
        while (rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            var money = rows.IsDBNull(0);
            if (money && rows.IsDBNull(1)) continue;
            var account = rows.GetInt64(money ? 1 : 0);
            if (!accounts.ContainsKey(account)) continue;
            var key = (account, money);
            result.TryGetValue(key, out var v);
            v.Rasid += rows.GetDecimal(4);
            v.Albaqi += rows.GetDecimal(6);
            v.Bardagi += rows.GetDecimal(7);
            if (!money) { v.Liters += rows.GetDecimal(3); v.RasidFuel += rows.GetDecimal(5); }
            var date = rows.GetInt32(2);
            if (date > 0)
            {
                if (v.First == 0 || date < v.First) v.First = date;
                if (date > v.Last) v.Last = date;
            }
            result[key] = v;
        }
        return result;
    }

    // ── قرض‌های دسته‌جمعی و مدتِ عضویت ───────────────────────────────────────
    /// <summary>
    /// «⛽ قرض‌های دسته‌جمعی — واحد تیل» یا «💵 واحد پول» — هر قرض‌دار یک خط.
    /// همان دادهٔ «قرض‌های کهنه»، فقط بی صافیِ «الباقیِ مثبت» و با مدتِ عضویت.
    /// </summary>
    public async Task<List<DebtSummaryRow>> DebtSummaryAsync(bool money, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        var people = await LoadSummarisedAsync(ct);
        return _summary.Rows(people, money, Shamsi.Today());
    }

    /// <summary>
    /// ══ «⏳ مدت عضویت همه» — قدیمی‌ترین مشتری اول ═══════════════════════════
    ///
    /// سنجشِ کارایی این بخش را ۱٬۵۴۱ ms نشان داد و علتش روشن بود: مثلِ بقیه
    /// ‎LoadDebtorsAsync‎ را صدا می‌زد، یعنی **همهٔ ردیف‌های همهٔ حساب‌ها** را
    /// می‌خواند — ده‌ها هزار شیء — در حالی که از آن‌ها فقط یک چیز می‌خواهد:
    /// قدیمی‌ترین تاریخ.
    ///
    /// حالا فقط سه ستون خوانده می‌شود و کمینه به ازای هر حساب همین‌جا گرفته می‌شود.
    ///
    /// ⚠️ چرا نتیجه مو‌به‌مو همان است:
    ///   • ‎MembershipService.Row‎ از شخص فقط ‎FirstDate(p)‎ را می‌خواهد و
    ///     ‎FirstDate‎ کمینهٔ ‎Shamsi.Key‎ی ردیف‌هاست — و کمینهٔ یک مجموعه
    ///     برابرِ کمینهٔ کمینه‌های زیرمجموعه‌هایش است.
    ///   • کلید از ‎Shamsi.Key(DateShamsi)‎ی خودِ ردیف است — همان که مرجع
    ///     می‌زند — نه از ستونِ ‎DateKey‎ که در ردیف‌های کهنه صفر است.
    ///   • و متنِ تاریخ از همان کلید بازساخته می‌شود («۱۴۰۵۰۶۱۸» ⇒ «1405/6/18»)،
    ///     که هم ‎Shamsi.Key‎ و هم ‎Shamsi.ToDate‎ همان جواب را می‌دهند.
    ///
    /// یعنی هیچ منطقی عوض نشد؛ فقط راهِ رسیدن به همان عدد کوتاه شد.
    /// </summary>
    public async Task<List<MembershipRow>> MembershipAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();

        var people = await db.Debtors.AsNoTracking().Where(d => !d.IsNoInvoice)
                             .OrderBy(d => d.Name).ToListAsync(ct);
        if (people.Count == 0) return _member.Rows(people, Shamsi.Today());

        var byId = people.ToDictionary(p => p.Id);
        var owner = new Dictionary<long, Debtor>();          // حساب ⇦ صاحبش

        foreach (var a in await db.DebtAccounts.AsNoTracking().ToListAsync(ct))
        {
            if (a.MainOfDebtorId is { } m && byId.TryGetValue(m, out var o1)) { o1.MainAccount = a; owner[a.Id] = o1; }
            else if (a.DebtorId is { } sId && byId.TryGetValue(sId, out var o2)) { o2.SubAccounts.Add(a); owner[a.Id] = o2; }
        }

        // ⚠️ ‎MIN‎ی خودِ SQL این‌جا هم به کار نیامد: همان محدودیتی که در
        // ‎LoadSummarisedAsync‎ توضیح داده شد (‎GroupBy‎ روی SQLite با این
        // شکلِ کلیدِ دوتایی ترجمه نمی‌شود). ولی خواندنِ **دو ستون** به‌جای
        // رکوردِ کاملِ ردیف، خودش بیشترِ هزینه را برمی‌دارد.
        // ⛔ تاریخ از ‎DateShamsi‎ی خودِ ردیف حساب می‌شود، نه از ستونِ ‎DateKey‎
        // (۱۴۰۵/۰۷/۱۶): ردیف‌هایی که پیش از آمدنِ آن ستون ساخته شده‌اند (یا
        // راهی که کلید را ننوشته) ‎DateKey = 0‎ دارند و با صافیِ ‎DateKey > 0‎
        // بی‌صدا کنار می‌رفتند — همان «بعضی را حساب می‌کند و بعضی را نه».
        // مرجع (‎MembershipService.FirstDate‎) هم ‎Shamsi.Key(DateShamsi)‎ است.
        // ⛔ و ردیفی که هم حسابِ تیل دارد هم حسابِ پول در **هر دو** شمرده
        // می‌شود — ‎LoadFullAsync‎ هم آن را در هر دو دفتر می‌گذارد.
        var dates = db.DebtRows.AsNoTracking()
            .Where(r => r.DateShamsi != null && r.DateShamsi != "")
            .Select(r => new { r.FuelAccountId, r.MoneyAccountId, r.DateShamsi })
            .Distinct().AsAsyncEnumerable();

        var firsts = new Dictionary<long, int>();
        await foreach (var d in dates.WithCancellation(ct))
        {
            var k = Shamsi.Key(d.DateShamsi);
            if (k == 0) continue;
            if (d.FuelAccountId is { } f) Keep(f, k);
            if (d.MoneyAccountId is { } m && m != d.FuelAccountId) Keep(m, k);
        }

        void Keep(long id, int k)
        {
            if (!firsts.TryGetValue(id, out var cur) || k < cur) firsts[id] = k;
        }

        foreach (var (id, key) in firsts)
        {
            if (!owner.TryGetValue(id, out var p)) continue;
            var acc = p.MainAccount?.Id == id
                ? p.MainAccount
                : p.SubAccounts.FirstOrDefault(x => x.Id == id);
            acc?.FuelRows.Add(new DebtRow { DateKey = key, DateShamsi = Shamsi.FromKey(key) });
        }

        return _member.Rows(people, Shamsi.Today());
    }

    // ── کمبودی/اضافیِ کارمندان ─────────────────────────────────────────────
    public async Task<List<StaffShortRow>> StaffShortAsync(CancellationToken ct = default) =>
        (await StaffShortPeriodAsync(ProfitPeriod.All, ct)).Rows;

    /// <summary>
    /// ══ کمبودیِ یک دوره — جدولِ کارمندان و سهمِ هر ورق (۱۴۰۵/۰۷/۱۸) ══════════════
    /// ورق‌های همان ماه/سال (با ‎DateKey‎، در خودِ پرس‌وجو) و رسیدهای همان دوره
    /// (‎StaffShortService.SettleIn‎). «همه» همان جدولِ پیشین است.
    /// </summary>
    public async Task<(List<StaffShortRow> Rows, List<StaffShortLine> Lines, List<StaffShortSettle> Settles)>
        StaffShortPeriodAsync(ProfitPeriod period, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        return await Task.Run(() =>
        {
            using var db = _dbf.Create();
            db.Database.OpenConnection();
            var connection = (Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection();
            using var snapshot = connection.BeginTransaction(deferred: true);
            using var enlist = db.Database.UseTransaction(snapshot);
            var q = db.WaraqEntries.AsNoTracking();
            if (period.Keys is { } k) q = q.Where(w => w.DateKey >= k.Lo && w.DateKey <= k.Hi);
            var lines = new List<StaffShortLine>();
            // Preserve the old split query's order for equal balances and
            // name aliases. Never materialize the full transaction graph.
            var ids = q.OrderByDescending(w => w.DateKey).ThenBy(w => w.Id).Select(w => w.Id);
            foreach (var group in ids.AsEnumerable().Chunk(128))
            {
                ct.ThrowIfCancellationRequested();
                var pages = WaraqSummary.Read(snapshot, _staff.Calculator, group, 0, ct)
                    .ToDictionary(p => p.Entry.Id);
                foreach (var id in group)
                {
                    var page = pages[id];
                    foreach (var shift in page.Shifts)
                        if (_staff.Line(page.Entry, shift.Shift, shift.Totals) is { } line)
                            lines.Add(line);
                }
            }
            var settles = db.StaffShortSettles.AsNoTracking().OrderByDescending(s => s.Id)
                .AsEnumerable().Where(s => StaffShortService.SettleIn(s, period)).ToList();
            var rows = _staff.RowsFromLines(lines.Where(l => period.Contains(l.DateKey)), settles);
            return (rows, lines.OrderBy(l => l.DateKey).ThenBy(l => l.Kind).ToList(), settles);
        }, ct);
    }

    /// <summary>فروشِ هر کارمند و هر پایه در همان دوره (۳.۱.۲۶۸) — ‎WaraqService.SalesBy‎.</summary>
    public async Task<(List<SalesLine> ByWorker, List<SalesLine> ByPump)> SalesByPeriodAsync(
        ProfitPeriod period, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var q = db.WaraqEntries.AsNoTracking().Include(w => w.Shifts).ThenInclude(s => s.Pumps).AsQueryable();
        if (period.Keys is { } k) q = q.Where(w => w.DateKey >= k.Lo && w.DateKey <= k.Hi);
        return WaraqService.SalesBy(await q.ToListAsync(ct));
    }

    public async Task<List<StaffShortSettle>> SettlesAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.StaffShortSettles.AsNoTracking()
                       .OrderByDescending(s => s.Id).ToListAsync(ct);
    }

    /// <summary>ماه‌هایی که ورق یا رسیدِ کمبودی دارند — فقط کلیدها.</summary>
    public async Task<List<string>> StaffShortMonthsAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var keys = await db.WaraqEntries.AsNoTracking().Where(w => w.DateKey > 0)
                           .Select(w => w.DateKey).Distinct().ToListAsync(ct);
        var months = keys.Select(k => $"{k / 10000:0000}/{k / 100 % 100:00}").ToHashSet(StringComparer.Ordinal);
        foreach (var f in await db.StaffShortSettles.AsNoTracking().Select(s => s.ForMonth).ToListAsync(ct))
            if (!string.IsNullOrWhiteSpace(f)) months.Add(f!);
        return months.OrderByDescending(m => m, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// ثبتِ «رسیدِ کمبودی» یا «پرداختِ اضافی».
    ///
    /// مبلغِ بیشتر از باقی‌مانده پذیرفته نمی‌شود — همان مرزی که نسخهٔ وب پیش از
    /// ثبت می‌گذاشت. برگشتِ ‎false‎ یعنی مبلغ نامعتبر بود و چیزی نوشته نشد.
    /// </summary>
    public async Task<bool> SettleAsync(StaffShortRow row, StaffSettleKind kind, decimal amount,
                                        CancellationToken ct = default) =>
        await SettleForAsync(row, kind, amount, null, ct) is not null;

    /// <summary>
    /// همان ثبت، برای یک ماه (‎forMonth‎ «1405/07» یا خالی برای همه) — و خودِ رسیدِ ثبت‌شده
    /// برمی‌گردد تا همان لحظه چاپ شود. ‎null‎ یعنی مبلغ نامعتبر بود و چیزی نوشته نشد.
    /// </summary>
    public async Task<StaffShortSettle?> SettleForAsync(StaffShortRow row, StaffSettleKind kind, decimal amount,
                                                        string? forMonth, CancellationToken ct = default)
    {
        _perm.Require(Permission.ManagerOnly);
        var cap = kind == StaffSettleKind.Excess ? row.RemainExcess : row.RemainShort;
        var amt = TankDipService.JsRound(amount);
        if (amt <= 0m || amt > cap) return null;

        var today = Shamsi.Today();
        var settle = new StaffShortSettle
        {
            LegacyId = "ss" + AppClock.UniqueTicks().ToString("x"),
            NameKey = row.Key, Name = row.Name, Kind = kind, Amount = amt,
            DateShamsi = today, DateKey = Shamsi.Key(today), MonthKey = Shamsi.MonthKey(today),
            ForMonth = string.IsNullOrWhiteSpace(forMonth) ? null : forMonth,
            RemainBefore = cap,
        };
        await using var db = _dbf.Create();
        db.StaffShortSettles.Add(settle);
        await db.SaveChangesAsync(ct);
        return settle;
    }

    public async Task DeleteSettleAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ManagerOnly);
        await using var db = _dbf.Create();
        var row = await db.StaffShortSettles.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (row is null) return;
        await _trash.RememberAsync(db, "staffshort",
            (row.Name ?? "") + " — " + Shamsi.Money(row.Amount), row, ct);
        db.StaffShortSettles.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    // ── تخلیهٔ تانکر ───────────────────────────────────────────────────────
    public async Task<List<TankerUnload>> UnloadsAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.TankerUnloads.AsNoTracking()
                       .OrderByDescending(u => u.DateKey).ThenByDescending(u => u.Id)
                       .ToListAsync(ct);
    }

    /// <summary>
    /// ثبتِ یک تخلیه. بارنامه و تحویل هر دو لازم‌اند — همان شرطِ نسخهٔ وب،
    /// چون با یکی از این دو «کم‌آمد» بی‌معناست.
    /// </summary>
    public Task<TankerUnload?> AddUnloadAsync(FuelType fuel, decimal manifest, decimal actual,
                                                    string? driver, string? note,
                                                    CancellationToken ct = default) =>
        AddUnloadAsync(fuel, manifest, actual, driver, note, null, null, ct);

    /// <summary>همان، با پلاکِ تانکر و شرکتِ فروشنده (۳.۱.۲۶۸) — هر دو اختیاری.</summary>
    public async Task<TankerUnload?> AddUnloadAsync(FuelType fuel, decimal manifest, decimal actual,
                                                    string? driver, string? note,
                                                    string? plate, string? company,
                                                    CancellationToken ct = default)
    {
        _perm.Require(Permission.ManagerOnly);
        if (manifest <= 0m || actual <= 0m) return null;

        var today = Shamsi.Today();
        var u = new TankerUnload
        {
            Fuel = fuel, Manifest = manifest, Actual = actual, Driver = driver, Note = note,
            Plate = string.IsNullOrWhiteSpace(plate) ? null : plate.Trim(),
            Company = string.IsNullOrWhiteSpace(company) ? null : company.Trim(),
            DateShamsi = today, DateKey = Shamsi.Key(today), MonthKey = Shamsi.MonthKey(today),
        };
        await using var db = _dbf.Create();
        db.TankerUnloads.Add(u);
        await db.SaveChangesAsync(ct);
        return u;
    }

    // ── سنجشِ پایه‌ها با پیمانه (۳.۱.۲۶۸) ──────────────────────────────────
    public async Task<List<PumpCalibration>> CalibrationsAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.PumpCalibrations.AsNoTracking()
                       .OrderByDescending(c => c.DateKey).ThenByDescending(c => c.Id)
                       .ToListAsync(ct);
    }

    /// <summary>ثبتِ یک سنجش. پیمانه و شمارنده هر دو لازم‌اند؛ پایه از ۱ به بالا.</summary>
    public async Task<PumpCalibration?> AddCalibrationAsync(FuelType fuel, int pumpNum, decimal can, decimal meter,
                                                            string? note, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        if (pumpNum <= 0 || can <= 0m || meter <= 0m) return null;
        var today = Shamsi.Today();
        var c = new PumpCalibration
        {
            Fuel = fuel, PumpNum = pumpNum, CanLiters = can, MeterLiters = meter,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            DateShamsi = today, DateKey = Shamsi.Key(today),
        };
        await using var db = _dbf.Create();
        db.PumpCalibrations.Add(c);
        await db.SaveChangesAsync(ct);
        return c;
    }

    public async Task DeleteCalibrationAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ManagerOnly);
        await using var db = _dbf.Create();
        var row = await db.PumpCalibrations.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null) return;
        await _trash.RememberAsync(db, "calib",
            "پایهٔ " + Shamsi.Money(row.PumpNum) + ": " + Shamsi.Money(row.CanLiters) + " → " + Shamsi.Money(row.MeterLiters), row, ct);
        db.PumpCalibrations.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// خطای پایه به درصد: (شمارنده − پیمانه) ÷ پیمانه × ۱۰۰. مثبت یعنی پایه بیشتر از
    /// آن‌چه داده می‌شمارد (مشتری کم می‌گیرد)، منفی یعنی پمپ ضرر می‌کند.
    /// </summary>
    public static decimal CalibrationErrorPct(decimal can, decimal meter) =>
        can <= 0m ? 0m : Math.Round((meter - can) / can * 100m, 2, MidpointRounding.AwayFromZero);

    public async Task DeleteUnloadAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ManagerOnly);
        await using var db = _dbf.Create();
        var row = await db.TankerUnloads.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (row is null) return;
        await _trash.RememberAsync(db, "tanker",
            Shamsi.Money(row.Manifest) + " → " + Shamsi.Money(row.Actual), row, ct);
        db.TankerUnloads.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>حذفِ یک میله‌زنی — با خودش اصلاحِ دفترش هم برمی‌گردد،
    /// چون اصلاح روی همان رکورد نشسته (‎BookAdjust‎) نه در فهرستی جدا.</summary>
    public async Task DeleteDipAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ManagerOnly);
        await using var db = _dbf.Create();
        var row = await db.TankDips.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (row is null) return;
        await _trash.RememberAsync(db, "tankdip", Shamsi.Money(row.Measured) + " لیتر", row, ct);
        db.TankDips.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    // ── تاریخچهٔ نرخِ اتحادیه ───────────────────────────────────────────────
    /// <summary>تازه‌ترین اول — همان ترتیبی که نسخهٔ وب با ‎unshift‎ می‌ساخت.</summary>
    public const int RatePageSize = 128;

    // Id is the INTEGER PRIMARY KEY. Depending on the other indexes' stats,
    // SQLite may scan the sync index and sort all matching rows before LIMIT.
    // Use the table's rowid order for the all-fuel feed. Keep per-fuel lookups
    // on their own index and retain EF's active-row filter.
    private static IQueryable<RateHistoryEntry> OrderedRateSource(DbSet<RateHistoryEntry> rates) =>
        rates.FromSqlRaw("SELECT * FROM RateHistory NOT INDEXED").AsNoTracking();

    public async Task<(List<RateHistoryEntry> Rows, bool More)> RatePageAsync(
        long? anchor, bool newer, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var q = OrderedRateSource(db.RateHistory);
        if (anchor is long id) q = newer ? q.Where(r => r.Id > id) : q.Where(r => r.Id < id);
        var page = await (newer ? q.OrderBy(r => r.Id) : q.OrderByDescending(r => r.Id))
            .Take(RatePageSize + 1).ToListAsync(ct);
        var more = page.Count > RatePageSize;
        if (more) page.RemoveAt(RatePageSize);
        if (newer) page.Reverse();
        return (page, more);
    }

    // One ordered statement for the complete PDF, irrespective of the visible page.
    public void ForEachRate(string ledger, Action<RateHistoryEntry> emit)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        if (db.Database.GetDbConnection().DataSource != ledger)
            throw new InvalidOperationException("Ledger changed");
        foreach (var rate in OrderedRateSource(db.RateHistory).OrderByDescending(r => r.Id))
            emit(rate);
    }

    public async Task<List<RateHistoryEntry>> RateHistoryAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await OrderedRateSource(db.RateHistory)
                       .OrderByDescending(r => r.Id).ToListAsync(ct);
    }

    /// <summary>
    /// ثبتِ نرخِ تازه — فقط اگر واقعاً عوض شده باشد.
    ///
    /// ⚠️ نرخِ صفر و نرخِ برابر با آخرین ثبتِ همان سوخت نوشته نمی‌شوند، وگرنه
    /// هر بار ذخیرهٔ تنظیمات یک ردیفِ تکراری می‌ساخت و تاریخچه بی‌مصرف می‌شد.
    /// صفحه‌بندی روی نمایش انجام می‌شود و نرخ‌های قدیمی در دفتر می‌مانند.
    /// </summary>
    public async Task<bool> RecordRateAsync(FuelType fuel, decimal rate, CancellationToken ct = default)
    {
        _perm.Require(Permission.ManageSettings);
        if (!(rate > 0m)) return false;

        await using var db = _dbf.Create();
        var last = await db.RateHistory.AsNoTracking().Where(r => r.Fuel == fuel)
                           .OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
        if (last is not null && last.Rate == rate) return false;

        var today = Shamsi.Today();
        db.RateHistory.Add(new RateHistoryEntry
        {
            Fuel = fuel, Rate = rate,
            DateShamsi = today, DateKey = Shamsi.Key(today), MonthKey = Shamsi.MonthKey(today),
        });
        await db.SaveChangesAsync(ct);

        return true;
    }

    // ── گزارش ماهانه ───────────────────────────────────────────────────────
    /// <summary>همهٔ ثبت‌هایی که گزارشِ ماه از آن‌ها جمع می‌زند — یک‌بار خوانده می‌شوند.</summary>
    public Task<MonthReportSource> MonthSourceAsync(CancellationToken ct = default) =>
        ReadMonthAsync(false, ct);

    // SQLite's async reader can run synchronously. Do the statement scan off the UI thread.
    public Task<MonthReportSource> MonthlyStatementAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        return Task.Run(() => ReadMonthAsync(true, ct), ct);
    }

    // The month picker and both statement PDFs consume only monthly amounts.
    // Keep one decimal subtotal per key. Do not use the stored MonthKey (legacy
    // imports can disagree with DateShamsi), or SQLite's floating-point SUM.
    private readonly record struct CashLine(string? Date, decimal Amount, SafeEntryKind Kind, Currency Currency);

    private static IEnumerable<CashLine> CashTotals(IEnumerable<CashLine> rows, CancellationToken ct)
    {
        var totals = new Dictionary<(string, SafeEntryKind, Currency), CashLine>();
        string? previous = null;
        string month = MonthReportService.NoDate;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            if (row.Date != previous)
            {
                previous = row.Date;
                month = MonthReportService.MonthKeyOf(previous);
            }
            var key = (month, row.Kind, row.Currency);
            if (!totals.TryGetValue(key, out var sum))
                totals.Add(key, row.Currency == Currency.Usd ? row with { Amount = 0m } : row);
            else if (row.Currency != Currency.Usd)
                totals[key] = sum with { Amount = sum.Amount + row.Amount };
            // USD safe entries contribute a picker month but no AFN amount.
        }
        return totals.Values;
    }

    private async Task<MonthReportSource> ReadMonthAsync(bool statement, CancellationToken ct)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        await db.Database.OpenConnectionAsync(ct);
        using var snapshot = ((Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection())
            .BeginTransaction(deferred: true);
        using var enlist = db.Database.UseTransaction(snapshot);
        var cache = new DailyIndex();
        var shifts = statement ? cache.Read(snapshot, true, ct) : null;
        var expenses = statement ? cache.Read(snapshot, false, ct) : null;
        var source = new MonthReportSource(
            statement
                ? MonthReportService.MonthlyReports(shifts?.Select(t =>
                    new MonthReportService.ShiftLine(t.Date, t.Fuel, t.Terms == 0 ? null : t.Sale,
                        t.Money, t.Profit, null, null, null) { DayCount = t.Terms })
                    ?? db.Reports.AsNoTracking().Select(r =>
                    new MonthReportService.ShiftLine(r.DateShamsi, r.Fuel,
                        (decimal?)r.DayShift!.Sale, (decimal?)r.DayShift!.Money, (decimal?)r.DayShift!.Profit,
                        (decimal?)r.NightShift!.Sale, (decimal?)r.NightShift!.Money, (decimal?)r.NightShift!.Profit)), ct)
                : await db.Reports.AsNoTracking()
                    .Include(r => r.DayShift).Include(r => r.NightShift).ToListAsync(ct),
            statement
                ? CashTotals(expenses?.Select(e => new CashLine(e.Date, e.Money, default, Currency.Afn))
                    ?? db.Expenses.AsNoTracking().Select(e =>
                    new CashLine(e.DateShamsi, e.Amount, default, Currency.Afn)), ct)
                    .Select(e => new Expense { DateShamsi = e.Date, Amount = e.Amount }).ToList()
                : await db.Expenses.AsNoTracking().ToListAsync(ct),
            statement
                ? CashTotals(db.ExtraIncomes.AsNoTracking().Select(e =>
                    new CashLine(e.DateShamsi, e.Amount, default, Currency.Afn)), ct)
                    .Select(e => new ExtraIncome { DateShamsi = e.Date, Amount = e.Amount }).ToList()
                : await db.ExtraIncomes.AsNoTracking().ToListAsync(ct),
            statement
                ? MonthReportService.MonthlyPurchases(db.FuelPurchases.AsNoTracking().Select(p =>
                    new FuelPurchase { Fuel = p.Fuel, DateShamsi = p.DateShamsi,
                        Liters = p.Liters, TotalUsd = p.TotalUsd, TotalAfn = p.TotalAfn }), ct)
                : await db.FuelPurchases.AsNoTracking().ToListAsync(ct),
            await db.DebtQuickReceipts.AsNoTracking().ToListAsync(ct),
            statement
                ? CashTotals(db.SafeEntries.AsNoTracking().Select(e =>
                    new CashLine(e.DateShamsi, e.Amount, e.Kind, e.Currency)), ct)
                    .Select(e => new SafeEntry { DateShamsi = e.Date, Amount = e.Amount,
                        Currency = e.Currency, Kind = e.Kind }).ToList()
                : await db.SafeEntries.AsNoTracking().ToListAsync(ct),
            await db.TankerUnloads.AsNoTracking().ToListAsync(ct));
        cache.Publish(snapshot, ct);
        return source;
    }

    /// <summary>
    /// شورا چ۵ — همهٔ میله‌زنی‌ها برای «گزارشِ ماهانهٔ پمپ» (فقط‌خواندنی). جدا از
    /// <see cref="MonthSourceAsync"/> تا گزارشِ پایانِ ماه بارِ اضافه نگیرد: فقط با
    /// زدنِ همان دکمهٔ PDF خوانده می‌شود.
    /// </summary>
    public async Task<List<TankDip>> AllDipsAsync(CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.TankDips.AsNoTracking().ToListAsync(ct);
    }

    public List<string> MonthKeys(MonthReportSource s) => _month.AllKeys(s, Shamsi.Today());
    public MonthReport Month(MonthReportSource s, string key) => _month.Compute(s, key);
}
