using Microsoft.EntityFrameworkCore;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Application.Localization;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;
public class MoreChecks
{
    [Fact]
    public async Task MixedFuelTwoMonthsReopenedPrecision()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pump-dates-{Guid.NewGuid():N}", "pump.db");
        AppHost Open()
        {
            var h = new AppHost(path); if (h.Auth.NeedsFirstRun()) h.Auth.CreateFirstAdmin("1234"); h.Auth.SignIn("admin", "1234"); return h;
        }
        var h = Open();
        string earlier = "1404/12/28", today = "1405/01/03";
        var first = await h.WaraqData.OpenOrCreateAsync(earlier, "test");
        var later = await h.WaraqData.OpenOrCreateAsync(today, "test");
        decimal p = 0m, d = 0m, expected = 0m;
        for (int i = 1; i <= 10; i++)
        {
            var fuel = i % 2 == 0 ? FuelType.Diesel : FuelType.Petrol;
            var start = Shamsi.Num("۱٬۰۰۰٫۱۲۵");
            var end = Shamsi.Num("۱٬۰۱۰٫۸۷۵") + i;
            var price = i % 2 == 0 ? 63.25m : 60.14m;
            var test = 0.125m;
            var result = await h.ParchaData.SaveShiftFlowAsync(new ShiftSaveRequest(fuel, ShiftKind.Day,
                i % 2 == 0 ? "۱۴۰۴/۱۲/۲۸" : earlier, "آزمایشی", i, start, end, price, 0, 0, 0, "", 55, true, TestLiters: test));
            Assert.True(result.Ok, result.Error);
            Assert.Equal(10.625m + i, result.Shift!.Sale);
            if (i % 2 == 0) d += 10.625m + i; else p += 10.625m + i;
            expected += (10.625m + i) * price;
        }
        var reopened = Open();
        await using var db = reopened.Db.Create();
        Assert.Equal(2, await db.WaraqEntries.CountAsync());
        var w = await reopened.WaraqData.LoadAsync(first.Id);
        var s = w!.Shifts.Single(x => x.Kind == ShiftKind.Day);
        Assert.Equal(Enumerable.Range(1, 10), s.Pumps.Select(x => x.Num).OrderBy(x => x));
        var all = reopened.Waraq.ShiftTotals(s);
        Assert.Equal(p, all.PetrolLiters); Assert.Equal(d, all.DieselLiters); Assert.Equal(expected, all.Sales);
        Assert.Equal(Math.Round(expected, 0, MidpointRounding.AwayFromZero), Assert.Single(await db.SafeEntries.ToListAsync()).Amount);
        var w2 = await reopened.WaraqData.LoadAsync(later.Id);
        Assert.Empty(w2!.Shifts.SelectMany(x => x.Pumps).Where(x => x.End > 0));
    }

    [Fact]
    public void VerifyNames()
    {
        var a = new Debtor { Name = "محمد هارون" }; var b = new Debtor { Name = "احمد هارون" };
        var people = new[] { a, b };
        Assert.Null(PostingService.MatchWaraqName(people, "/هارون بابت نان").Found);
        Assert.Same(a, PostingService.MatchWaraqName(people, "محمد هارون").Found!.Value.Person);
        Assert.Same(b, PostingService.MatchWaraqName(people, "احمد هارون دیزل").Found!.Value.Person);
        Assert.Null(PostingService.MatchWaraqName(people, "نام ناشناس").Found);
        Console.WriteLine("Partial without slash chose " + PostingService.MatchWaraqName(people, "هارون").Found?.Person.Name);
    }
}
