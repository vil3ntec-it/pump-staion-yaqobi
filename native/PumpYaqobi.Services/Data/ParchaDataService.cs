using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// ورودیِ ‎saveShift‎ — دقیقاً همان کادرهایی که آن تابع از صفحه می‌خواند.
/// </summary>
public sealed record ShiftSaveRequest(
    FuelType Fuel, ShiftKind Kind, string DateShamsi,
    string Name, int PumpNum, decimal Start, decimal End, decimal Price,
    decimal Debt, decimal BoxProfitPer, decimal AvailMan, string Note,
    decimal BuyPerLiter, bool ForceNew, bool LowBase = false, decimal TestLiters = 0m,
    long? LoadedDieselShiftId = null);

/// <summary>نتیجهٔ ذخیره — پیامِ خطا همان پیامِ نسخهٔ وب است.</summary>
public sealed record ShiftSaveResult(
    bool Ok, string? Error, ParchaReport? Report, ShiftData? Shift, string? SrcKey);

/// <summary>
/// ══ پارچه‌ها ═══════════════════════════════════════════════════════════════
/// در نسخهٔ وب پارچهٔ پطرول در <c>DB.reports</c> و پارچهٔ دیزل در
/// <c>DB.shifts</c> بود — دو ساختارِ یکسان با دو نام. اینجا یک جدول است و
/// <see cref="ParchaReport.Fuel"/> جدایشان می‌کند؛ هیچ رفتاری عوض نشده.
/// </summary>
public sealed class ParchaDataService
{
    private readonly PumpDbFactory _dbf;
    private readonly PermissionService _perm;
    private readonly TrashService _trash;
    private readonly ParchaService _calc;
    private readonly ShiftWaraqSyncService? _waraqSync;
    private readonly Func<string> _today;

    /// <param name="today">
    /// «امروز» از بیرون داده می‌شود تا آزمونِ برابری بتواند همان روزی را
    /// بازپخش کند که دادهٔ طلایی در آن گرفته شده. در برنامهٔ واقعی همان
    /// <see cref="Shamsi.Today"/> است.
    /// </param>
    public ParchaDataService(PumpDbFactory dbf, PermissionService perm, TrashService trash,
                             ParchaService calc, ShiftWaraqSyncService? waraqSync = null,
                             Func<string>? today = null)
    { _dbf = dbf; _perm = perm; _trash = trash; _calc = calc; _waraqSync = waraqSync;
      _today = today ?? Shamsi.Today; }

    /// <summary>
    /// ‎getCurrentReport(fuel)‎ — **آخرین** پارچهٔ همان سوخت، نه پارچهٔ امروز.
    /// </summary>
    public async Task<ParchaReport?> CurrentAsync(FuelType fuel, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        if (await ReportCountAsync(db, fuel, firstOnly: true, ct) == 0) return null;
        return await db.Reports.AsNoTracking()
            .Include(r => r.DayShift).Include(r => r.NightShift)
            .Where(r => r.Fuel == fuel)
            .OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>شورا ث۱/ج۵: «هیچ پارچه‌ای ثبت شده؟» — برای چک‌لیستِ شروعِ سریع (فقط یک EXISTS).</summary>
    public async Task<bool> AnyShiftAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.ShiftDataSet.AnyAsync(ct);
    }

