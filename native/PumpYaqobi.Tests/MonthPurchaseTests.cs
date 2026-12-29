using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using Xunit;

namespace PumpYaqobi.Tests;

public class MonthPurchaseTests
{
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
