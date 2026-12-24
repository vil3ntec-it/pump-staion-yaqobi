using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ همان همگام‌سازی، این‌بار روی دیتابیسِ واقعی ═══════════════════════════════
///
/// آزمون‌های <see cref="WaraqPostingTests"/> منطق را می‌سنجند؛ این‌جا مسیرِ
/// کامل سنجیده می‌شود: ورق در دیتابیس، حساب در دیتابیس، و ردیفی که واقعاً
/// نوشته (و واقعاً حذف) می‌شود.
///
/// ⚠️ «حذف» این‌جا مهم است: کلیدِ حسابِ یک ردیف ‎null‎پذیر است، پس اگر ردیف را
/// فقط از فهرست برداریم، EF آن را بی‌حساب می‌کند و در جدول می‌مانَد — قرضی که
/// در هیچ حسابی دیده نمی‌شود ولی هست.
/// </summary>
public class WaraqPostingDbTests : IDisposable
{
    [Theory]
    [InlineData("محمد هارون", "احمد هارون")]
    [InlineData("هارون رحیمی", "هارون علی")]
    public async Task SharedShortNameWaitsForFullNameAndNeverMovesAnExistingDebt(string a, string b)
    {
        var (post, data, dbf) = Host();
        var first = await PersonAsync(dbf, a);
        var second = await PersonAsync(dbf, b);
        var w = await SheetAsync(data, dbf, "هارون", 10m);
        var report = await post.SyncAsync(w.Id);
        Assert.Equal(0, report.Posted);
        Assert.Equal(1, report.Unmatched);
        Assert.Equal("هارون", report.AmbiguousName);
        Assert.Empty(await RowsAsync(dbf));

        async Task Rename(string text)
        {
            await using var db = dbf.Create();
            var t = await db.WaraqTransactions.SingleAsync(x => x.Liters == 10m);
            t.Name = text;
            await db.SaveChangesAsync();
            await post.SyncAsync(w.Id);
        }
        await Rename(b);
        var saved = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(second.MainAccount.Id, saved.FuelAccountId);
        await Rename("هارون");
        var kept = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(saved.Id, kept.Id);
        Assert.Equal(second.MainAccount.Id, kept.FuelAccountId);
        await Rename(a);
        Assert.Equal(first.MainAccount.Id, Assert.Single(await RowsAsync(dbf)).FuelAccountId);
    }

    private readonly string _file =
        Path.Combine(Path.GetTempPath(), $"pump-wp-{Guid.NewGuid():N}.db");

    public void Dispose() { try { if (File.Exists(_file)) File.Delete(_file); } catch { } }