    /// <summary>
    /// ══ ‎saveShift(type, fuel)‎ — کلِ جریان، یک‌جا ═══════════════════════════
    ///
    ///  ۱. بررسی: نام لازم است؛ ختمِ پایه نباید کمتر از شروع باشد.
    ///  ۲. ‎shDate‎ = تاریخِ دستیِ کادرِ پارچه، وگرنه امروز.
    ///  ۳. پارچهٔ جاری = آخرین پارچهٔ همان سوخت (‎ensureReport‎ اگر نبود).
    ///  ۴. پارچهٔ **تازه** فقط در دو حالت باز می‌شود:
    ///       • پرچمِ «پارچهٔ جدید» بالا باشد (‎_forceNewParcha/_forceNewDiesel‎)
    ///       • تاریخِ پارچهٔ جاری با ‎shDate‎ فرق کند
    ///     در غیرِ این دو، همان پارچه به‌روز می‌شود — تا «ذخیره»ی دوباره
    ///     (ویرایش) ردیفِ دوتایی نسازد.
    ///  ۵. عددها با ‎CalcShift‎ حساب و روی خودِ رکورد نوشته می‌شوند، تا گزارشِ
    ///     کهنه همان عددِ آن روز را نشان دهد حتی اگر فیِ خرید بعداً عوض شود.
    ///  ۶. ‎syncShiftToWaraq‎ با ‎srcKey‎ی که به همین رکورد اشاره می‌کند.
    ///
    /// ⚠️ پرچمِ «پارچهٔ جدید» ورودیِ همین تابع است و برای هر (سوخت، شیفت) جدا
    /// نگه داشته می‌شود؛ پس «پارچهٔ جدیدِ روز» هرگز پارچهٔ شب یا سوختِ دیگر را
    /// دست نمی‌زند.
    /// </summary>
    public async Task<ShiftSaveResult> SaveShiftFlowAsync(ShiftSaveRequest req,
                                                          CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new ShiftSaveResult(false, "نام کارمند را وارد کنید", null, null, null);
        if (req.End < req.Start)
            return new ShiftSaveResult(false, "ختم پایه نمی‌تواند کمتر از شروع باشد", null, null, null);
        if (!ParchaService.TestValid(req.Start, req.End, req.TestLiters))
            return new ShiftSaveResult(false, "لیترِ آزمایشی نمی‌تواند منفی یا بیشتر از لیترِ همین پایه باشد", null, null, null);

        _perm.Require(Permission.EditData);

        var shDate = (req.DateShamsi ?? "").Trim();
        if (shDate.Length == 0) shDate = _today();

        var rep = req.Fuel == FuelType.Diesel
            ? await DieselTargetAsync(req, shDate, ct)
            : await PetrolTargetAsync(req, shDate, ct);

        var n = _calc.CalcShift(req.Start, req.End, req.Price, req.Debt,
                                req.BuyPerLiter, req.BoxProfitPer, req.TestLiters);

        var existing = req.Kind == ShiftKind.Day ? rep.DayShift : rep.NightShift;
        var shift = existing ?? new ShiftData();
        shift.Name = req.Name.Trim();
        shift.PumpNum = req.PumpNum;
        shift.Start = req.Start;
        shift.End = req.End;
        shift.TestLiters = req.TestLiters;
        shift.Price = req.Price;
        // ‎saveShift‎ عددِ **کادر** را می‌خواند، یعنی گردشدهٔ toFixed(1)
        shift.ProfitPer = n.ProfitPerBox;
        shift.BuyPerLiter = n.BuyPerLiter;
        shift.Sale = n.Sale;
        shift.Money = n.Money;
        shift.Debt = req.Debt;
        shift.Available = n.Available;
        shift.AvailMan = req.AvailMan;
        shift.Profit = n.Sale * n.ProfitPerBox;
        shift.Note = (req.Note ?? "").Trim();
        shift.SavedAt = shDate;

        rep.DateShamsi = shDate;
        await SaveShiftAsync(rep, req.Kind, shift, ct);
        if (req.Kind == ShiftKind.Day) rep.DayShift = shift; else rep.NightShift = shift;

        var srcKey = ShiftWaraqSyncService.SrcKeyOf(req.Fuel, rep, req.Kind);
        if (_waraqSync is not null)
            await _waraqSync.SyncSavedShiftAsync(req.Kind, shift, req.Fuel, srcKey, req.LowBase, ct);

        return new ShiftSaveResult(true, null, rep, shift, srcKey);
    }

    /// <summary>
    /// مسیرِ پطرول — گزارش‌محور (‎DB.reports‎):
    /// <code>
    /// let rep = ensureReport('petrol');            // اگر هیچ نبود، با تاریخِ *امروز*
    /// if (_forceNewParcha[type] || (rep.date &amp;&amp; rep.date !== shDate)) { …پارچهٔ تازه… }
    /// </code>
    ///
    /// ⚠️ ریزه‌کاری‌ای که به چشم نمی‌آید ولی در عدد پیداست: ‎ensureReport‎
    /// پارچه را با تاریخِ **امروز** می‌سازد، نه با تاریخی که کاربر نوشته. پس
    /// اگر اولین ذخیره با تاریخی جز امروز باشد، همان خطِ بعدی هم می‌گیرد و
    /// پارچهٔ **دوم** ساخته می‌شود. دادهٔ گرفته‌شده از خودِ نسخهٔ وب همین را
    /// نشان می‌دهد: پس از اولین ذخیره، شمارِ پارچه‌ها ۲ است نه ۱.
    /// </summary>
    private async Task<ParchaReport> PetrolTargetAsync(ShiftSaveRequest req, string shDate,
                                                       CancellationToken ct)
    {
        var rep = await CurrentAsync(req.Fuel, ct)
                  ?? await AddAsync(req.Fuel, _today(), ct);

        var repDate = (rep.DateShamsi ?? "").Trim();
        if (req.ForceNew || (repDate.Length > 0 && repDate != shDate))
            rep = await AddAsync(req.Fuel, shDate, ct);
        return rep;
    }

