using Microsoft.EntityFrameworkCore;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

public class ParchaBackdateTests
{
    [Theory]
    [InlineData(FuelType.Diesel, ShiftKind.Day)]
    [InlineData(FuelType.Diesel, ShiftKind.Night)]
    [InlineData(FuelType.Petrol, ShiftKind.Day)]
    public async Task NewCardForEarlierDateKeepsBothPumpsInTheOriginalSheet(FuelType fuel, ShiftKind kind)
    {
        var host = new AppHost(Path.Combine(Path.GetTempPath(), $"pump-date-{Guid.NewGuid():N}", "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        const string past = "1404/12/28";
        const string later = "1405/01/03";
        async Task Save(string date, int pump)
        {
            var result = await host.ParchaData.SaveShiftFlowAsync(new ShiftSaveRequest(
                fuel, kind, date, "کریم", pump, 100m, 150.25m, 60m, 100m, 0m, 0m, "", 40m, true));
            Assert.True(result.Ok, result.Error);
        }
        await Save(past, 1);
        await Save(later, 3);
        var original = await host.WaraqData.OpenOrCreateAsync(past, "");
        var vm = new ParchaSectionViewModel(host) { IsDiesel = fuel == FuelType.Diesel };
        await vm.EnsureLoadedAsync();
        vm.PaDate = past;
        await SaveGuard.FlushAllAsync(TimeSpan.FromSeconds(30));
        var form = kind == ShiftKind.Day ? vm.Day : vm.Night;
        form.Name = "احمد";
        form.PumpNum = "2";
        form.Start = "200";
        form.End = "220.75";
        form.Test = "0.50";
        form.Debt = "120";
        form.Price = "60";
        await form.SaveCommand.ExecuteAsync(null);

        await using var db = host.Db.Create();
        var sheet = Assert.Single(await db.WaraqEntries.Where(w => w.DateKey == original.DateKey).ToListAsync());
        Assert.Equal(original.Id, sheet.Id);
        var shift = await db.WaraqShifts.Include(s => s.Pumps)
            .SingleAsync(s => s.WaraqId == sheet.Id && s.Kind == kind);
        Assert.Equal(new[] { 1, 2 }, shift.Pumps.Select(p => p.Num).OrderBy(n => n).ToArray());
        Assert.Equal(2, await db.Reports.CountAsync(r => r.DateKey == original.DateKey && r.Fuel == fuel));
        var totals = new WaraqService().ShiftTotals(shift);
        Assert.Equal(70.50m, totals.PetrolLiters + totals.DieselLiters);
        Assert.Equal(220m, totals.DeclaredDebt);
        Assert.Equal(4230m, totals.Sales);
        var other = await db.WaraqPumps.Include(p => p.Shift).SingleAsync(p => p.Shift!.WaraqId != sheet.Id);
        Assert.Equal(3, other.Num);
        Assert.Equal(150.25m, other.End);
    }

    [Fact]
    public async Task EditingOneDieselShiftTwiceLeavesTheOtherPumpUntouched()
    {
        var host = new AppHost(Path.Combine(Path.GetTempPath(), $"pump-edit-{Guid.NewGuid():N}", "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var request = new ShiftSaveRequest(FuelType.Diesel, ShiftKind.Day, "1404/12/28",
            "احمد", 1, 10m, 30m, 60m, 0m, 0m, 0m, "", 40m, false, LoadedDieselShiftId: 0);
        var first = await host.ParchaData.SaveShiftFlowAsync(request);
        var second = await host.ParchaData.SaveShiftFlowAsync(request with { PumpNum = 2, End = 50m });
        Assert.NotEqual(first.Report!.Id, second.Report!.Id);
        var edit = request with { End = 35.25m, LoadedDieselShiftId = first.Shift!.Id };
        for (int i = 0; i < 2; i++)
        {
            var saved = await host.ParchaData.SaveShiftFlowAsync(edit);
            Assert.Equal(first.Report.Id, saved.Report!.Id);
        }
        await using var db = host.Db.Create();
        Assert.Single(await db.WaraqEntries.ToListAsync());
        var pumps = await db.WaraqPumps.OrderBy(p => p.Num).ToListAsync();
        Assert.Equal(new[] { 35.25m, 50m }, pumps.Select(p => p.End).ToArray());
        Assert.Equal(3915m, Assert.Single(await db.SafeEntries.ToListAsync()).Amount);
    }
}