    private (WaraqPostingService Post, WaraqDataService Data, PumpDbFactory Db) Host()
    {
        var dbf = new PumpDbFactory(_file);
        dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "آزمون");
        var perm = new PermissionService(session);
        var trash = new TrashService(dbf, perm, session);
        var calc = new WaraqService();
        var safe = new ShiftWaraqSyncService(dbf, perm, calc, new SettingsService(dbf, perm));
        return (new WaraqPostingService(dbf, perm, calc, safe),
                new WaraqDataService(dbf, perm, trash), dbf);
    }

    private static async Task<Debtor> PersonAsync(PumpDbFactory dbf, string name)
    {
        await using var db = dbf.Create();
        var p = new Debtor { Name = name, LegacyId = "p" + Guid.NewGuid().ToString("N")[..8] };
        p.MainAccount.Name = name;
        db.Debtors.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    /// <summary>ورقی با یک ردیفِ آمادهٔ همان نام.</summary>
    private static async Task<WaraqEntry> SheetAsync(WaraqDataService data, PumpDbFactory dbf,
                                                     string rowName, decimal liters)
    {
        var w = await data.OpenOrCreateAsync("1405/06/18", "پمپ یعقوبی");
        await using var db = dbf.Create();
        var shift = await db.WaraqShifts.Include(s => s.Transactions)
                            .FirstAsync(s => s.WaraqId == w.Id && s.Kind == ShiftKind.Day);
        shift.PricePerLiter = 50m;
        var t = shift.Transactions.OrderBy(x => x.SortIndex).First();
        t.Name = rowName;
        t.Liters = liters;
        await db.SaveChangesAsync();
        return w;
    }

    /// <summary>یک پایه با ۱۰۰ لیتر فروش، فیِ ۵۰ ⇒ فروشِ ۵۰۰۰.</summary>
    private static async Task PumpAsync(PumpDbFactory dbf, long waraqId,
                                        decimal start = 0m, decimal end = 100m)
    {
        await using var db = dbf.Create();
        var shift = await db.WaraqShifts.Include(s => s.Pumps)
                            .FirstAsync(s => s.WaraqId == waraqId && s.Kind == ShiftKind.Day);
        var p = shift.Pumps.FirstOrDefault();
        if (p is null) { p = new WaraqPump { ShiftId = shift.Id, Num = 1 }; db.WaraqPumps.Add(p); }
        p.Fuel = FuelType.Petrol;
        p.Start = start; p.End = end; p.PricePerLiter = 50m;
        await db.SaveChangesAsync();
    }

    private static async Task<List<SafeEntry>> SafeSalesAsync(PumpDbFactory dbf)
    {
        await using var db = dbf.Create();
        return await db.SafeEntries.AsNoTracking()
                       .Where(e => e.SrcKey != null && e.SrcKey.StartsWith("wq-sales-"))
                       .ToListAsync();
    }

    private static async Task<List<DebtRow>> RowsAsync(PumpDbFactory dbf)
    {
        await using var db = dbf.Create();
        return await db.DebtRows.AsNoTracking().Where(r => r.Src == "waraq").ToListAsync();
    }

    /// <summary>یک حسابِ فرعی روی همان شخص.</summary>
    private static async Task<DebtAccount> SubAsync(PumpDbFactory dbf, long personId, string name)
    {
        await using var db = dbf.Create();
        var a = new DebtAccount
        {
            DebtorId = personId,
            LegacySubId = "s" + Guid.NewGuid().ToString("N")[..8],
            Name = name,
        };
        db.DebtAccounts.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    /// <summary>
    /// ══ نامِ حسابِ فرعی در ورق، در حسابِ خودِ همان فرعی می‌نشیند ═════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «ببین اسمِ حساب‌های فرعی رو توی
    /// تراکنش‌ها بیاری، می‌ره توی حسابِ یارو یا که نه… حساب‌های فرعی هم یک
    /// حسابِ اصلی محسوب می‌شن.»
    ///
    /// ⚠️ منطقش از قبل بود (‎FindAccountForText‎ حساب‌های فرعی را هم امتیاز
    /// می‌دهد) ولی <b>هیچ سنجهٔ پایان‌به‌پایانی</b> نداشت — و او صریح خواست که
    /// دیده شود، نه حدس زده.
    /// </summary>
    [Fact]
    public async Task ASubAccountNameInTheSheetLandsInThatSubAccount()
    {
        var (post, data, dbf) = Host();
        var p = await PersonAsync(dbf, "محمد هارون");
        var sub = await SubAsync(dbf, p.Id, "دکان هارون");
        var w = await SheetAsync(data, dbf, "دکان هارون", 10m);

        var report = await post.SyncAsync(w.Id);

        Assert.Equal(1, report.Posted);
        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(sub.Id, row.FuelAccountId);          // در فرعی، نه در اصلی

        // ⛔ و قرض‌دارِ تکراری ساخته نشد
        await using var db = dbf.Create();
        Assert.Equal(1, await db.Debtors.CountAsync());
    }

    /// <summary>
    /// و «د»ی خالی در همان نام، سوختِ ردیف را دیزل می‌کند — بی آن‌که خودش در
    /// نامِ حساب دیده شود. (۱۴۰۵/۰۷/۰۶، با برداشتنِ ستونِ «نوع تیل»)
    /// </summary>
    [Fact]
    public async Task ABareMarkInTheNameSetsTheFuelAndNeverShowsUpInTheAccount()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون د", 10m);

        await post.SyncAsync(w.Id);

        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(FuelType.Diesel, row.Fuel);
        Assert.DoesNotContain("د ", row.Name ?? "");
        Assert.Equal("هارون", (row.Name ?? "").Trim());
    }

    /// <summary>
    /// ══ «/هارون» — در حسابِ هارون، بی نامِ هارون (۱۴۰۵/۰۷/۱۷) ══════════════
    /// «پسرِ همون یارو اومده بردگی کرده… ‹/هارون› که زدم توی همون حساب بره
    /// ولی اسمِ هارون نباشه… برای فرعی‌ها هم همین‌طور.»
    /// </summary>
    [Fact]
    public async Task Slash_HesabRaMigirad_NamRaNemineviseh()
    {
        var (post, data, dbf) = Host();
        var p = await PersonAsync(dbf, "هارون");
        await PersonAsync(dbf, "ابراهیم");          // ⛔ «ابراهیم» حسابِ دیگری است و نباید بگیرد
        var w = await SheetAsync(data, dbf, "ابراهیم بردگی /هارون", 10m);

        var report = await post.SyncAsync(w.Id);

        Assert.Equal(1, report.Posted);
        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal("ابراهیم بردگی", row.Name);
        await using var db = dbf.Create();
        var main = await db.DebtAccounts.AsNoTracking().SingleAsync(a => a.MainOfDebtorId == p.Id);
        Assert.Equal(main.Id, row.FuelAccountId);
    }

    /// <summary>
    /// ⛔ گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۷): «/هارون بابت نان» نه به حساب رفت، نه نوشته، نه عدد —
    /// چون نامِ حساب «محمد هارون» بود و فقط تطبیقِ دقیق سنجیده می‌شد.
    /// </summary>
    [Theory]
    [InlineData("/هارون بابت نان", "محمد هارون", "بابت نان")]
    [InlineData("/هارون بابت نان", "هارون", "بابت نان")]
    [InlineData("/\u200Fهارون نضخهشیخ", "هارون", "نضخهشیخ")]
    [InlineData("/ هارون بابت نان", "هارون خان", "بابت نان")]
    [InlineData("\\\\هارون بابت نان", "هارون", "بابت نان")]
    [InlineData("احمد /هارون", "محمد هارون", "احمد")]
    public async Task Slash_NameKamelTar_HamRaMigirad(string typed, string debtor, string shown)
    {
        var (post, data, dbf) = Host();
        var p = await PersonAsync(dbf, debtor);
        await PersonAsync(dbf, "نان");               // ⛔ «بابت نان» نباید به «نان» برود
        var w = await SheetAsync(data, dbf, System.Text.RegularExpressions.Regex.Unescape(typed), 10m);

        var report = await post.SyncAsync(w.Id);

        Assert.Equal(1, report.Posted);
        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(shown, row.Name);
        Assert.DoesNotContain("هارون", row.Name);
        Assert.Equal(500m, row.Bardagi);
        await using var db = dbf.Create();
        var main = await db.DebtAccounts.AsNoTracking().SingleAsync(a => a.MainOfDebtorId == p.Id);
        Assert.Equal(main.Id, row.FuelAccountId);
    }

    /// <summary>
    /// ══ «/چکنه» ⇒ دفترِ چکنه (۱۴۰۵/۰۷/۱۸) ══════════════════════════════════
    /// خواستهٔ صاحب ریپو: «وقتی توی ورق /چکنه می‌نویسم اون حساب بیاد تو چکنه، و
    /// اگه اسلش نزدم ‹چکنه› تو بخشِ چکنه نره.» ویرایش و خالی کردنِ همان ردیفِ
    /// ورق همان ردیفِ چکنه را عوض یا برمی‌دارد — دو بار نوشته نمی‌شود.
    /// </summary>
    [Fact]
    public async Task SlashChakana_BeDaftareChakanaMiravad_VaVirayeshMishavad()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "علی");                // ⛔ «علی» قرض‌دار است، ولی «/چکنه» مالِ چکنه است
        var w = await SheetAsync(data, dbf, "علی /چکنه", 10m);
        var report = await post.SyncAsync(w.Id);

        Assert.Equal(1, report.Posted);
        Assert.Empty(await RowsAsync(dbf));           // هیچ ردیفی در حسابِ قرض‌دار نیست
        await using (var db = dbf.Create())
        {
            var r = Assert.Single(await db.RetailRows.AsNoTracking().ToListAsync());
            Assert.Equal("علی", r.Name);
            Assert.DoesNotContain("چکنه", r.Name);
            Assert.Equal(500m, new RetailService().Bardagi(r), 2);
            Assert.Equal(10m, r.Liters);
            Assert.Equal(Shamsi.MonthKey("1405/06/18"), r.MonthKey);
        }

        //  ویرایشِ همان ردیف ⇒ همان ردیفِ چکنه، نه ردیفِ دوم
        await SheetAsync(data, dbf, "علی /چکنه", 20m);
        await post.SyncAsync(w.Id);
        await using (var db = dbf.Create())
            Assert.Equal(1000m, new RetailService().Bardagi(Assert.Single(await db.RetailRows.AsNoTracking().ToListAsync())), 2);

        //  «/» برداشته شد ⇒ از چکنه می‌رود و به حسابِ قرض‌دار می‌رسد
        await SheetAsync(data, dbf, "علی", 20m);
        await post.SyncAsync(w.Id);
        await using (var db = dbf.Create())
            Assert.Empty(await db.RetailRows.AsNoTracking().ToListAsync());
        Assert.Single(await RowsAsync(dbf));
    }

    /// <summary>بی خط‌کج واژهٔ «چکنه» هیچ ردیفی در دفترِ چکنه نمی‌سازد.</summary>
    [Fact]
    public async Task BiSlash_Chakana_BeChakanaNemiravad()
    {
        var (post, data, dbf) = Host();
        var w = await SheetAsync(data, dbf, "علی چکنه", 10m);
        await post.SyncAsync(w.Id);
        await using var db = dbf.Create();
        Assert.Empty(await db.RetailRows.AsNoTracking().ToListAsync());
    }

    /// <summary>⛔ «/هارون» در عنوانِ مصرف هم دیده نمی‌شود — فقط راهنمای حساب است.</summary>
    [Fact]
    public async Task Slash_DarMasraf_NameHesabNemiayad()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "هارون صفی");
        var w = await SheetAsync(data, dbf, "/هارون صفی بابت نان و غیره", 10m);
        await using (var db = dbf.Create())
        {
            var t = await db.WaraqTransactions.FirstAsync(x => x.Name == "/هارون صفی بابت نان و غیره");
            t.Type = WaraqTxnType.Expense;
            await db.SaveChangesAsync();
        }
        await post.SyncAsync(w.Id);
        await using (var db = dbf.Create())
        {
            var e = Assert.Single(await db.Expenses.AsNoTracking().Where(x => x.SrcKey != null).ToListAsync());
            Assert.Equal("بابت نان و غیره", e.Title);
        }
    }

    /// <summary>بی خط‌کج: همان نام با همهٔ جزئیاتش در حساب می‌نشیند.</summary>
    [Fact]
    public async Task BiSlash_NameBaJozeiat()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "هارون");
        var w = await SheetAsync(data, dbf, "هارون بابت نان", 10m);
        await post.SyncAsync(w.Id);
        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal("هارون بابت نان", row.Name);
    }

    /// <summary>⛔ دو قرض‌دار که هر دو «هارون» دارند ⇒ حدس زده نمی‌شود.</summary>
    [Fact]
    public async Task Slash_DoHarun_HadsNemizanad()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        await PersonAsync(dbf, "احمد هارون");
        var w = await SheetAsync(data, dbf, "/هارون بابت نان", 10m);
        var report = await post.SyncAsync(w.Id);
        Assert.Equal(0, report.Posted);
        Assert.Empty(await RowsAsync(dbf));
    }

    [Fact]
    public async Task Slash_Farei_DarHamanFarei()
    {
        var (post, data, dbf) = Host();
        var p = await PersonAsync(dbf, "هارون");
        var sub = await SubAsync(dbf, p.Id, "دکان");
        var w = await SheetAsync(data, dbf, "/هارون دکان احمد", 10m);

        await post.SyncAsync(w.Id);

        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(sub.Id, row.FuelAccountId);
        Assert.Equal("احمد", row.Name);
    }

    /// <summary>نامی که در ورق نوشته می‌شود، خودش به حسابِ صاحبش می‌رسد.</summary>
    [Fact]
    public async Task WhatIsTypedInTheSheetReachesTheAccountByItself()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون", 10m);

        var report = await post.SyncAsync(w.Id);

        Assert.Equal(1, report.Posted);
        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Equal(500m, row.Bardagi);
        Assert.NotNull(row.FuelAccountId);
    }

    /// <summary>دوباره زدنش ردیفِ دوم نمی‌سازد.</summary>
    [Fact]
    public async Task SyncingTwiceKeepsOneRow()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون", 10m);

        await post.SyncAsync(w.Id);
        await post.SyncAsync(w.Id);

        Assert.Single(await RowsAsync(dbf));
    }

    /// <summary>
    /// نام که پاک شود، ردیف از دیتابیس هم می‌رود — نه این‌که بی‌حساب بمانَد.
    /// </summary>
    [Fact]
    public async Task ClearingTheNameReallyDeletesTheRow()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون", 10m);
        await post.SyncAsync(w.Id);
        Assert.Single(await RowsAsync(dbf));

        await using (var db = dbf.Create())
        {
            var t = await db.WaraqTransactions.FirstAsync(x => x.Name == "هارون");
            t.Name = "";
            await db.SaveChangesAsync();
        }
        await post.SyncAsync(w.Id);

        Assert.Empty(await RowsAsync(dbf));
    }

    /// <summary>«واحد پول» که انتخاب شود، ردیف واقعاً به دفترِ پول کوچ می‌کند.</summary>
    [Fact]
    public async Task ChangingTheUnitMovesTheRowInTheDatabaseToo()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون", 10m);
        await post.SyncAsync(w.Id);

        await using (var db = dbf.Create())
        {
            var t = await db.WaraqTransactions.FirstAsync(x => x.Name == "هارون");
            t.Unit = LedgerMode.Money;
            await db.SaveChangesAsync();
        }
        await post.SyncAsync(w.Id);

        var row = Assert.Single(await RowsAsync(dbf));
        Assert.Null(row.FuelAccountId);
        Assert.NotNull(row.MoneyAccountId);
    }

    /// <summary>«مصرف» به بخشِ مصارف می‌رود و در حسابِ کسی نمی‌مانَد.</summary>
    [Fact]
    public async Task AnExpenseRowEndsUpInTheExpensesTable()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون", 10m);
        await post.SyncAsync(w.Id);

        await using (var db = dbf.Create())
        {
            var t = await db.WaraqTransactions.FirstAsync(x => x.Name == "هارون");
            t.Type = WaraqTxnType.Expense;
            await db.SaveChangesAsync();
        }
        await post.SyncAsync(w.Id);

        Assert.Empty(await RowsAsync(dbf));
        await using var check = dbf.Create();
        var e = Assert.Single(await check.Expenses.AsNoTracking()
                                         .Where(x => x.SrcKey != null && x.SrcKey != "").ToListAsync());
        Assert.Equal(500m, e.Amount);
        Assert.Equal("هارون", e.Title);
    }

    // ══ فروشِ ورق ⇐ گاوصندوق ════════════════════════════════════════════════

    /// <summary>
    /// «جمله فروش»ِ هر شیفت خودش یک ردیفِ «ماندگی» در گاوصندوق می‌شود —
    /// ‎syncWaraqSalesToSafe‎ی سایت (خط ۴۵۵۹۰).
    /// </summary>
    [Fact]
    public async Task TheShiftSalesBecomeOneMandagiRowInTheSafe()
    {
        var (post, data, dbf) = Host();
        var w = await SheetAsync(data, dbf, "", 0m);
        await PumpAsync(dbf, w.Id);                       // ۱۰۰ لیتر × ۵۰ = ۵۰۰۰

        await post.SyncAsync(w.Id);

        var row = Assert.Single(await SafeSalesAsync(dbf));
        Assert.Equal(5000m, row.Amount);
        Assert.Equal(SafeEntryKind.Mandagi, row.Kind);
        Assert.Contains("فروش ورق", row.Title!);
        Assert.Equal("1405/06/18", row.DateShamsi);
    }

    /// <summary>عددِ پایه که عوض شود، همان ردیف تازه می‌شود — نه ردیفِ دوم.</summary>
    [Fact]
    public async Task ChangingThePumpUpdatesTheSameSafeRow()
    {
        var (post, data, dbf) = Host();
        var w = await SheetAsync(data, dbf, "", 0m);
        await PumpAsync(dbf, w.Id);
        await post.SyncAsync(w.Id);

        await PumpAsync(dbf, w.Id, end: 200m);            // ۲۰۰ لیتر × ۵۰ = ۱۰۰۰۰
        await post.SyncAsync(w.Id);

        var row = Assert.Single(await SafeSalesAsync(dbf));
        Assert.Equal(10000m, row.Amount);
    }

    /// <summary>فروش که صفر شود، ردیفِ گاوصندوق برداشته می‌شود، نه صفر بماند.</summary>
    [Fact]
    public async Task ZeroSalesTakesTheSafeRowAway()
    {
        var (post, data, dbf) = Host();
        var w = await SheetAsync(data, dbf, "", 0m);
        await PumpAsync(dbf, w.Id);
        await post.SyncAsync(w.Id);
        Assert.Single(await SafeSalesAsync(dbf));

        await PumpAsync(dbf, w.Id, end: 0m);
        await post.SyncAsync(w.Id);

        Assert.Empty(await SafeSalesAsync(dbf));
    }

    /// <summary>
    /// ورق که حذف شود، هر چه ساخته بود هم می‌رود: ردیفِ گاوصندوق، قرضِ حساب و
    /// مصرف. وگرنه قرضی در حساب می‌ماند که هیچ ورقی پشتش نیست.
    /// </summary>
    [Fact]
    public async Task DeletingTheSheetTakesBackEverythingItMade()
    {
        var (post, data, dbf) = Host();
        await PersonAsync(dbf, "محمد هارون");
        var w = await SheetAsync(data, dbf, "هارون", 10m);
        await PumpAsync(dbf, w.Id);
        await post.SyncAsync(w.Id);

        Assert.Single(await RowsAsync(dbf));
        Assert.Single(await SafeSalesAsync(dbf));

        await data.DeleteAsync(w.Id);

        Assert.Empty(await RowsAsync(dbf));
        Assert.Empty(await SafeSalesAsync(dbf));
    }

    /// <summary>
    /// ⛔ و ردیفِ «/چکنه» هم با ورق می‌رود — و با بازگردانیِ ورق از سطل برمی‌گردد (۱۴۰۵/۰۷/۲۸).
    /// پیش از این می‌ماند: قرضی در دفترِ چکنه که هیچ ورقی پشتش نبود.
    /// </summary>
    [Fact]
    public async Task DeletingTheSheetTakesBackItsChakanaRow_AndRestoreBringsItBack()
    {
        var (post, data, dbf) = Host();
        var w = await SheetAsync(data, dbf, "علی /چکنه", 10m);
        await post.SyncAsync(w.Id);
        await using (var db = dbf.Create())
            Assert.Single(await db.RetailRows.AsNoTracking().ToListAsync());

        await data.DeleteAsync(w.Id);
        await using (var db = dbf.Create())
            Assert.Empty(await db.RetailRows.AsNoTracking().ToListAsync());

        var session = new UserSession();
        session.SignIn(UserRole.Admin, "آزمون");
        var trash = new TrashService(dbf, new PermissionService(session), session);
        var item = Assert.Single(await trash.ListAsync());
        Assert.Null(await trash.RestoreAsync(item.Id));
        await using (var db = dbf.Create())
            Assert.Single(await db.RetailRows.AsNoTracking().ToListAsync());
    }
}