    /// <summary>
    /// مسیرِ دیزل — ردیف‌محور (‎DB.shifts‎):
    /// <code>
    /// const sameDay = DB.shifts.filter(s =&gt; s.fuel==='diesel' &amp;&amp; s.type===type &amp;&amp; s.date===shDate);
    /// let rec = (!_forceNewDiesel[type] &amp;&amp; sameDay.length) ? sameDay[sameDay.length-1] : null;
    /// </code>
    ///
    /// یعنی پارچهٔ دیزل با **همان تاریخ و همان شیفت** به‌روز می‌شود، هر جای
    /// فهرست که باشد — نه فقط اگر آخرین پارچه باشد. با پرچمِ «پارچهٔ جدید»
    /// ردیفِ تازه ثبت می‌شود، پس چند پارچهٔ دیزل در یک روز شدنی است.
    ///
    /// این‌جا هر پارچهٔ دیزل یک <see cref="ParchaReport"/> با یک خانهٔ پر است،
    /// پس «ردیفِ همان روز و همان شیفت» یعنی پارچه‌ای که خانهٔ همان شیفتش پر
    /// باشد.
    /// </summary>
    private async Task<ParchaReport> DieselTargetAsync(ShiftSaveRequest req, string shDate,
                                                       CancellationToken ct)
    {
        if (!req.ForceNew)
        {
            await using var db = _dbf.Create();
            var key = Shamsi.Key(shDate);
            var sameDay = await db.Reports.AsNoTracking()
                                  .Include(r => r.DayShift).Include(r => r.NightShift)
                                  .Where(r => r.Fuel == FuelType.Diesel && r.DateKey == key)
                                  .OrderBy(r => r.Id).ToListAsync(ct);
            // کارت خالی (۰) فقط گزارش خالی را پر می‌کند. تغییر تاریخ نباید
            // آخرین پایهٔ دیزل آن روز را به جای کارت تازه ویرایش کند.
            // فراخوان‌های بدون شناسه همان رفتار قبلی را دارند.
            if (req.LoadedDieselShiftId == 0)
            {
                if (sameDay.LastOrDefault() is { DayShiftId: null, NightShiftId: null } blank)
                    return blank;
            }
            else
            {
                var hit = sameDay.LastOrDefault(r =>
                    (req.Kind == ShiftKind.Day ? r.DayShift : r.NightShift) is { } shift
                    && (req.LoadedDieselShiftId is null || shift.Id == req.LoadedDieselShiftId));
                if (hit is not null) return hit;
            }
        }
        return await AddAsync(FuelType.Diesel, shDate, ct);
    }

