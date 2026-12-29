using Microsoft.EntityFrameworkCore;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.Tests;

public class DenseLedgerTests
{
    [Fact]
    public void MonthListSeeksTheActiveMonthIndexForBothBounds()
    {
        var factory = new PumpDbFactory(Path.Combine(Directory.CreateTempSubdirectory("months-plan-").FullName, "pump.db"));
        factory.EnsureReady();
        using var db = factory.Create();
        db.Database.OpenConnection();
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        var method = typeof(LedgerService<Expense>).GetMethod("MonthKeysSql",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        cmd.CommandText = "EXPLAIN QUERY PLAN " + (string)method.Invoke(null, new object[] { db })!;
        using var reader = cmd.ExecuteReader();
        var plan = new List<string>();
        while (reader.Read()) plan.Add(reader.GetString(3));
        Assert.Equal(2, plan.Count(x => x.Contains("IX_Expenses_ActiveMonthDate")));
        Assert.DoesNotContain(plan, x => x.Contains("ActiveHistory"));
    }

    [Theory]
    [InlineData("1404/", "IX_Expenses_ActiveYearDate")]
    [InlineData("", "IX_Expenses_DateKey")]
    [InlineData("1404/05", "IX_Expenses_ActiveMonthDate")]
    public void ExpenseWindowUsesIndexForDateAndIdTies(string filter, string index)
    {
        var factory = new PumpDbFactory(Path.Combine(Directory.CreateTempSubdirectory("dense-plan-").FullName, "pump.db"));
        factory.EnsureReady();
        using var db = factory.Create();
        db.Database.OpenConnection();
        // Test the actual EF translation, including the offset probe. Handwritten
        // EXPLAIN can silently differ from EF's expression and miss a full sort.
        var method = typeof(LedgerService<Expense>).GetMethod("Window",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var window = (IQueryable<Expense>)method.Invoke(null, new object[] { db, filter })!;
        var ordered = window.OrderBy(x => x.DateKey).ThenBy(x => x.Id);
        foreach (var query in new IQueryable[] {
            ordered.Skip(LedgerService<Expense>.InlineRows).Select(x => x.Id).Take(1),
            ordered.Take(257), window.OrderByDescending(x => x.DateKey).ThenByDescending(x => x.Id).Take(257) })
        {
            using var cmd = query.CreateDbCommand();
            Assert.Contains("DeletedAt", cmd.CommandText);
            cmd.CommandText = "EXPLAIN QUERY PLAN " + cmd.CommandText;
            using var reader = cmd.ExecuteReader();
            var plan = new List<string>();
            while (reader.Read()) plan.Add(reader.GetString(3));
            Assert.Contains(plan, x => x.Contains(index));
            Assert.DoesNotContain(plan, x => x.Contains("TEMP B-TREE"));
        }
    }

    [Fact]
    public async Task AnnualTotalsAndListsSeekOnlyTheSelectedYear()
    {
        var host = new AppHost(Path.Combine(Directory.CreateTempSubdirectory("annual-read-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var ledger = host.ExpenseLedger;
        await ledger.AddAsync(new Expense { DateShamsi = "1403/12/29", Amount = 702m });
        var b = await ledger.AddAsync(new Expense { DateShamsi = "1404/12/29", Amount = 22.003m });
        var a = await ledger.AddAsync(new Expense { DateShamsi = "1404/01/01", Amount = .015m });
        var deleted = await ledger.AddAsync(new Expense { DateShamsi = "1404/01/01", Amount = 500m });
        await ledger.DeleteAsync(deleted.Id);
        await ledger.AddAsync(new Expense { DateShamsi = "1405/01/01", Amount = 63m });
        Assert.Equal(22.018m, await ledger.SumAsync(x => x.Amount, "1404/"));
        Assert.Equal(new[] { a.Id, b.Id }, (await ledger.ListAsync("1404/")).Select(x => x.Id));
        Assert.Equal(new[] { a.Id, b.Id }, await ledger.SelectAsync(x => x.Id, "1404/"));
        Assert.Equal(787.018m, await ledger.SumAsync(x => x.Amount));
        using var db = host.Db.Create();
        db.Database.OpenConnection();
        var method = typeof(LedgerService<Expense>).GetMethod("FilteredRows",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var rows = (IQueryable<Expense>)method.Invoke(null, new object[] {db, "1404/"})!;
        foreach (var query in new IQueryable[] { rows.Select(x => x.Amount),
            rows.OrderBy(x => x.DateKey).ThenBy(x => x.Id) })
        {
            using var cmd = query.CreateDbCommand();
            cmd.CommandText = "EXPLAIN QUERY PLAN " + cmd.CommandText;
            using var reader = cmd.ExecuteReader();
            var plan = new List<string>();
            while (reader.Read()) plan.Add(reader.GetString(3));
            Assert.Contains(plan, line => line.Contains("SEARCH") && line.Contains("IX_Expenses_ActiveYearDate"));
            Assert.DoesNotContain(plan, line => line.Contains("TEMP B-TREE"));
        }
    }

    [Fact]
    public async Task NavigationKeepsWholeMonthTotalsAndPendingEdits()
    {
        var host = new AppHost(Path.Combine(Directory.CreateTempSubdirectory("dense-test-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var svc = host.ExpenseLedger;
        var old = await svc.AddAsync(new Expense { DateShamsi = "1404/01/01", Amount = 2.75m });
        var first = await svc.AddAsync(new Expense { DateShamsi = "1404/02/01", Amount = 0.125m });
        const int count = 20240;
        await using (var db = host.Db.Create())
        {
            // Many equal dates, a date boundary within the first page, and one
            // deleted entry exactly where the next page would otherwise start.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                WITH RECURSIVE seq(v) AS (VALUES(1) UNION ALL SELECT v+1 FROM seq WHERE v<{count})
                INSERT INTO Expenses (SyncUid,DateShamsi,DateKey,MonthKey,Amount,CreatedAt,UpdatedAt,DeletedAt)
                SELECT 'd' || v, CASE WHEN v<100 THEN '1404/02/01' ELSE '1404/02/02' END,
                       CASE WHEN v<100 THEN 14040201 ELSE 14040202 END, '1404/02', '0.125',
                       '2026-01-01','2026-01-01',CASE WHEN v=256 THEN '2026-02-01' END FROM seq
                """);
        }
        var months = await svc.MonthsAsync();
        Assert.Contains("1404/01", months);
        Assert.Contains("1404/02", months);
        var sec = new ExpenseSectionViewModel(host);
        Assert.Null(sec.PresentedPage);
        sec.IsShown = true;
        Assert.Same(sec, sec.PresentedPage);
        await sec.EnsureLoadedAsync();
        sec.Month = "1404/02";
        var stopped = sec.TotalsTask;
        sec.IsShown = false;
        await stopped.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(sec.TotalsReady);
        sec.IsShown = true;
        Assert.NotSame(stopped, sec.TotalsTask);
        await sec.TotalsTask;
        Assert.True(sec.IsPaged);
        Assert.True(sec.TotalsReady);
        Assert.Equal(count * 0.125m, sec.Total);
        Assert.Equal(256, sec.Rows.Count);
        Assert.Equal(first.Id, sec.Rows[0].Entity.Id);
        sec.Month = "1404/01";
        Assert.Equal(2.75m, sec.Total);
        sec.Month = "1404/02";
        await sec.TotalsTask;
        Assert.Equal(count * 0.125m, sec.Total);
        var next = sec.Rows[^1].Entity.Id + 2;
        sec.Rows[0].AmountText = "9";
        await sec.NextPageCommand.ExecuteAsync(null);
        await sec.TotalsTask;
        Assert.Equal(next, sec.Rows[0].Entity.Id);
        Assert.Equal(count * 0.125m + 8.875m, sec.Total);
        await sec.PreviousPageCommand.ExecuteAsync(null);
        Assert.Equal(first.Id, sec.Rows[0].Entity.Id);
        Assert.Equal(9m, sec.Rows[0].Entity.Amount);
        Assert.False(sec.HasPreviousPage);
        await sec.LastPageCommand.ExecuteAsync(null);
        Assert.False(sec.HasNextPage);
        Assert.Equal(first.Id + count, sec.Rows[^1].Entity.Id);
        var full = svc.ReportRows("1404/02");
        Assert.Equal(count, full.Count);
        Assert.Equal(count * 0.125m + 8.875m, full.Sum(r => r.Amount));
        sec.Month = "1404/*";
        sec.Month = "1404/01";
        Assert.Equal(old.Id, Assert.Single(sec.Rows).Entity.Id);
        Assert.False(sec.IsPaged);
        Assert.Equal(2.75m, sec.Total);
        Assert.Equal(count * 0.125m + 8.875m + 2.75m, await svc.SumAsync(x => x.Amount, "1404/"));
    }

    [Fact]
    public async Task PageAndStreamUseTheActiveLedgerAndRespectCancellation()
    {
        var host = new AppHost(Path.Combine(Directory.CreateTempSubdirectory("dense-test-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var ledger = host.RetailLedger;
        var r = await ledger.AddAsync(new RetailRow { DateShamsi = "1404/01/03", Liters = 10.75m, PricePerLiter = 62m });
        var s = await ledger.AddAsync(new RetailRow { DateShamsi = "1404/01/02", ByMoney = true,
            Bardagi = 8.25m, Liters = 200m, Rasid = 2.25m });
        var page = await ledger.ReadPageAsync("1404/");
        Assert.Equal(new[] { s.Id, r.Id }, page.Items.Select(x => x.Id));
        var summary = ledger.FoldSummary("1404/", host.Retail.Summarize, CancellationToken.None);
        Assert.Equal(10.75m, summary.Liters);
        Assert.Equal(672.50m, summary.Albaqi);
        var printable = ledger.ReportRows("1404/");
        await ledger.DeleteAsync(s.Id);
        Assert.Throws<InvalidOperationException>(() => printable.ToArray());
        Assert.Equal(r.Id, Assert.Single((await ledger.ReadPageAsync("1404/01")).Items).Id);
        var safe = host.SafeLedger;
        await safe.AddAsync(new SafeEntry { DateShamsi = "1404/01/04", Kind = SafeEntryKind.Mandagi,
            Currency = Currency.Usd, Amount = 5.0125m });
        await safe.AddAsync(new SafeEntry { DateShamsi = "1404/01/05", Kind = SafeEntryKind.Bardagi,
            Currency = Currency.Afn, Amount = 11.5m });
        var calc = new PumpYaqobi.Application.Services.SafeService();
        Assert.Equal(calc.Summarize(await safe.ListAsync(null)),
            safe.FoldSummary(null, calc.Summarize, CancellationToken.None));
        var exchange = host.ExchangeLedger;
        await exchange.AddAsync(new ExchangeRow { DateShamsi = "1404/01/04", Amount = 120.02m, Rate = 71.31m, Bardagi = 3.25m });
        await exchange.AddAsync(new ExchangeRow { DateShamsi = "1404/01/05", Amount = 2m, Rate = 0m, Bardagi = 0.01m });
        var fx = new PumpYaqobi.Application.Services.ExchangeService();
        Assert.Equal(fx.Summarize(await exchange.ListAsync(null)),
            exchange.FoldSummary(null, fx.Summarize, CancellationToken.None));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ledger.ReadPageAsync("1404/01", ct: new CancellationToken(true)));
    }
}
