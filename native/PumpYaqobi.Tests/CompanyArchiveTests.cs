using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ جدول‌های آرشیوِ شرکت، «حذف این جدول»، خریدهای مخزن و جستجوی خرید ══════
/// همان قاعده‌های ‎newCompanyTable‎ · ‎deleteCurrentCompanyTable‎ ·
/// ‎_companyPurchases‎ · ‎runCmpSearch‎ی سایت.
/// </summary>
public class CompanyArchiveTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pump-carc-{Guid.NewGuid():N}.db");
    public void Dispose() { try { if (File.Exists(_file)) File.Delete(_file); } catch { } }

    private (CompanyDataService Companies, StorageDataService Storage, PumpDbFactory Db) Host()
    {
        var dbf = new PumpDbFactory(_file);
        dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "آزمون");
        var perm = new PermissionService(session);
        var trash = new TrashService(dbf, perm, session);
        var companies = new CompanyDataService(dbf, perm, trash);
        var settings = new SettingsService(dbf, perm);
        var storage = new StorageDataService(dbf, perm, trash, new StorageService(), settings, companies);
        return (companies, storage, dbf);
    }

    [Fact]
    public void DailyIndex_follows_day_and_night_edits_date_moves_soft_delete_and_rollback()
    {
        var (_, service, factory) = Host();
        using var db = factory.Create();
        var report = new ParchaReport
        {
            Fuel = FuelType.Petrol, DateKey = 14040101, DateShamsi = "1404/01/01",
            DayShift = new ShiftData { Sale = 12.125m, Money = 48.25m, Profit = -1m },
            NightShift = new ShiftData { Sale = 1.25m, Money = 5m, Profit = 2m }
        };
        db.Reports.Add(report);
        db.Expenses.Add(new Expense { DateShamsi = "1404/01/01", DateKey = 14040101,
            MonthKey = "1404/01", Amount = 1.125m });
        db.SaveChanges();
        var before = service.ReadDashboard(1404, 0, default);
        Assert.Equal(13.375m, service.SoldLiters(FuelType.Petrol));
        Assert.Equal(2, before.Charts.ShiftCounts!.Single().Value);
        Assert.Equal(1.125m, before.Charts.Expenses.Single().Amount);
        Assert.Equal(2, db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM FbDaily1").Single());

        using (var tx = db.Database.BeginTransaction())
        {
            db.Database.ExecuteSqlRaw("UPDATE ShiftDataSet SET Sale='500'");
            Assert.Equal(1, db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM FbDaily1").Single());
            tx.Rollback();
        }
        Assert.Equal(13.375m, service.SoldLiters(FuelType.Petrol));
        db.Database.ExecuteSqlRaw("UPDATE ShiftDataSet SET Sale='2.625' WHERE Id IN (SELECT NightShiftId FROM Reports)");
        Assert.Equal(14.75m, service.SoldLiters(FuelType.Petrol));
        db.Database.ExecuteSqlRaw("UPDATE Expenses SET Amount='9.875',DateKey=14040202,DateShamsi='1404/02/02'");
        db.Database.ExecuteSqlRaw("UPDATE Reports SET DateKey=14040202,DateShamsi='1404/02/02'");
        var changed = service.ReadDashboard(1404, 0, default);
        Assert.Equal("1404/02/02", changed.Recent.Single().DateShamsi);
        Assert.Equal(9.875m, changed.Charts.Expenses.Single().Amount);
        db.Database.ExecuteSqlRaw("UPDATE ShiftDataSet SET DeletedAt='2025-01-01' WHERE Id IN (SELECT DayShiftId FROM Reports)");
        Assert.Equal(2.625m, service.SoldLiters(FuelType.Petrol));
        db.Database.ExecuteSqlRaw("UPDATE Reports SET DeletedAt='2025-01-01'");
        db.Database.ExecuteSqlRaw("DELETE FROM Expenses");
        Assert.Equal(0m, service.SoldLiters(FuelType.Petrol));
        Assert.Empty(service.ReadDashboard(1404, 0, default).Charts.Expenses);
        db.Database.ExecuteSqlRaw("UPDATE Reports SET DeletedAt=NULL");
        Assert.Equal(2.625m, service.SoldLiters(FuelType.Petrol));
        db.Database.ExecuteSqlRaw("DROP TRIGGER FbDaily1_SU");
        db.Database.ExecuteSqlRaw("UPDATE ShiftDataSet SET Sale='7'");
        Assert.Equal(7m, service.SoldLiters(FuelType.Petrol));
        factory.EnsureReady();
        Assert.Equal(7m, service.SoldLiters(FuelType.Petrol));
    }

    [Fact]
    public void DailyIndex_replacing_one_expense_invalidates_both_dates()
    {
        var (_, service, factory) = Host();
        using var db = factory.Create();
        foreach (decimal amount in new[] { 1.125m, 3.25m })
            db.Expenses.Add(new Expense { DateShamsi = "1404/01/01", DateKey = 14040101,
                MonthKey = "1404/01", Amount = amount });
        db.SaveChanges();
        Assert.Equal(4.375m, service.ReadDashboard(1404, 0, default).Charts.Expenses.Single().Amount);
        db.Database.ExecuteSqlRaw("""
            PRAGMA recursive_triggers=OFF;
            INSERT OR REPLACE INTO Expenses (Id,DateKey,DateShamsi,MonthKey,Amount,CreatedAt,UpdatedAt)
            SELECT Id,14040201,'1404/02/01','1404/02','8.5',CreatedAt,UpdatedAt
            FROM Expenses WHERE Amount='1.125';
            """);
        var actual = service.ReadDashboard(1404, 0, default).Charts.Expenses;
        Assert.Equal(3.25m, actual.Single(e => e.DateShamsi == "1404/01/01").Amount);
        Assert.Equal(8.5m, actual.Single(e => e.DateShamsi == "1404/02/01").Amount);
    }

    [Fact]
    public void DailyIndex_preserves_high_scale_input_by_streaming()
    {
        var (_, service, factory) = Host();
        using var db = factory.Create();
        db.Reports.Add(new ParchaReport { Fuel = FuelType.Diesel, DayShift = new ShiftData { Sale = .123456789123m } });
        db.SaveChanges();
        Assert.Equal(.123456789123m, service.SoldLiters(FuelType.Diesel));
        Assert.Equal(0, db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM FbDaily1").Single());
    }

    [Fact]
    public async Task Large_company_directory_signals_headers_before_exact_balances_and_can_cancel()
    {
        var (co, _, factory) = Host();
        var calc = new CompanyService();
        var a = await co.AddAsync("B");
        var b = await co.AddAsync("A");
        Assert.Equal(2, co.DirectoryBalances(calc, default, _ => Assert.Fail("Small directory")).Count());
        using var db = factory.Create();
        var rows = Enumerable.Range(1, 20_001).Select(i =>
        {
            var r = Row(i % 2 == 0 ? a.Id : b.Id, FuelType.Petrol, "1405/1/1", .125m, i / 10m, i % 3 == 0 ? 69m : 0m, i);
            r.Poul = .123m;
            r.PoulCurrency = i % 5 == 0 ? Currency.Usd : Currency.Afn;
            return r;
        }).ToList();
        db.CompanyRows.AddRange(rows);
        await db.SaveChangesAsync();
        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
            co.DirectoryBalances(calc, cancel.Token, _ => cancel.Cancel()).First());
        IReadOnlyList<TilCompany>? headers = null;
        var cards = co.DirectoryBalances(calc, default, list => headers = list).ToList();
        Assert.NotNull(headers);
        Assert.Equal(new[] { b.Id, a.Id }, headers.Select(c => c.Id));
        Assert.Equal(headers, cards.Select(c => c.Company));
        foreach (var card in cards)
        {
            var expected = rows.Where(r => r.CompanyId == card.Company.Id).OrderBy(r => r.Id).ToList();
            Assert.Empty(card.Company.Rows);
            Assert.Equal(expected.Count, card.Count);
            Assert.Equal(calc.Summarize(card.Company, expected), card.Summary);
        }
    }

    [Fact]
    public async Task Dip_windows_round_trip_date_ties_without_losing_historical_adjustments()
    {
        var (_, data, factory) = Host();
        using var db = factory.Create();
        for (int i = 1; i <= 647; i++)
            db.TankDips.Add(new TankDip
            {
                Fuel = i % 7 == 0 ? FuelType.Diesel : FuelType.Petrol,
                DateShamsi = i <= 510 ? "1405/01/01" : "1405/02/21",
                Measured = 345.19m + i, Expected = i * 2.618m,
                BookAdjust = i % 3 == 0 ? 0m : i % 2 == 0 ? 0.000000001m : -7.015m
            });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("UPDATE TankDips SET BookAdjust='0' WHERE Id=3");
        await db.Database.ExecuteSqlRawAsync("UPDATE TankDips SET BookAdjust='0.0' WHERE Id=6");
        await db.Database.ExecuteSqlRawAsync("UPDATE TankDips SET DeletedAt='2026-01-01' WHERE Id=5");
        foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
        {
            var all = (await data.DipsAsync(fuel)).OrderByDescending(d => d.DateKey).ThenByDescending(d => d.Id).ToList();
            var read = data.ReadDipPage(fuel);
            var seen = new List<long>();
            while (true)
            {
                Assert.InRange(read.Rows.Count, 1, StorageDataService.DipPageSize);
                seen.AddRange(read.Rows.Select(d => d.Id));
                if (!read.More) break;
                var last = read.Rows[^1];
                var older = data.ReadDipPage(fuel, (last.DateKey, last.Id));
                var first = older.Rows[0];
                var back = data.ReadDipPage(fuel, (first.DateKey, first.Id), true);
                Assert.Equal(read.Rows.Select(d => d.Id), back.Rows.Select(d => d.Id));
                read = older;
            }
            Assert.Equal(all.Select(d => d.Id), seen);
            Assert.Equal(all.Sum(d => d.BookAdjust), data.DipAdjustment(fuel));
            var sums = data.ReadDipTotals(fuel, default);
            Assert.Equal(all.Count, sums.Count);
            Assert.Equal(all.Sum(d => d.Measured - d.Expected), sums.Difference);
            Assert.Equal(all.Where(d => d.BookAdjust != 0m).Sum(d => d.Measured - d.Expected), sums.Applied);
        }
        Assert.Throws<OperationCanceledException>(() => data.ReadDipTotals(FuelType.Petrol, new CancellationToken(true)));
    }

    [Fact]
    public async Task Empty_buy_price_check_ignores_deleted_and_other_fuel_rows()
    {
        var (_, service, factory) = Host();
        await using var db = factory.Create();
        Assert.Null(await service.RefreshBuyPerLiterAsync(FuelType.Petrol));
        var removed = new FuelPurchase { Fuel = FuelType.Petrol, Liters = 10m, PerLiter = 50m };
        db.FuelPurchases.Add(removed);
        db.FuelPurchases.Add(new FuelPurchase { Fuel = FuelType.Diesel, Liters = 20m, PerLiter = 45m });
        await db.SaveChangesAsync();
        db.FuelPurchases.Remove(removed);
        await db.SaveChangesAsync();
        Assert.Null(await service.RefreshBuyPerLiterAsync(FuelType.Petrol));
        Assert.Equal(45m, await service.RefreshBuyPerLiterAsync(FuelType.Diesel));
    }

    [Fact]
    public async Task Purchase_window_matches_all_totals_print_and_order_through_date_ties_and_deletions()
    {
        var (_, service, factory) = Host();
        using var db = factory.Create();
        const FuelType fuel = FuelType.Petrol;
        for (int i = 0; i < 601; i++)
            db.FuelPurchases.Add(new FuelPurchase
            {
                Fuel = i % 7 == 0 ? FuelType.Diesel : fuel,
                DateShamsi = i % 4 == 0 ? "1404/10/12" : "1405/01/03",
                Liters = .125m * i, TotalAfn = 123.456m * i, TotalUsd = i / 100m
            });
        await db.SaveChangesAsync();
        db.FuelPurchases.Remove(db.FuelPurchases.OrderBy(p => p.Id).First(p => p.Fuel == fuel));
        await db.SaveChangesAsync();
        var full = await service.PurchasesAsync(fuel);
        var book = service.ReadPurchaseBook(fuel);
        var head = book.Head;
        var tail = book.Tail;
        Assert.Equal(StorageDataService.PurchaseWindow, head.Count);
        Assert.Equal(full.Count, head.Count + tail.Count);
        var calc = new StorageService();
        var expected = calc.Tank(full, 13.875m, 50m);
        Assert.Equal(expected, calc.Tank(tail.WithHead(head), 13.875m, 50m));
        while (tail.Count != 0)
        {
            var page = service.OlderPurchases(fuel, head[^1].DateKey, head[^1].Id, 12);
            Assert.NotEmpty(page);
            foreach (var p in page) { tail = tail.Remove(p); head.Add(p); }
            Assert.Equal(expected, calc.Tank(tail.WithHead(head), 13.875m, 50m));
        }
        Assert.Equal(default(PurchaseTail), tail);
        var boundary = full.FindIndex(p => p.DateKey != full[0].DateKey);
        Assert.True(boundary > 2);
        // Fill part of the page with a dense day's last rows and continue
        // across midnight. The cursor may already be gone after a sync.
        var cursor = full[boundary - 3];
        Assert.Equal(full.Skip(boundary - 2).Take(12).Select(p => p.Id),
            service.OlderPurchases(fuel, cursor.DateKey, cursor.Id, 12).Select(p => p.Id));
        Assert.Equal(full.Skip(boundary).Take(12).Select(p => p.Id),
            service.OlderPurchases(fuel, cursor.DateKey, 0, 12).Select(p => p.Id));
        Assert.Empty(service.OlderPurchases(fuel, full[^1].DateKey, full[^1].Id, 1));
        Assert.Equal(full.Select(p => p.Id), head.Select(p => p.Id));
        var report = service.ReportPurchases(fuel, full.Count, DataVersion.Purchases);
        Assert.Equal(full.Select(p => p.Id), report.Select(p => p.Id));
        db.FuelPurchases.Add(new FuelPurchase { Fuel = fuel, Liters = 1m });
        await db.SaveChangesAsync();
        Assert.Throws<InvalidOperationException>(() => report.ToList());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => service.ReadPurchaseBook(fuel, cancelled.Token));
    }

    [Fact]
    public async Task Tail_recheck_detects_in_place_changes_and_never_retains_the_edited_head()
    {
        var (_, service, factory) = Host();
        const FuelType fuel = FuelType.Petrol;
        using (var db = factory.Create())
        {
            for (var i = 0; i <= StorageDataService.PurchaseWindow; i++)
                db.FuelPurchases.Add(new FuelPurchase { Fuel = fuel, Liters = 1.125m, DateKey = 14050101 });
            await db.SaveChangesAsync();
        }
        var first = service.ReadPurchaseBook(fuel);
        Assert.Equal(1.125m, first.Tail.Liters);
        first.Head[0].Liters = 500;
        var again = service.ReadPurchaseBook(fuel);
        Assert.Equal(1.125m, again.Head[0].Liters);
        Assert.Equal(first.Tail, again.Tail);
        using (var db = factory.Create())
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE FuelPurchases SET Liters='3.625' WHERE Id=(SELECT MIN(Id) FROM FuelPurchases)");
        Assert.Equal(3.625m, service.ReadPurchaseBook(fuel).Tail.Liters);
        await using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={factory.DbPath};Pooling=False");
        await other.OpenAsync();
        using var cmd = other.CreateCommand();
        cmd.CommandText = "DELETE FROM FuelPurchases WHERE Id=(SELECT MIN(Id) FROM FuelPurchases)";
        Assert.Equal(1, cmd.ExecuteNonQuery());
        Assert.Equal(default(PurchaseTail), service.ReadPurchaseBook(fuel).Tail);
    }

    [Fact]
    public async Task Ordered_price_uses_both_shifts_and_adjustments_for_only_the_selected_fuel()
    {
        var (_, svc, factory) = Host();
        using var db = factory.Create();
        const FuelType petrol = FuelType.Petrol;
        db.FuelPurchases.AddRange(
            new FuelPurchase { Fuel = petrol, DateKey = 14050202, Liters = 1m, PerLiter = 55m },
            new FuelPurchase { Fuel = petrol, DateKey = 14050101, Liters = 10.125m, PerLiter = 42.625m },
            new FuelPurchase { Fuel = petrol, DateKey = 14050101, Liters = 10m, PerLiter = 44.75m },
            new FuelPurchase { Fuel = FuelType.Diesel, DateKey = 14050101, Liters = 50m, PerLiter = 79m });
        db.Reports.Add(new ParchaReport { Fuel = petrol, DayShift = new ShiftData { Sale = 7.250m },
            NightShift = new ShiftData { Sale = 3m } });
        var dip = new TankDip { Fuel = petrol, BookAdjust = .125m };
        db.TankDips.Add(dip);
        await db.SaveChangesAsync();
        var prices = svc.EffectiveBuyPrices();
        var all = await svc.BuyPricesAsync();
        foreach (var day in new[] { -1, 0, 14040101, 14050101, 14050102, 14050202, 14051230 })
        foreach (var fuel in new[] { petrol, FuelType.Diesel })
            Assert.Equal(RealProfitService.PriceAt(all, fuel, day), RealProfitService.PriceAt(prices, fuel, day));
        Assert.Equal(10.250m, svc.SoldLiters(petrol));
        Assert.Equal((await svc.ShiftSumsAsync(petrol)).Sale, svc.SoldLiters(petrol));
        Assert.Equal(0m, svc.SoldLiters(FuelType.Diesel));
        Assert.Equal(44.75m, await svc.RefreshBuyPerLiterAsync(petrol));
        Assert.Equal(79m, await svc.RefreshBuyPerLiterAsync(FuelType.Diesel));
        dip.BookAdjust += .001m;
        await db.SaveChangesAsync();
        Assert.Equal(42.625m, await svc.RefreshBuyPerLiterAsync(petrol));
        Assert.Equal(42.625m, await svc.RefreshBuyPerLiterAsync(petrol));
        await using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={factory.DbPath};Pooling=False");
        await other.OpenAsync();
        using var cmd = other.CreateCommand();
        cmd.CommandText = "UPDATE ShiftDataSet SET Sale='7.251' WHERE Id=(SELECT DayShiftId FROM Reports LIMIT 1)";
        Assert.Equal(1, cmd.ExecuteNonQuery());
        Assert.Equal(44.75m, await svc.RefreshBuyPerLiterAsync(petrol));
        Assert.Equal(10.251m, svc.SoldLiters(petrol));
        cmd.CommandText = "UPDATE ShiftDataSet SET DeletedAt='2026-12-01' WHERE Id=(SELECT NightShiftId FROM Reports LIMIT 1)";
        Assert.Equal(1, cmd.ExecuteNonQuery());
        Assert.Equal(42.625m, await svc.RefreshBuyPerLiterAsync(petrol));
    }

    [Fact]
    public async Task Streaming_dashboard_matches_shifts_cash_expenses_inventory_and_company_totals()
    {
        var (co, service, factory) = Host();
        var company = await co.AddAsync("نمونه");
        var day = PumpYaqobi.Application.Localization.Shamsi.Today();
        int year = int.Parse(day[..4]);
        var calc = new DashboardService();
        var storage = new StorageService();
        using var db = factory.Create();
        foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
        {
            for (int i=1; i<=12; i++)
            {
                db.Reports.Add(new ParchaReport
                {
                    Fuel = fuel, DateShamsi = day, ReportNum = i,
                    DayShift = new ShiftData { Sale = i + .125m, Money = 7.123m * i, Profit = -.25m },
                    NightShift = i % 2 == 0 ? new ShiftData { Sale = .75m, Money = 32.80m } : null
                });
                db.Expenses.Add(new Expense { DateShamsi = day, MonthKey = day[..7], Amount = 1.125m });
                db.SafeEntries.Add(new SafeEntry { DateShamsi = day, Kind = i % 2 == 0 ? SafeEntryKind.Bardagi : SafeEntryKind.Mandagi,
                    Currency = i % 3 == 0 ? Currency.Usd : Currency.Afn, Amount = i * 8.375m });
            }
            db.FuelPurchases.Add(new FuelPurchase { Fuel = fuel, Liters = 1_000_000.875m });
            db.TankDips.Add(new TankDip { Fuel = fuel, BookAdjust = -1.875m });
        }
        db.CompanyRows.Add(Row(company.Id, FuelType.Petrol, day, 12.125m, 78.50m, 65.125m, 0));
        db.CompanyRows.Add(new CompanyRow { CompanyId = company.Id, Poul = 1.125m, PoulCurrency = Currency.Usd });
        await db.SaveChangesAsync();
        var actual = service.ReadDashboard(year, 1000m, default);
        var reports = new List<ParchaReport>();
        foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
        {
            var list = await service.ReportsAsync(fuel);
            reports.AddRange(list);
            var tank = storage.Tank(await service.PurchasesAsync(fuel), list, 1000m, await service.DipsAsync(fuel));
            Assert.Equal(tank.Current, fuel == FuelType.Petrol ? actual.Petrol : actual.Diesel);
            Assert.Equal(list.Take(6).Select(r => r.DayShift!.Sale),
                actual.Recent.Where(r=>r.Fuel == fuel).Select(r => r.DayShift!.Sale));
        }
        var input = new DashInput { Reports = reports, Expenses = db.Expenses.ToList(), SafeEntries = db.SafeEntries.ToList() };
        foreach (var range in Enum.GetValues<DashRange>())
        {
            var before = calc.Series(range, input);
            var after = calc.Series(range, actual.Charts);
            Assert.Equal(before.Today, after.Today);
            Assert.Equal(before.Slot, after.Slot);
            Assert.Equal(before.Buckets.Count, after.Buckets.Count);
            for (int i = 0; i < before.Buckets.Count; i++)
                Assert.Equivalent(before.Buckets[i], after.Buckets[i], strict: true);
        }
        Assert.Equal(calc.ExpQuick(input.Expenses), calc.ExpQuick(actual.Charts.Expenses));
        Assert.Equal(DashboardService.SafeBalance(input.SafeEntries), DashboardService.SafeBalance(actual.Charts.SafeEntries));
        var companyCalc = new CompanyService();
        await co.AddAsync("خالی");
        var originalCards = await co.ListAsync();
        var cards = co.DirectoryBalances(companyCalc, default).ToList();
        Assert.Equal(originalCards.Select(c => (c.Id, c.Name, c.Rows.Count, companyCalc.Summarize(c, c.Rows))),
            cards.Select(c => (c.Company.Id, c.Company.Name, c.Count, c.Summary)));
        Assert.All(cards, c => Assert.Empty(c.Company.Rows));
        var expected = originalCards.Select(c => companyCalc.Summarize(c, c.Rows).AlbaqiAfn).ToArray();
        Assert.Equal((expected.Count(v => v > 0), expected.Sum()), co.DashboardBalances(companyCalc, default));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => service.ReadDashboard(year, 1000m, cancel.Token));
    }

    private static CompanyRow Row(long cid, FuelType fuel, string date, decimal ton, decimal usd, decimal rate, int i, string? src = null) =>
        new() { CompanyId = cid, Fuel = fuel, SortIndex = i, DateShamsi = date, Name = "ردیف " + i, Ton = ton, Usd = usd, Rate = rate, SourcePurchaseId = src };

    [Fact] // فقط جدولِ همان تیل آرشیو و خالی می‌شود؛ دفترِ تیلِ دیگر دست نمی‌خورد
    public async Task NewTable_ArchivesOnlyTheOpenFuel()
    {
        var (co, _, dbf) = Host();
        var c = await co.AddAsync("شرکتِ آزمون");
        await co.SaveRowAsync(Row(c.Id, FuelType.Petrol, "1405/6/1", 10m, 700m, 70m, 0));
        await co.SaveRowAsync(Row(c.Id, FuelType.Petrol, "1405/6/2", 5m, 700m, 70m, 1));
        await co.SaveRowAsync(Row(c.Id, FuelType.Diesel, "1405/6/3", 8m, 650m, 70m, 0));

        var h = await co.ArchiveTableAsync(c.Id, FuelType.Petrol, "1405/6/25");
        Assert.Equal(2, h.RowCount);
        Assert.Equal(FuelType.Petrol, h.Fuel);
        Assert.Equal(2, CompanyDataService.ArchiveRows(h).Count);

        var full = (await co.LoadAsync(c.Id))!;
        Assert.Empty(CompanyService.RowsOf(full, FuelType.Petrol));
        Assert.Single(CompanyService.RowsOf(full, FuelType.Diesel));
        Assert.Single(await co.ListArchivesAsync(c.Id));

        //  ⚠️ شمارندهٔ کارت با `COUNT` می‌آید، نه با خواندنِ `RowsJson`ِ همهٔ
        //  آرشیوها (اسکنِ ۱۴۰۵/۰۶/۳۰) — و پطرول و دیزل را قاطی نمی‌کند.
        var (aP, aD) = await co.CountArchivesAsync(c.Id);
        Assert.Equal(1, aP);
        Assert.Equal(0, aD);
    }

    [Fact] // جدولِ خالی آرشیو نمی‌شود
    public async Task NewTable_RefusesAnEmptyTable()
    {
        var (co, _, _) = Host();
        var c = await co.AddAsync("خالی");
        await Assert.ThrowsAsync<InvalidOperationException>(() => co.ArchiveTableAsync(c.Id, FuelType.Petrol, "1405/6/25"));
    }

    [Fact] // نقطهٔ شمارشِ خریدها جلو می‌رود: خریدِ قبلی در آرشیو، خریدِ تازه در نمای زنده
    public async Task NewTable_MovesThePurchaseCheckpoint()
    {
        var (co, st, _) = Host();
        var p1 = await st.AddPurchaseAsync(new FuelPurchase { Fuel = FuelType.Petrol, Seller = "پارس", DateShamsi = "1405/6/1", Kg = 10000, Density = 0.73m, PriceTon = 700, UsdRate = 70 });
        var c = CompanyDataService.FindByName(await co.ListAsync(), "پارس")!;
        Assert.Single(CompanyService.RowsOf(c, FuelType.Petrol));            // خرید خودش ردیف شد
        var all = await st.AllPurchasesAsync();
        Assert.Single(CompanyPurchaseService.Live(all, c, FuelType.Petrol));

        var h = await co.ArchiveTableAsync(c.Id, FuelType.Petrol, "1405/6/25");
        var p2 = await st.AddPurchaseAsync(new FuelPurchase { Fuel = FuelType.Petrol, Seller = "پارس", DateShamsi = "1405/6/26", Kg = 5000, Density = 0.73m, PriceTon = 700, UsdRate = 70 });

        c = (await co.LoadAsync(c.Id))!;
        all = await st.AllPurchasesAsync();
        var live = CompanyPurchaseService.Live(all, c, FuelType.Petrol);
        Assert.Equal(new[] { p2.Id }, live.Select(x => x.Id));
        var inArchive = CompanyPurchaseService.Of(all, c.Name, FuelType.Petrol, h.PurchasesAfter, h.PurchasesBefore);
        Assert.Equal(new[] { p1.Id }, inArchive.Select(x => x.Id));
        // خریدِ آرشیوشده به جدولِ نو برنمی‌گردد
        await st.SyncAllPurchasesToCompaniesAsync();
        c = (await co.LoadAsync(c.Id))!;
        Assert.Single(CompanyService.RowsOf(c, FuelType.Petrol));
    }

    [Fact] // آرشیو عکس است — ویرایشِ بعدی به آن نمی‌رسد
    public async Task ArchivesAreSnapshots()
    {
        var (co, _, _) = Host();
        var c = await co.AddAsync("ع");
        var r = Row(c.Id, FuelType.Petrol, "1405/6/1", 10m, 700m, 70m, 0);
        await co.SaveRowAsync(r);
        var h = await co.ArchiveTableAsync(c.Id, FuelType.Petrol, "1405/6/25");
        await co.SaveRowAsync(Row(c.Id, FuelType.Petrol, "1405/6/26", 99m, 1m, 1m, 0));
        Assert.Equal(10m, CompanyDataService.ArchiveRows((await co.ListArchivesAsync(c.Id)).Single()).Single().Ton);
    }

    [Fact] // «حذف این جدول» فقط جدولِ فعلیِ همان تیل؛ آرشیوها دست‌نخورده
    public async Task ClearTable_LeavesArchivesAndTheOtherFuel()
    {
        var (co, _, _) = Host();
        var c = await co.AddAsync("ح");
        await co.SaveRowAsync(Row(c.Id, FuelType.Petrol, "1405/6/1", 10m, 700m, 70m, 0));
        await co.ArchiveTableAsync(c.Id, FuelType.Petrol, "1405/6/2");
        await co.SaveRowAsync(Row(c.Id, FuelType.Petrol, "1405/6/3", 3m, 700m, 70m, 0));
        await co.SaveRowAsync(Row(c.Id, FuelType.Diesel, "1405/6/3", 4m, 700m, 70m, 0));

        Assert.Equal(1, await co.ClearTableAsync(c.Id, FuelType.Petrol));
        var full = (await co.LoadAsync(c.Id))!;
        Assert.Empty(CompanyService.RowsOf(full, FuelType.Petrol));
        Assert.Single(CompanyService.RowsOf(full, FuelType.Diesel));
        Assert.Single(await co.ListArchivesAsync(c.Id));
    }

    [Fact] // حذفِ آرشیو و تغییرِ نام
    public async Task DeleteArchive_AndRename()
    {
        var (co, _, _) = Host();
        var c = await co.AddAsync("قدیم");
        await co.SaveRowAsync(Row(c.Id, FuelType.Diesel, "1405/6/1", 1m, 1m, 1m, 0));
        var h = await co.ArchiveTableAsync(c.Id, FuelType.Diesel, "1405/6/2");
        await co.DeleteArchiveAsync(h.Id);
        Assert.Empty(await co.ListArchivesAsync(c.Id));
        await co.RenameAsync(c.Id, "  جدید ");
        Assert.Equal("جدید", (await co.LoadAsync(c.Id))!.Name);
    }

    // ── جستجوی خرید ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("12300", 12.3, true)]      // کیلو
    [InlineData("12.3", 12.3, true)]       // تن
    [InlineData("12.4", 12.3, false)]
    [InlineData(null, 12.3, true)]         // بی‌مقدار ⇒ همه
    [InlineData("20", 0, false)]           // ردیفِ بی‌مقدار با هیچ عددی جور نیست
    [InlineData(null, 0, true)]
    public void QtyMatchesKiloOrTon(string? q, double ton, bool want)
        => Assert.Equal(want, CompanyPurchaseService.QtyOk(q is null ? null : decimal.Parse(q, System.Globalization.CultureInfo.InvariantCulture), (decimal)ton));

    [Theory]
    [InlineData("1405/05/13", "1405/5/13")]
    [InlineData("۱۴۰۵/۵/۱۳", "1405/5/13")]
    [InlineData("1405-5-13", "1405/5/13")]
    [InlineData("", "")]
    public void DatesAreNormalised(string raw, string want) => Assert.Equal(want, CompanyPurchaseService.DateNorm(raw));

    [Fact] // خریدِ مخزن یک‌بار می‌آید (ردیفِ وصل‌شده‌اش تکرار نمی‌شود)، ردیفِ دستی و ردیفِ آرشیو هم پیدا می‌شوند
    public void Search_FindsPurchasesRowsAndArchivesOnce()
    {
        var svc = new CompanyPurchaseService(new CompanyService());
        var co = new TilCompany { Id = 1, Name = "پارس" };
        var buy = new FuelPurchase { Id = 7, LegacyId = "fe7", Seller = "پارس", Fuel = FuelType.Petrol, DateShamsi = "1405/5/12", Ton = 12.3m, TotalUsd = 8000, TotalAfn = 560000 };
        co.Rows.Add(new CompanyRow { CompanyId = 1, Fuel = FuelType.Petrol, DateShamsi = "1405/5/12", Ton = 12.3m, Usd = 650, Rate = 70, SourcePurchaseId = "fe7" });
        co.Rows.Add(new CompanyRow { CompanyId = 1, Fuel = FuelType.Diesel, DateShamsi = "1405/5/12", Name = "دستی", Ton = 12.3m, Usd = 600, Rate = 70 });
        var arc = new CompanyTableArchive { Id = 3, CompanyId = 1, Fuel = FuelType.Petrol, CreatedShamsi = "1405/4/1" };
        var arcRows = new List<CompanyRow> { new() { Fuel = FuelType.Petrol, DateShamsi = "1405/3/9", Ton = 12.3m, Name = "کهنه" } };

        var hits = svc.Search(new[] { buy }, new[] { co }, new[] { (arc, (IReadOnlyList<CompanyRow>)arcRows) }, 12300m, "", null, null);
        Assert.Equal(3, hits.Count);
        Assert.Single(hits, h => h.IsPurchase && h.PurchaseId == 7 && h.CompanyId == 1);
        Assert.Single(hits, h => !h.IsPurchase && h.ArchiveId == 0 && h.Fuel == FuelType.Diesel);
        Assert.Single(hits, h => !h.IsPurchase && h.ArchiveId == 3 && h.RowIndex == 0);

        // فیلترِ تیل و تاریخ
        Assert.Equal(2, svc.Search(new[] { buy }, new[] { co }, new[] { (arc, (IReadOnlyList<CompanyRow>)arcRows) }, 12300m, "", FuelType.Petrol, null).Count);
        Assert.Single(svc.Search(new[] { buy }, new[] { co }, new[] { (arc, (IReadOnlyList<CompanyRow>)arcRows) }, null, "1405/3/9", null, null));
        // بی مقدار و بی تاریخ ⇒ هیچ
        Assert.Empty(svc.Search(new[] { buy }, new[] { co }, Array.Empty<(CompanyTableArchive, IReadOnlyList<CompanyRow>)>(), null, "", null, null));
    }

    [Fact] // ستونِ «کیلو» از حسابِ شرکت رفت — خرید به تن است؛ و کارها/خریدها/جستجو/آرشیو در صفحه هستند
    public void ThePageHasNoKiloColumn_AndHasTheSitesTools()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var v = SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "Views", "Sections", "CompanyPageView.axaml"));
        Assert.DoesNotContain("Header=\"کیلو\"", v);
        Assert.Contains("Header=\"خرید (تن)\"", v);
        //  ⛔ ستونِ «📦» به خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۳) برداشته شد و برنمی‌گردد
        Assert.DoesNotContain("Header=\"📦\"", v);
        Assert.Contains("{Binding Actions}", v);
        Assert.Contains("ClearTableCommand", v);

        // ══ «چرا دوتا از هر کدام است؟» — ۱۴۰۵/۰۷/۰۶ ═══════════════════════
        //
        // خریدهای پطرول/دیزل هم در کادرِ کشویی بودند هم بیرونش، و دو کادرِ
        // آرشیو هم جای زیادی می‌گرفتند. همه به داخلِ همان کشویی رفتند.
        //
        // ⛔ ولی **هیچ قابلیتی برداشته نشد** و همین‌جا قفل می‌شود: اگر روزی
        // کسی یکی از این چهار کار را از فهرستِ کشویی بیندازد، این آزمون
        // قرمز می‌شود. («حذفش کردم» نباید یعنی «قابلیت را هم بردم».)
        Assert.DoesNotContain("OpenPurchasesCommand", v);

        // ══ «بغلِ کشویی باشن تا دیده بشن» — ۱۴۰۵/۰۷/۰۷ ═════════════════════
        //
        // خواستهٔ بعدیِ صاحب ریپو دو تای آن چهار کار را دوباره بیرون آورد:
        // «جدول‌های آرشیو» و «جستجوی خرید» حالا دکمهٔ کنارِ کشویی‌اند.
        //
        // ⛔ ولی همان قفل سرِ جایش است، فقط از درِ تازه‌اش: هر چهار کار باید
        // **جایی** در صفحه باشند. «خریدهای مخزن» و «جدول جدید» داخلِ کشویی،
        // «آرشیو» و «جستجو» کنارش.
        Assert.Contains("OpenArchiveCommand", v);
        //  «جستجو» از ۱۴۰۵/۰۷/۱۳ کادرِ همین صفحه است، نه صفحهٔ جدا — همان کار، درِ تازه
        Assert.Contains("FindCommand", v);
        Assert.Contains("{Binding FindText}", v);
        var vmSrc = SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "ViewModels", "Sections", "CompanySectionViewModel.cs"));
        foreach (var act in new[] { "\"buy-petrol\"", "\"buy-diesel\"", "\"new\"" })
            Assert.Contains("case " + act + ":", vmSrc);
        Assert.Contains("OpenPurchasesAsync", vmSrc);
        Assert.Contains("OpenArchiveAsync", vmSrc);
        Assert.Contains("SearchAsync", vmSrc);
        Assert.Contains("RowAddCommand", SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "ViewModels", "Sections", "CompanySectionViewModel.cs")));   // نوارِ ردیف از خودِ SectionPage
        Assert.Contains("PrevCommand", v);
        var s = SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "Views", "Sections", "CompanySectionView.axaml"));
        foreach (var t in new[] { "CompanyPurchasesView", "CompanyArchiveView", "CompanySearchView" }) Assert.Contains(t, s);
    }

    /// <summary>
    /// ══ آرشیوِ شرکت، به مدلِ آرشیوِ قرض‌داران ═══════════════════════════════
    ///
    /// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶): «جدول‌های آرشیو عینِ جدولِ اصلی
    /// نیستند و سربرگ‌های خودشان را هم ندارند… خریدهای مربوطِ همان حساب هم
    /// رویش نیست… سرچ هم ندارد… کاری کن شبیهِ جدول‌های آرشیوِ قرض‌داران بشود
    /// که همه یک جا ولی کشویی باز می‌شوند.»
    /// </summary>
    [Fact]
    public void TheCompanyArchiveLooksLikeTheDebtorArchive()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var v = SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "Views", "Sections", "CompanyArchiveView.axaml"));

        // ۱) کشویی — همان نوارِ رنگیِ آرشیوِ قرض‌داران
        Assert.Contains("Classes=\"arc-bar\"", v);
        Assert.Contains("ToggleCommand", v);
        Assert.Contains("OpenArrowConverter", v);
        Assert.Contains("IsVisible=\"{Binding IsOpen}\"", v);

        // ۲) سربرگِ خودش — همان شش عددِ جدولِ زنده
        foreach (var t in new[] { "جمله مقدار (تن)", "جمله کل دالر", "جمله کل (افغانی)",
                                  "رسید دالر", "رسید (افغانی)", "جمله الباقی" })
            Assert.Contains(t, v);

        // ۳) ستون‌هایش مو‌به‌مو ستون‌های جدولِ اصلی
        var live = SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "Views", "Sections", "CompanyPageView.axaml"));
        Assert.DoesNotContain("Header=\"📦\"", live);
        Assert.DoesNotContain("Header=\"📦\"", v);
        foreach (var h in new[] { "تاریخ", "نام", "خرید (تن)", "قیمت تن ($)", "کل ($)",
                                  "نرخ", "کل (افغانی)", "رسید", "واحدِ رسید", "الباقی", "الباقیِ دالر" })
        {
            Assert.Contains("Header=\"" + h + "\"", live);
            Assert.Contains("Header=\"" + h + "\"", v);
        }

        // ۴) خریدهای مربوطِ همان بازه، و جست‌وجو
        Assert.Contains("OpenPurchasesCommand", v);
        Assert.Contains("{Binding Search}", v);

        // ۵) و هر دو تیل یک‌جا — نه یک صفحه برای پطرول و یک صفحه برای دیزل
        var vm = SrcText.Read(Path.Combine(root, "PumpYaqobi.App", "ViewModels", "Sections", "CompanyPagesViewModel.cs"));
        Assert.DoesNotContain("arcs.Where(h => h.Fuel == fuel)", vm);
        Assert.Contains("arcs.OrderByDescending(h => h.Id)", vm);
    }
}