    /// <summary>
    /// ══ آخرین پایهٔ ثبت‌شدهٔ همین سوخت (و همین شمارهٔ پایه) ═════════════════
    ///
    /// بزرگ‌ترین «ختمِ پایه»ی ثبت‌شده. با آن سنجیده می‌شود که شروعِ پایهٔ تازه
    /// کمتر از پایهٔ قبلی هست یا نه — خواستهٔ صاحب ریپو در ۱۴۰۵/۰۷/۰۶.
    ///
    /// ⚠️ شمارهٔ پایه اگر داده شود فقط همان پایه سنجیده می‌شود، چون هر پایه
    /// شمارندهٔ خودش را دارد و مقایسهٔ پایهٔ ۱ با پایهٔ ۳ بی‌معناست. شمارهٔ صفر
    /// («هنوز ننوشته») یعنی بزرگ‌ترینِ همان سوخت.
    ///
    /// ⚠️ «بزرگ‌ترین»، نه «آخرینِ ثبت‌شده»: کاربر می‌تواند پارچهٔ قدیمی را
    /// بعداً ویرایش کند و ترتیبِ ثبت با ترتیبِ زمان یکی نیست.
    /// </summary>
    public async Task<decimal> LastBaseAsync(FuelType fuel, int pumpNum,
                                             CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        // ⚠️ دو پرس‌وجوی ساده، نه یک ‎SelectMany‎ روی آرایهٔ دو ناوبری: آن یکی
        // را EF ترجمه نمی‌کند و همان لحظه به حافظه می‌افتد.
        var reps = db.Reports.AsNoTracking().Where(r => r.Fuel == fuel);
        var day = reps.Where(r => r.DayShift != null
                            && (pumpNum <= 0 || r.DayShift!.PumpNum == pumpNum))
                      .Select(r => r.DayShift!.End);
        var night = reps.Where(r => r.NightShift != null
                            && (pumpNum <= 0 || r.NightShift!.PumpNum == pumpNum))
                        .Select(r => r.NightShift!.End);
        decimal? max = null;
        foreach (var ends in new[] { day, night })
        {
            await foreach (var value in ends.AsAsyncEnumerable().WithCancellation(ct))
                if (max == null || value > max) max = value;
        }
        return max ?? 0m;
    }

