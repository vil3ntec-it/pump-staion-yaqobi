using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using Xunit;

namespace PumpYaqobi.Tests;

public class MonthPurchaseTests
{
    [Fact]
    public async Task Statement_streams_shifts_and_matches_original_counts_profit_and_tank_balances()
    {
        var host = new PumpYaqobi.App.Services.AppHost(
            Path.Combine(Directory.CreateTempSubdirectory("month-shifts-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        await using var db = host.Db.Create();
        string?[] dates = [null, "bad", "1404/12/1", "1405/1", "۱۴۰۵/۰۱/۰۲", "1405/01/30", "1406/01/01"];
        var reports = Enumerable.Range(1, 525).Select(i => new ParchaReport
        {
            DateShamsi = dates[i % dates.Length], Fuel = i % 2 == 0 ? FuelType.Petrol : FuelType.Diesel,
            DayShift = i % 3 == 0 ? null : new ShiftData { Sale = i * 0.00234m, Money = i * .1m, Profit = i * -.005m },
            NightShift = i % 5 == 0 ? null : new ShiftData { Sale = 0m, Money = .001m, Profit = 1.123456789m }
        }).ToList();
        db.Reports.AddRange(reports);
        db.Reports.Add(new ParchaReport { DateShamsi = "1401/01/01" });
        await db.SaveChangesAsync();
        db.ShiftDataSet.Remove(reports[0].DayShift!);
        reports[1].NightShift!.Money += .01234567m;
        db.Reports.Remove(reports[2]);
        await db.SaveChangesAsync();
        var source = await host.Tools.MonthSourceAsync();
        var compact = await host.Tools.MonthlyStatementAsync();
        var calc = new MonthReportService();
        var pump = new PumpMonthlyService();
        var keys = calc.AllKeys(source, "1405/01/02");
        Assert.Equal(keys, calc.AllKeys(compact, "1405/01/02"));
        Assert.InRange(compact.Reports.Count, 1, dates.Length * 2 + 1);
        foreach (var key in keys.Append(MonthReportService.NoDate))
        {
            Assert.Equal(calc.Compute(source, key), calc.Compute(compact, key));
            foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
                Assert.Equal(pump.Tank(fuel, key, source.Purchases, source.Reports),
                             pump.Tank(fuel, key, compact.Purchases, compact.Reports));
        }
    }

    [Fact]
    public async Task Expense_total_refreshes_after_updates_and_keeps_expression_and_month_filters()
    {
        var host = new PumpYaqobi.App.Services.AppHost(
            Path.Combine(Directory.CreateTempSubdirectory("expense-sum-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var ledger = host.ExpenseLedger;
        var first = new Expense { DateShamsi = "1405/01/01", Amount = .10000001m };
        var second = new Expense { DateShamsi = "1405/02/01", Amount = 3.01m };
        await using var db = host.Db.Create();
        db.Expenses.AddRange(first, second);
        await db.SaveChangesAsync();
        Assert.Equal(3.11000001m, await ledger.SumAsync(e => e.Amount));
        Assert.Equal(3.11000001m, await ledger.SumAsync(e => e.Amount));
        first.Amount += .01m;
        db.Remove(second);
        await db.SaveChangesAsync();
        Assert.Equal(.11000001m, await ledger.SumAsync(e => e.Amount));
        Assert.Equal(.22000002m, await ledger.SumAsync(e => e.Amount * 2));
        Assert.Equal(0m, await ledger.SumAsync(e => e.Amount, "1405/02"));
        using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={host.Db.DbPath};Pooling=False");
        other.Open();
        using var cmd = other.CreateCommand();
        cmd.CommandText = "UPDATE Expenses SET Amount='1234.00012345' WHERE DeletedAt IS NULL";
        Assert.Equal(1, cmd.ExecuteNonQuery());
        Assert.Equal(1234.00012345m, await ledger.SumAsync(e => e.Amount));
        db.Expenses.AddRange(Enumerable.Range(1, 230).Select(i =>
            new Expense { DateShamsi = "1405/01/02", Amount = i % 2 == 0 ? 1.000000001m : -.000000001m }));
        await db.SaveChangesAsync();
        Assert.Equal(1349.00012345m, await ledger.SumAsync(e => e.Amount));
        db.Expenses.Add(new Expense { DateShamsi = "1405/01/02", Amount = -.000000000000000000000001m });
        await db.SaveChangesAsync();
        Assert.Equal(1349.00012345m - .000000000000000000000001m, await ledger.SumAsync(e => e.Amount));
    }

    [Fact]
    public async Task Statement_streams_cash_ledgers_and_preserves_months_and_decimals()
    {
        var host = new PumpYaqobi.App.Services.AppHost(
            Path.Combine(Directory.CreateTempSubdirectory("monthly-cash-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        await using var db = host.Db.Create();
        string[] dates = ["", "bad", "1404/12/1", "1405/1", "۱۴۰۵/۰۱/۰۲", "1405/01/30", "1406/01/01"];
        var expenses = new List<Expense>();
        for (int i = 0; i < 301; i++)
        {
            var d = dates[i % dates.Length];
            var amount = (i - 53) * .010700003m;
            expenses.Add(new Expense { DateShamsi = d, Amount = amount });
            db.ExtraIncomes.Add(new ExtraIncome { DateShamsi = d, Amount = amount * .7m });
            db.SafeEntries.Add(new SafeEntry { DateShamsi = d, Amount = amount * 7m,
                Currency = i % 5 == 0 ? Currency.Usd : Currency.Afn, Kind = i % 2 == 0 ? SafeEntryKind.Bardagi : SafeEntryKind.Mandagi });
        }
        db.Expenses.AddRange(expenses);
        await db.SaveChangesAsync();
        expenses[11].DateShamsi = "1402/03/02";
        expenses[15].Amount = 19.00000001m;
        db.Expenses.Remove(expenses[16]);
        await db.SaveChangesAsync();
        var original = await host.Tools.MonthSourceAsync();
        var compact = await host.Tools.MonthlyStatementAsync();
        Assert.Equal(300, original.Expenses.Count);
        Assert.InRange(compact.Expenses.Count, 1, dates.Length + 1);
        Assert.InRange(compact.ExtraIncomes.Count, 1, dates.Length);
        Assert.InRange(compact.SafeEntries.Count, 1, dates.Length * 4);
        var calc = new MonthReportService();
        var keys = calc.AllKeys(original, "1405/01/02");
        Assert.Equal(keys, calc.AllKeys(compact, "1405/01/02"));
        foreach (var key in keys.Append(MonthReportService.NoDate))
            Assert.Equal(calc.Compute(original, key), calc.Compute(compact, key));
    }

    [Fact]
    public async Task Statement_matches_the_original_database_read_after_an_edit_and_a_soft_delete()
    {
        var host = new PumpYaqobi.App.Services.AppHost(
            Path.Combine(Directory.CreateTempSubdirectory("month-read-").FullName, "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        await using var db = host.Db.Create();
        var buys = Enumerable.Range(1, 601).Select(i => new FuelPurchase
        {
            Fuel = i % 4 == 0 ? FuelType.Diesel : FuelType.Petrol,
            DateShamsi = "1404/11/01", Liters = i * .135m,
            TotalUsd = i * .471m, TotalAfn = i * 13.458m
        }).ToList();
        db.FuelPurchases.AddRange(buys);
        await db.SaveChangesAsync();
        buys[0].DateShamsi = "1403/07/14";
        buys[1].Liters += .032m;
        db.FuelPurchases.Remove(buys[3]);
        await db.SaveChangesAsync();
        var original = await host.Tools.MonthSourceAsync();
        var compact = await host.Tools.MonthlyStatementAsync();
        Assert.Equal(600, original.Purchases.Count);
        Assert.Equal(3, compact.Purchases.Count);
        var calc = new MonthReportService();
        foreach (var key in new[] { "1404/11", "1403/07" })
            Assert.Equal(calc.Compute(original, key), calc.Compute(compact, key));
    }

    [Fact]
    public void Monthly_purchase_totals_match_original_statement_and_opening_and_closing_tanks()
    {
        string[] dates = ["", "bad", "1404/12/1", "1405/1", "۱۴۰۵/۰۱/۰۲", "1405/01/30", "1405/12/29", "1406/01/01"];
        var purchases = Enumerable.Range(1, 10003).Select(i => new FuelPurchase
        {
            Fuel = i % 3 == 1 ? FuelType.Diesel : FuelType.Petrol,
            DateShamsi = dates[i % dates.Length],
            Liters = (i - 11) / 1000m, TotalUsd = i * .031m, TotalAfn = (i - 53) * .0199m
        }).ToList();
        var original = new MonthReportSource([], [], [], purchases, [], [], []);
        var compact = original with { Purchases = MonthReportService.MonthlyPurchases(purchases) };
        Assert.True(compact.Purchases.Count <= dates.Length * 2);
        var calc = new MonthReportService();
        var pump = new PumpMonthlyService();
        var keys = calc.AllKeys(original, "1405/01/02");
        Assert.Equal(keys, calc.AllKeys(compact, "1405/01/02"));
        foreach (var key in keys)
        {
            Assert.Equal(calc.Compute(original, key), calc.Compute(compact, key));
            foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
                Assert.Equal(pump.Tank(fuel, key, purchases, []), pump.Tank(fuel, key, compact.Purchases, []));
        }
        Assert.Throws<OperationCanceledException>(() =>
            MonthReportService.MonthlyPurchases(purchases, new CancellationToken(true)));
    }
}
