using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

file sealed class NoRate : IUnionRateProvider
{ public decimal UnionRate(FuelType f) => 0m; }

/// <summary>
/// دفترهای کوچکِ ابزارها روی یک دیتابیسِ واقعی: تخلیهٔ تانکر، تسویهٔ کمبودی،
/// تاریخچهٔ نرخ — و زنجیرهٔ «پرداختِ معاش ← مصرف».
/// </summary>
public class ToolsServiceTests : IDisposable
{
    private readonly string _file =
        Path.Combine(Path.GetTempPath(), $"pump-tools-{Guid.NewGuid():N}.db");

    public void Dispose() { try { if (File.Exists(_file)) File.Delete(_file); } catch { } }

    private (ToolsDataService Tools, AttendanceDataService Att, PumpDbFactory Db) Host(
        UserRole role = UserRole.Admin)
    {
        var dbf = new PumpDbFactory(_file);
        dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(role, "آزمون");
        var perm = new PermissionService(session);
        var trash = new TrashService(dbf, perm, session);
        var calc = new DebtCalculationService(new NoRate());
        var aging = new AgingService(calc);
        var member = new MembershipService();
        var tools = new ToolsDataService(dbf, perm, trash, aging,
                                         new StaffShortService(new WaraqService()),
                                         new MonthReportService(),
                                         member, new DebtSummaryService(aging, member));
        return (tools, new AttendanceDataService(dbf, perm, trash), dbf);
    }