    /// <summary>
    /// ══ «ختمِ شیفتِ قبلی» — زنجیرهٔ پایه به ترتیبِ زمان (۱۴۰۵/۰۷/۱۹) ═══════════
    ///
    /// گزارشِ صاحب ریپو: «اختلافِ شروع و ختم یک عددِ رندم نشان می‌دهد… پارچهٔ
    /// پاک‌شده… شروعِ بعدی باید از آخرین ختمِ معتبرِ <b>پیش از خودش</b> باشد.»
    ///
    /// ‎LastBaseAsync‎ <b>بزرگ‌ترین</b> ختمِ همهٔ پارچه‌ها را می‌داد — یعنی
    ///   • کارتی که پارچهٔ ذخیره‌شده‌اش دوباره باز شده با <b>ختمِ خودش</b> سنجیده
    ///     می‌شد («شروع از پایهٔ قبلی کمتر است»، در حالی که قبلی خودش بود)؛
    ///   • پارچهٔ تاریخِ گذشته با ختمِ <b>فردایش</b> سنجیده می‌شد؛
    ///   • یک ختمِ اشتباهِ بزرگ (تایپِ یک صفرِ اضافه) برای همیشه «پایهٔ قبلی» می‌ماند؛
    ///   • بی شمارهٔ پایه، ختمِ <b>پایهٔ دیگر</b> مرجع می‌شد.
    ///
    /// ⛔ حالا: همان شمارهٔ پایه (بی شماره ⇒ فقط شیفت‌های بی‌شماره)، و همان شیفتی
    /// که به ترتیبِ زمان <b>درست پیش از</b> این یکی است — ترتیب: تاریخ، بعد
    /// پارچه، و شبِ هر پارچه پس از روزِ همان. شیفتِ خودش هیچ‌وقت شمرده نمی‌شود،
    /// پارچهٔ پاک‌شده هم (صافیِ حذفِ نرم)، و ختمِ صفر (هنوز ننوشته) هم.
    /// </summary>
    /// <param name="reportId">پارچهٔ همین کارت؛ کارتِ تازه ⇒ ‎long.MaxValue‎ (پس از همهٔ پارچه‌های آن روز).</param>
    /// <param name="selfShiftId">شیفتِ خودِ کارت، اگر ذخیره شده — هرگز «قبلی» نیست.</param>
    public async Task<decimal?> PrevEndAsync(FuelType fuel, int pumpNum, int dateKey, long reportId,
                                             bool night, long selfShiftId = 0, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var reps = db.Reports.AsNoTracking().Where(r => r.Fuel == fuel && r.DateKey <= dateKey);
        if (await ReportCountAsync(db, fuel, firstOnly: true, ct) == 0) return null;
        var num = Math.Max(0, pumpNum);
        // An unknown (including blank) pump would otherwise probe both
        // shifts of every earlier report. Match Eligible's zero bucket.
        var shifts = db.ShiftDataSet.AsNoTracking();
        if (!(num > 0 ? await shifts.AnyAsync(s => s.PumpNum == num, ct)
                      : await shifts.AnyAsync(s => s.PumpNum <= 0, ct))) return null;
        // Walk the existing (Fuel, DateKey, rowid) index backwards. The first
        // eligible shift in (date, report, night-before-day) order is the same
        // predecessor as the former maximum over both complete shift lists.
        var candidates = reps
            .Where(r => r.DateKey < dateKey || r.Id < reportId || (night && r.Id == reportId))
            .Where(r => (r.DayShift != null && (num > 0 ? r.DayShift.PumpNum == num : r.DayShift.PumpNum <= 0))
                     || (r.NightShift != null && (num > 0 ? r.NightShift.PumpNum == num : r.NightShift.PumpNum <= 0)))
            .OrderByDescending(r => r.DateKey).ThenByDescending(r => r.Id)
            .Select(r => new
            {
                r.DateKey, r.Id,
                DayId = (long?)r.DayShift!.Id, DayPump = (int?)r.DayShift!.PumpNum, DayEnd = (decimal?)r.DayShift!.End,
                NightId = (long?)r.NightShift!.Id, NightPump = (int?)r.NightShift!.PumpNum, NightEnd = (decimal?)r.NightShift!.End
            });

        bool Eligible(long? id, int? pump, decimal? end) =>
            id.HasValue && id != selfShiftId && end > 0m && (num > 0 ? pump == num : pump <= 0);

        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(ct))
        {
            // On this same report only day can precede night. Never take the
            // current night, even when selfShiftId was omitted by the caller.
            if ((row.DateKey != dateKey || row.Id != reportId)
                && Eligible(row.NightId, row.NightPump, row.NightEnd)) return row.NightEnd;
            if (Eligible(row.DayId, row.DayPump, row.DayEnd)) return row.DayEnd;
        }
        return null;
    }

    /// <summary>
    /// ══ «ختمِ پایهٔ قبلی» برای یک ردیفِ ورق ═════════════════════════════════
    ///
    /// ردیفِ ورقی که از پارچه آمده (‎SrcKey‎ = ‎p-&lt;id&gt;-day‎) و نشانِ
    /// «شروعش جور نیست» دارد، باید بگوید **با چه چیزی** جور نیست. این همان
    /// زنجیرهٔ ‎BaseHistoryAsync‎ است: بزرگ‌ترین ختمِ همین شمارهٔ پایه و همین
    /// تیل، در پارچه‌های **پیش از** همین یکی (ترتیبِ تاریخ و بعد شناسه؛ و شبِ
    /// هر پارچه پس از روزِ همان).
    ///
    /// ⚠️ فقط یک ستون خوانده می‌شود و فقط برای ردیفِ نشان‌دار صدا زده می‌شود —
    /// ورقِ سالم هیچ پرس‌وجوی تازه‌ای ندارد.
    /// ⛔ مبلغ‌ها متن ذخیره می‌شوند، پس بزرگ‌ترین در C# گرفته می‌شود نه با ‎MAX‎.
    /// </summary>
    public async Task<decimal?> PrevEndForWaraqAsync(string? srcKey, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        if (string.IsNullOrWhiteSpace(srcKey)) return null;
        if (!SrcKeys.TryParseShift(srcKey, out var fuel, out var tok, out var night)) return null;
        var uid = tok.StartsWith('u') ? tok[1..] : null;
        long.TryParse(tok, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var byId);
        if (uid is null && byId == 0) return null;

        await using var db = _dbf.Create();
        var me = await db.Reports.AsNoTracking()
                         .Include(r => r.DayShift).Include(r => r.NightShift)
                         .FirstOrDefaultAsync(r => (uid != null ? r.SyncUid == uid : r.Id == byId) && r.Fuel == fuel, ct);
        var mine = night ? me?.NightShift : me?.DayShift;
        if (me is null || mine is null) return null;
        var num = mine.PumpNum;
        var dk = me.DateKey;

        //  ⛔ همان زنجیرهٔ ‎PrevEndAsync‎ِ کارتِ پارچه — دو قاعده یعنی روزی پارچه سبز است و ورق سرخ
        await db.DisposeAsync();
        return await PrevEndAsync(fuel, num, dk, me.Id, night, mine.Id, ct);
    }

    /// <summary>یک سطر از «تاریخچهٔ پایه‌ها» — شروع و ختمِ یک شیفت.</summary>
    public sealed record BaseHistoryRow(
        string DateShamsi, int DateKey, string DayName, int ReportNum, ShiftKind Kind,
        FuelType Fuel, string Name, int PumpNum, decimal Start, decimal End, bool Low);

    /// <summary>
    /// ══ تاریخچهٔ پایه‌ها ═══════════════════════════════════════════════════════
    ///
    /// خواستهٔ صاحب ریپو: «توی تاریخچهٔ پارچه‌ها همهٔ شروع و ختم‌ها، شب و روز،
    /// پشتِ سرِ هم ثبت بشود با اسمِ کارمند و تاریخ و شماره و چندشنبه است.»
    ///
    /// ⚠️ ترتیب از **قدیم به تازه** است، چون «ختمِ این، شروعِ پارچهٔ دیگر
    /// می‌شود» فقط در همین ترتیب خوانده می‌شود. و ستونِ ‎Low‎ همان سرخیِ ورق
    /// است: شروعی که از ختمِ **پایهٔ قبلیِ همان شماره** کمتر باشد.
    /// </summary>
    public async Task<List<BaseHistoryRow>> BaseHistoryAsync(FuelType fuel,
                                                             CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var reps = await db.Reports.AsNoTracking()
                           .Include(r => r.DayShift).Include(r => r.NightShift)
                           .Where(r => r.Fuel == fuel)
                           .OrderBy(r => r.DateKey).ThenBy(r => r.Id).ToListAsync(ct);

        var seen = new Dictionary<int, decimal>();        // شمارهٔ پایه ⇒ ختمِ شیفتِ پیشین (به ترتیبِ زمان)
        var outp = new List<BaseHistoryRow>();

        foreach (var r in reps)
            foreach (var (kind, sh) in new[] { (ShiftKind.Day, r.DayShift), (ShiftKind.Night, r.NightShift) })
            {
                if (sh is null) continue;
                var date = sh.SavedAt ?? r.DateShamsi ?? "";
                var low = seen.TryGetValue(sh.PumpNum, out var prev) && sh.Start < prev;
                outp.Add(new BaseHistoryRow(
                    date, Shamsi.Key(date),
                    Shamsi.ToDate(date) is DateTime dt ? Shamsi.DayName(dt) : "",
                    r.ReportNum, kind, fuel, sh.Name ?? "", sh.PumpNum,
                    sh.Start, sh.End, low));
                //  ⛔ ختمِ همین شیفت، نه بزرگ‌ترینِ تا این‌جا — همان ‎PrevEndAsync‎
                if (sh.End > 0m) seen[sh.PumpNum] = sh.End;
            }

        return outp;
    }

    /// <summary>یک پارچه با هر دو شیفتش — بی ردیابی.</summary>
    public async Task<ParchaReport?> LoadReportAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await db.Reports.AsNoTracking().Include(r => r.DayShift).Include(r => r.NightShift)
                       .FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public const int LogPageSize = 32;

    // Only for the interactive report cards. Export, posting and shift
    // reconciliation still operate on the complete book.
    public (List<ParchaReport> Rows, bool More) ReadLogPage(FuelType fuel, string filter,
        LedgerCursor? anchor, bool newer, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        using var db = _dbf.Create();
        var q = db.Reports.AsNoTracking().Include(r => r.DayShift).Include(r => r.NightShift)
            .Where(r => r.Fuel == fuel);
        if (filter.Length != 0)
            q = q.Where(r => r.DateShamsi.Contains(filter));
        return DatedPage.Read(db, q, anchor is { } a ? (a.DateKey, a.Id) : null,
            LogPageSize, !newer, newer, ct);
    }

    public async Task<List<ParchaReport>> ListAsync(FuelType fuel, string? monthKey,
                                                    CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var q = db.Reports.AsNoTracking()
            .Include(r => r.DayShift).Include(r => r.NightShift)
            .Where(r => r.Fuel == fuel);
        if (!string.IsNullOrWhiteSpace(monthKey))
        {
            var from = Shamsi.Key(monthKey + "/01");
            var to = from + 99;
            q = q.Where(r => r.DateKey >= from && r.DateKey <= to);
        }
        return await q.OrderBy(r => r.DateKey).ThenBy(r => r.Id).ToListAsync(ct);
    }

    /// <summary>
    /// شمارِ پارچه‌های یک سوخت — برای کادرِ کوچکِ «📑 گزارش‌ها» زیرِ پارچه‌ها.
    /// ⚠️ فقط یک ‎COUNT‎: فهرستِ کامل تنها وقتی خوانده می‌شود که صفحهٔ گزارش‌ها
    /// باز شود (قاعدهٔ «برای یک عدد، همهٔ ردیف‌ها را نخوان»).
    /// </summary>
    public async Task<int> CountAsync(FuelType fuel, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        return await ReportCountAsync(db, fuel, firstOnly: false, ct);
    }

    // Cold entry can call this for the two cards and the report counter.
    // Use the existing SQLite Fuel index. Match the Reports soft-delete
    // filter and integer enum mapping in PumpDbContext exactly.
    private static async Task<int> ReportCountAsync(Persistence.PumpDbContext db, FuelType fuel,
                                                     bool firstOnly, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            var connection = (Microsoft.Data.Sqlite.SqliteConnection)command.Connection!;
            using var interrupt = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(connection.Handle));
            ct.ThrowIfCancellationRequested();
            command.CommandText = firstOnly
                ? "SELECT EXISTS(SELECT 1 FROM Reports WHERE Fuel = $fuel AND DeletedAt IS NULL)"
                : "SELECT COUNT(*) FROM Reports WHERE Fuel = $fuel AND DeletedAt IS NULL";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$fuel";
            parameter.Value = (int)fuel;
            command.Parameters.Add(parameter);
            return checked((int)(long)(await command.ExecuteScalarAsync(ct))!);
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    public async Task<List<string>> MonthsAsync(FuelType fuel, CancellationToken ct = default)
    {
        _perm.Require(Permission.ViewData);
        await using var db = _dbf.Create();
        var months = await ReportDates.MonthsAsync(db, fuel, ct);
        return months.OrderByDescending(m => m).ToList();
    }

    /// <summary>شمارهٔ پارچهٔ بعدی برای همین سوخت — مثلِ ‎fuelReports.length + 1‎.</summary>
    public async Task<int> NextReportNumberAsync(FuelType fuel, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.Reports.CountAsync(r => r.Fuel == fuel, ct) + 1;
    }

    public async Task<ParchaReport> AddAsync(FuelType fuel, string dateShamsi, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var r = new ParchaReport
        {
            Fuel = fuel,
            DateShamsi = dateShamsi,
            DateKey = Shamsi.Key(dateShamsi),
            ReportNum = await db.Reports.CountAsync(x => x.Fuel == fuel, ct) + 1,
        };
        db.Reports.Add(r);
        await db.SaveChangesAsync(ct);
        return r;
    }

    /// <summary>
    /// ذخیرهٔ یک شیفت. عددهای حساب‌شده پیش از نوشتن روی خودِ شیفت می‌نشینند،
    /// همان‌طور که ‎saveShift‎ می‌کرد — تا گزارشِ کهنه همان عددِ آن روز را نشان دهد.
    /// </summary>
    public async Task SaveShiftAsync(ParchaReport report, ShiftKind kind, ShiftData shift,
                                     CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        _calc.Apply(shift);

        await using var db = _dbf.Create();
        if (shift.Id == 0) db.ShiftDataSet.Add(shift);
        else db.TrackEdit(shift);
        await db.SaveChangesAsync(ct);

        var rep = await db.Reports.FirstOrDefaultAsync(x => x.Id == report.Id, ct);
        if (rep is null) return;
        //  ⛔ شورا ب۲: کلیدِ پایهٔ ورق از شناسهٔ سراسریِ همین پارچه ساخته می‌شود
        if (string.IsNullOrEmpty(report.SyncUid)) report.SyncUid = rep.SyncUid;
        if (kind == ShiftKind.Day) rep.DayShiftId = shift.Id; else rep.NightShiftId = shift.Id;
        rep.DateShamsi = report.DateShamsi;
        rep.DateKey = Shamsi.Key(report.DateShamsi);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>نتیجهٔ ویرایشِ یک شیفت از تاریخچه.</summary>
    public sealed record ShiftEditResult(bool Ok, string? Error, IReadOnlyList<long> WaraqIds);

    /// <summary>
    /// ══ ویرایشِ یک شیفتِ ذخیره‌شده — از «تاریخچه‌ها» (۱۴۰۵/۰۷/۱۷) ══════════════
    ///
    /// همان شش خانهٔ پیوندِ ورق (<see cref="ShiftWaraqSyncService.ApplyToShift"/>)
    /// روی شیفت می‌نشیند، عددها با همان ‎CalcShift‎ی ذخیره از نو ساخته می‌شوند، و
    /// پایهٔ همان شیفت در ورق (اگر هست) و فروشِ گاوصندوقش با آن عوض می‌شوند.
    ///
    /// ⛔ همان قاعدهٔ ذخیرهٔ پارچه: ختم کمتر از شروع پذیرفته نمی‌شود — هیچ چیزی
    /// نوشته نمی‌شود و پیام همان پیامِ ذخیره است.
    /// ⚠️ تاریخ، تیل و «پول موجود» دست نمی‌خورند؛ ورقِ تازه ساخته نمی‌شود.
    /// </summary>
    public async Task<ShiftEditResult> EditShiftAsync(long reportId, ShiftKind kind, string? name,
                                                      int pumpNum, decimal start, decimal end,
                                                      decimal price, decimal debt,
                                                      CancellationToken ct = default)
    {
        if (end < start)
            return new ShiftEditResult(false, "ختم پایه نمی‌تواند کمتر از شروع باشد", Array.Empty<long>());
        _perm.Require(Permission.EditData);

        await using var db = _dbf.Create();
        var rep = await db.Reports.Include(r => r.DayShift).Include(r => r.NightShift)
                          .FirstOrDefaultAsync(r => r.Id == reportId, ct);
        var s = rep is null ? null : kind == ShiftKind.Night ? rep.NightShift : rep.DayShift;
        if (rep is null || s is null)
            return new ShiftEditResult(false, "این پارچه دیگر نیست", Array.Empty<long>());

        if (!ParchaService.TestValid(start, end, s.TestLiters))
            return new ShiftEditResult(false, "لیترِ آزمایشیِ این پایه از لیترش بیشتر می‌شود — اول آن را کم کنید", Array.Empty<long>());
        if (!ShiftWaraqSyncService.ApplyToShift(s, name, pumpNum, start, end, price, debt))
            return new ShiftEditResult(true, null, Array.Empty<long>());
        await db.SaveChangesAsync(ct);

        IReadOnlyList<long> ids = Array.Empty<long>();
        if (_waraqSync is not null)
            ids = await _waraqSync.PushShiftToWaraqAsync(db,
                ShiftWaraqSyncService.SrcKeyOf(rep.Fuel, rep, kind), s, ct);
        return new ShiftEditResult(true, null, ids);
    }

    public async Task SaveReportAsync(ParchaReport r, CancellationToken ct = default)
    {
        _perm.Require(Permission.EditData);
        await using var db = _dbf.Create();
        var rep = await db.Reports.FirstOrDefaultAsync(x => x.Id == r.Id, ct);
        if (rep is null) return;
        rep.DateShamsi = r.DateShamsi;
        rep.DateKey = Shamsi.Key(r.DateShamsi);
        rep.ReportNum = r.ReportNum;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        _perm.Require(Permission.DeleteData);
        await using var db = _dbf.Create();
        var r = await db.Reports.Include(x => x.DayShift).Include(x => x.NightShift)
                        .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return;
        await _trash.RememberAsync(db, "parcha", $"پارچهٔ {r.ReportNum} — {r.DateShamsi}", r, ct);

        // ⛔ پایه‌هایی که همین پارچه در ورق ساخته با خودش می‌روند — در همان ذخیره،
        // پس مُهرِ حذفشان یکی است و بازگردانی از سطلِ زباله همه را با هم برمی‌گرداند.
        // تا ۳.۱.۲۱۳ در ورق جا می‌ماندند و فروشِ آن شیفت در گاوصندوق هم.
        var keys = ShiftWaraqSyncService.ReportKeys(r);
        var pumps = await db.WaraqPumps.Include(p => p.Shift)
                            .Where(p => keys.Contains(p.SrcKey!))
                            .ToListAsync(ct);
        var waraqIds = pumps.Where(p => p.Shift is not null)
                            .Select(p => p.Shift!.WaraqId).Distinct().ToList();
        db.WaraqPumps.RemoveRange(pumps);

        db.Reports.Remove(r);
        await db.SaveChangesAsync(ct);
        if (_waraqSync is not null && waraqIds.Count > 0)
            await _waraqSync.ResyncSalesAsync(waraqIds, ct);
    }
}