    // ── تخلیهٔ تانکر ───────────────────────────────────────────────────────
    [Fact]
    public async Task Debt_rolls_do_not_reuse_mutable_people_or_survive_raw_commits_and_deletion()
    {
        var (tools, _, factory) = Host();
        await using (var db = factory.Create())
        {
            var person = new Debtor { Name = "sample", LegacyId = "summary-1" };
            person.MainAccount.FuelRows.Add(new DebtRow { Liters = 1.123456789m, DateKey = 14050101 });
            person.MainAccount.FuelRows.Add(new DebtRow { Liters = 0.000000001m, DateKey = 14050102 });
            db.Debtors.Add(person);
            await db.SaveChangesAsync();
        }
        var first = Assert.Single(await tools.DebtSummaryAsync(false));
        Assert.Equal(1.123456790m, first.Figures.Bardagi);
        first.Person.MainAccount.FuelRows.Clear();
        Assert.Equal(first.Figures, Assert.Single(await tools.AgingAsync(AgingFilter.All)).Figures);
        Assert.Empty(await tools.DebtSummaryAsync(true));
        // Change only a value. Counts, IDs and the in-process EF save counter stay unchanged.
        await using (var samePool = factory.Create())
            await samePool.Database.ExecuteSqlRawAsync("UPDATE DebtRows SET Liters='9.25' WHERE DateKey=14050101");
        Assert.Equal(9.250000001m, Assert.Single(await tools.DebtSummaryAsync(false)).Figures.Bardagi);
        await using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_file};Pooling=False");
        await other.OpenAsync();
        using var cmd = other.CreateCommand();
        cmd.CommandText = "UPDATE DebtRows SET DeletedAt='2025-01-01' WHERE DateKey=14050102";
        Assert.Equal(1, cmd.ExecuteNonQuery());
        Assert.Equal(9.25m, Assert.Single(await tools.DebtSummaryAsync(false)).Figures.Bardagi);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tools.DebtSummaryAsync(false, cancelled.Token));
    }

    [Fact]
    public async Task Unload_pages_cover_tied_dates_and_keep_whole_book_totals()
    {
        var (tools, _, factory) = Host();
        using (var db = factory.Create())
        {
            for (int i = 0; i < 410; i++)
                db.TankerUnloads.Add(new TankerUnload
                {
                    DateKey = i < 65 ? 14040501 : 14040502,
                    Manifest = 100.375m, Actual = i % 4 == 0 ? 101m : 90m + i % 10,
                    Driver = i % 3 == 0 ? "  A " : i % 3 == 2 ? " " : "B", Company = "X",
                    DeletedAt = i % 12 == 0 ? DateTime.UtcNow : null
                });
            await db.SaveChangesAsync();
        }
        var all = await tools.UnloadsAsync();
        var page = await tools.UnloadPageAsync();
        Assert.False(page.Previous);
        var ids = new List<long>();
        while (true)
        {
            ids.AddRange(page.Rows.Select(r => r.Id));
            Assert.True(ids.Count <= all.Count);
            if (!page.Next) break;
            var last = page.Rows.Last();
            var forward = await tools.UnloadPageAsync(new(last.DateKey, last.Id));
            var first = forward.Rows.First();
            var back = await tools.UnloadPageAsync(new(first.DateKey, first.Id), reverse: true);
            Assert.Equal(page.Rows.Select(r => r.Id), back.Rows.Select(r => r.Id));
            page = forward;
        }
        Assert.Equal(all.Select(r => r.Id), ids);
        var summary = await tools.UnloadSummaryAsync(default);
        Assert.Equal(all.Count, summary.Count);
        Assert.Equal(all.Sum(x => x.Manifest), summary.Manifest);
        Assert.Equal(all.Sum(x => x.Actual), summary.Actual);
        decimal Loss(TankerUnload u) => Math.Max(u.Manifest - u.Actual, 0m);
        Assert.Equal(all.Sum(Loss), summary.Short);
        Assert.Equal(new UnloadGroup("X", all.Count, all.Sum(Loss)), Assert.Single(summary.Companies));
        Assert.Equal(all.Where(x => !string.IsNullOrWhiteSpace(x.Driver)).GroupBy(x => x.Driver!.Trim())
            .Select(g => new UnloadGroup(g.Key, g.Count(), g.Sum(Loss))).OrderByDescending(g => g.Short), summary.Drivers);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tools.UnloadSummaryAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task Unload_NeedsBothManifestAndActual()
    {
        var (tools, _, _) = Host();
        Assert.Null(await tools.AddUnloadAsync(FuelType.Diesel, 0m, 19000m, null, null));
        Assert.Null(await tools.AddUnloadAsync(FuelType.Diesel, 20000m, 0m, null, null));
        Assert.Empty(await tools.UnloadsAsync());
    }

    [Fact]
    public async Task Sanjesh_Pomp_KhataVaHazf()
    {
        var (tools, _, _) = Host();
        Assert.Null(await tools.AddCalibrationAsync(FuelType.Petrol, 0, 20m, 20m, null));
        Assert.Null(await tools.AddCalibrationAsync(FuelType.Petrol, 3, 20m, 0m, null));
        var c = await tools.AddCalibrationAsync(FuelType.Petrol, 3, 20m, 20.2m, "صبح");
        Assert.NotNull(c);
        Assert.Equal(1m, ToolsDataService.CalibrationErrorPct(20m, 20.2m));
        Assert.Equal(-0.5m, ToolsDataService.CalibrationErrorPct(20m, 19.9m));
        Assert.Single(await tools.CalibrationsAsync());
        await tools.DeleteCalibrationAsync(c!.Id);
        Assert.Empty(await tools.CalibrationsAsync());
    }

    [Fact]
    public async Task Unload_PlakVaSherkat_ZakhireMishavand()
    {
        var (tools, _, _) = Host();
        await tools.AddUnloadAsync(FuelType.Petrol, 30000m, 29900m, "احمد", null, " کابل ۱۲۳ ", "شرکتِ آریا");
        var u = (await tools.UnloadsAsync()).Single();
        Assert.Equal("کابل ۱۲۳", u.Plate);
        Assert.Equal("شرکتِ آریا", u.Company);
        Assert.Equal(-100m, TankDipService.UnloadDifference(u));
    }

    [Fact]
    public async Task Unload_KeepsTheShortfall_AndCanBeDeleted()
    {
        var (tools, _, _) = Host();
        var u = await tools.AddUnloadAsync(FuelType.Diesel, 20000m, 19940m, "کریم", "شب");
        Assert.NotNull(u);
        Assert.Equal(-60m, TankDipService.UnloadDifference(u!));

        Assert.Single(await tools.UnloadsAsync());
        await tools.DeleteUnloadAsync(u!.Id);
        Assert.Empty(await tools.UnloadsAsync());
    }

    /// <summary>کارمند نباید بتواند تخلیه ثبت کند — همان ‎_toolsAdminOnly‎.</summary>
    [Fact]
    public async Task Unload_IsManagerOnly()
    {
        var (tools, _, _) = Host(UserRole.Staff);
        await Assert.ThrowsAsync<PermissionDeniedException>(
            () => tools.AddUnloadAsync(FuelType.Petrol, 100m, 100m, null, null));
    }

    // ── تاریخچهٔ نرخ ───────────────────────────────────────────────────────
    [Fact]
    public async Task RateHistory_PreservesOlderRowsAfterRecordingANewPrice()
    {
        var (tools, _, factory) = Host();
        using (var db = factory.Create())
        {
            for (int i = 0; i < 612; i++)
                db.RateHistory.Add(new RateHistoryEntry { DateKey = 14050301, Fuel = FuelType.Diesel,
                    Rate = i + 1.25m, DeletedAt = i == 3 ? DateTime.UtcNow : null });
            await db.SaveChangesAsync();
        }
        var original = await tools.RateHistoryAsync();
        Assert.Equal(611, original.Count);
        Assert.True(await tools.RecordRateAsync(FuelType.Petrol, 99.375m));
        Assert.False(await tools.RecordRateAsync(FuelType.Diesel, 612.25m));
        var expected = await tools.RateHistoryAsync();
        Assert.Equal(612, expected.Count);
        Assert.Equal(original.Select(x => x.Id), expected.Skip(1).Select(x => x.Id));
        var ids = new List<long>();
        var page = await tools.RatePageAsync(null, false);
        while (true)
        {
            ids.AddRange(page.Rows.Select(x => x.Id));
            Assert.True(ids.Count <= expected.Count);
            if (!page.More) break;
            var next = await tools.RatePageAsync(page.Rows.Last().Id, false);
            var back = await tools.RatePageAsync(next.Rows.First().Id, true);
            Assert.Equal(page.Rows.Select(x => x.Id), back.Rows.Select(x => x.Id));
            page = next;
        }
        Assert.Equal(expected.Select(x => x.Id), ids);
        var printed = new List<long>();
        tools.ForEachRate(factory.DbPath, e => printed.Add(e.Id));
        Assert.Equal(ids, printed);
        Assert.Throws<InvalidOperationException>(() => tools.ForEachRate("another.db", _ => { }));
    }

    [Fact]
    public async Task RateHistory_OnlyRecordsRealChanges()
    {
        var (tools, _, _) = Host();
        Assert.True(await tools.RecordRateAsync(FuelType.Petrol, 62m));
        Assert.False(await tools.RecordRateAsync(FuelType.Petrol, 62m));   // همان نرخ
        Assert.False(await tools.RecordRateAsync(FuelType.Petrol, 0m));    // نرخِ صفر
        Assert.True(await tools.RecordRateAsync(FuelType.Diesel, 60m));    // سوختِ دیگر
        Assert.True(await tools.RecordRateAsync(FuelType.Petrol, 64m));

        var hist = await tools.RateHistoryAsync();
        Assert.Equal(3, hist.Count);
        Assert.Equal(64m, hist[0].Rate);                                   // تازه‌ترین اول
        Assert.Equal(FuelType.Petrol, hist[0].Fuel);
    }

    // ── تسویهٔ کمبودی ──────────────────────────────────────────────────────
    private static StaffShortRow RowOf(decimal shortRemain, decimal excessRemain) =>
        new("کریم", "کریم", 2, shortRemain, excessRemain, 0m, 0m, shortRemain, excessRemain);

    [Fact]
    public async Task Settle_RejectsMoreThanTheRemainder()
    {
        var (tools, _, _) = Host();
        Assert.False(await tools.SettleAsync(RowOf(5000m, 0m), StaffSettleKind.Short, 5001m));
        Assert.False(await tools.SettleAsync(RowOf(5000m, 0m), StaffSettleKind.Short, 0m));
        Assert.Empty(await tools.SettlesAsync());

        Assert.True(await tools.SettleAsync(RowOf(5000m, 0m), StaffSettleKind.Short, 5000m));
        var list = await tools.SettlesAsync();
        Assert.Single(list);
        Assert.Equal(StaffSettleKind.Short, list[0].Kind);
        Assert.Equal("کریم", list[0].NameKey);
    }

    [Fact]
    public async Task Streamed_shortages_match_split_graph_for_ties_nights_and_legacy_amounts()
    {
        var (tools, _, factory) = Host();
        await using var db = factory.Create();
        for (int i = 0; i < 267; i++)
        {
            var entry = new WaraqEntry { DateKey = i < 237 ? 14050610 : 14050702,
                DateShamsi = i < 237 ? "1405/06/10" : "1405/07/02" };
            foreach (var kind in new[] { ShiftKind.Night, ShiftKind.Day })
            {
                var shift = new WaraqShift { Kind = kind, WorkerName = i % 4 == 0 ? " " : i % 2 == 0 ? " کريم " : "کریم",
                    PricePerLiter = 60.25m, FabricDebt = 1.25m };
                shift.Pumps.Add(new WaraqPump { Num = 1, Debt = i % 5 == 0 ? 300m : 4m, Fuel = FuelType.Petrol });
                shift.Transactions.Add(new WaraqTransaction { Type = WaraqTxnType.Debt, Name = "A",
                    AmountAuto = i % 3 == 0 ? null : i % 2 == 0, Liters = .75m, Amount = 13.126m });
                shift.Transactions.Add(new WaraqTransaction { Type = WaraqTxnType.Expense, Amount = 1.001m,
                    Name = "B", DeletedAt = i % 6 == 0 ? DateTime.UtcNow : null });
                entry.Shifts.Add(shift);
            }
            db.WaraqEntries.Add(entry);
        }
        await db.SaveChangesAsync();
        var staff = new StaffShortService(new WaraqService());
        foreach (var period in new[] { ProfitPeriod.All, ProfitPeriod.FromKey("1405/06"), ProfitPeriod.FromKey("1405/07") })
        {
            var q = db.WaraqEntries.AsNoTracking().AsSplitQuery()
                .Include(w => w.Shifts).ThenInclude(s => s.Pumps)
                .Include(w => w.Shifts).ThenInclude(s => s.Transactions).AsQueryable();
            if (period.Keys is { } k) q = q.Where(w => w.DateKey >= k.Lo && w.DateKey <= k.Hi);
            var full = await q.OrderByDescending(w => w.DateKey).ToListAsync();
            var result = await tools.StaffShortPeriodAsync(period);
            Assert.NotEmpty(result.Lines);
            Assert.Equal(staff.RowsFor(full, result.Settles, period), result.Rows);
            Assert.Equal(staff.Lines(full), result.Lines);
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tools.StaffShortPeriodAsync(ProfitPeriod.All, new CancellationToken(true)));
    }

    [Fact]
    public async Task Settle_ReducesTheRemainder_AndComesBackWhenDeleted()
    {
        var (tools, _, dbf) = Host();

        // یک ورق که در پارچه‌اش ۵٬۰۰۰ قرض نوشته شده ولی در جدولِ ورق هیچ
        // ردیفی پوششش نمی‌دهد — یعنی کمبودیِ ۵٬۰۰۰ برای همان کارمند.
        await using (var db = dbf.Create())
        {
            var w = new WaraqEntry { DateShamsi = "1405/06/10", DateKey = 14050610 };
            var sh = new WaraqShift { Kind = ShiftKind.Day, WorkerName = "کریم" };
            sh.Pumps.Add(new WaraqPump { Num = 1, Fuel = FuelType.Petrol, Debt = 5000m });
            w.Shifts.Add(sh);
            db.WaraqEntries.Add(w);
            await db.SaveChangesAsync();
        }

        var before = await tools.StaffShortAsync();
        Assert.Single(before);
        Assert.Equal(5000m, before[0].RemainShort);

        Assert.True(await tools.SettleAsync(before[0], StaffSettleKind.Short, 2000m));
        var mid = await tools.StaffShortAsync();
        Assert.Equal(3000m, mid[0].RemainShort);

        var settle = (await tools.SettlesAsync())[0];
        await tools.DeleteSettleAsync(settle.Id);
        var after = await tools.StaffShortAsync();
        Assert.Equal(5000m, after[0].RemainShort);
    }

    // ── پرداختِ معاش ← مصرف ────────────────────────────────────────────────
    /// <summary>
    /// زنجیرهٔ ‎attPaySalary‎: پرداختِ معاش باید در «مصارف» هم بنشیند، وگرنه
    /// معاش‌ها در مفاد/ضرر و گزارشِ ماه اصلاً دیده نمی‌شوند.
    /// </summary>
    [Fact]
    public async Task PayingSalary_AlsoWritesExactlyOneExpense()
    {
        var (_, att, dbf) = Host();
        var staff = await att.AddStaffAsync("نصیر", 12000m);

        Assert.True(await att.PaySalaryAsync(staff.Id, "1405/06", 12000m));
        Assert.False(await att.PaySalaryAsync(staff.Id, "1405/06", 12000m));   // دوباره نه

        await using var db = dbf.Create();
        var exp = await db.Expenses.Where(e => e.SalaryStaffId == staff.Id).ToListAsync();
        Assert.Single(exp);
        Assert.Equal(12000m, exp[0].Amount);
        Assert.Equal("معاش نصیر", exp[0].Title);
        Assert.Equal("1405/06", exp[0].SalaryMonth);
        Assert.Equal("پرداخت معاش سنبله 1405", exp[0].Note);
        Assert.Equal(Shamsi.MonthKey(exp[0].DateShamsi), exp[0].MonthKey);

        // ماهِ دیگر مصرفِ خودش را دارد
        Assert.True(await att.PaySalaryAsync(staff.Id, "1405/07", 12000m));
        Assert.Equal(2, await db.Expenses.CountAsync(e => e.SalaryStaffId == staff.Id));
    }
}
