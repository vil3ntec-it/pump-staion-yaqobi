using Microsoft.EntityFrameworkCore;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

[Collection(AppHostCollection.Name)]
public class DebtorDirectoryTests
{
    private static string TempFile() => Path.Combine(Directory.CreateTempSubdirectory("fb-cards-").FullName, "test.db");

    [Fact]
    public async Task LargeCardsUsePlaceholdersUntilOriginalRollupIsAvailable()
    {
        var host = new AppHost(TempFile());
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var person = await host.Debtors.AddDebtorAsync("First", "", false);
        var sub = await host.Debtors.AddSubAccountAsync(person.Id, "Second");
        await host.Debtors.SaveRowAsync(new DebtRow { FuelAccountId = person.MainAccount.Id,
            Liters = 20.25m, PricePerLiter = 61.5m, DateShamsi = "1403/02/01" });
        Assert.False((await host.Debtors.DirectoryCardsAsync(false, "", null, default)).TotalsPending);
        await using (var db = host.Db.Create())
        {
            db.DebtRows.Add(new DebtRow { Id = 100001, MoneyAccountId = sub.Id, ByMoney = true,
                Bardagi = 110.75m, Rasid = 0.25m });
            await db.SaveChangesAsync();
        }

        var page = await host.Debtors.DirectoryCardsAsync(false, "", null, default);
        Assert.True(page.TotalsPending);
        Assert.Equal(2, page.Accounts[person.Id].Count);
        var pending = new DebtorCardViewModel(person, page.Accounts[person.Id], host.Debt, pending: true);
        Assert.True(pending.TotalsPending);
        Assert.Contains("…", pending.MoneyText);
        Assert.Equal("…", pending.MeterText);
        Assert.False(pending.IsAlarm);

        await using (var db = host.Db.Create())
        {
            // Include a row matching both arms. The previous OR admitted it only once.
            db.DebtRows.Add(new DebtRow { FuelAccountId = person.MainAccount.Id, MoneyAccountId = sub.Id,
                Liters = 2.75m, PricePerLiter = 55.5m, DateShamsi = "1403/02/01" });
            await db.SaveChangesAsync();
        }
        var rows = await host.Debtors.CardTotalsAsync(new() { person.Id }, default);
        var all = await host.Debtors.CardAccountsAsync();
        var unfiltered = new DebtorCardViewModel(person, all[person.Id], host.Debt);
        var complete = await host.Debtors.PageAsync(false);
        Assert.False(complete.TotalsPending);
        var expected = new DebtorCardViewModel(person, complete.Accounts[person.Id], host.Debt);
        var actual = new DebtorCardViewModel(person, rows[person.Id], host.Debt);
        Assert.Equal((unfiltered.MoneyText, unfiltered.PetrolText, unfiltered.DieselText, unfiltered.Meter, unfiltered.Status),
                     (actual.MoneyText, actual.PetrolText, actual.DieselText, actual.Meter, actual.Status));
        Assert.Equal((expected.MoneyText, expected.PetrolText, expected.DieselText, expected.Meter, expected.Status),
                     (actual.MoneyText, actual.PetrolText, actual.DieselText, actual.Meter, actual.Status));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            host.Debtors.CardTotalsAsync(new() { person.Id }, stop.Token));
    }

    [Fact]
    public async Task RapidReportChangesKeepUnitsAndExcludeNoInvoiceAccounts()
    {
        var host = new AppHost(TempFile());
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        var person = await host.Debtors.AddDebtorAsync("Fuel", "", false);
        var sub = await host.Debtors.AddSubAccountAsync(person.Id, "Second");
        var hidden = await host.Debtors.AddDebtorAsync("Excluded", "", true);
        await host.Debtors.SaveRowAsync(new DebtRow { FuelAccountId = person.MainAccount.Id, Liters = 20.25m,
            DateShamsi = "1403/02/01", PricePerLiter = 61.5m });
        await host.Debtors.SaveRowAsync(new DebtRow { FuelAccountId = sub.Id, Liters = 3.125m,
            DateShamsi = "1403/01/01", Fuel = FuelType.Diesel, PricePerLiter = 55m });
        await host.Debtors.SaveRowAsync(new DebtRow { FuelAccountId = hidden.MainAccount.Id, Liters = 999m });

        var report = new OldLoansSectionViewModel(host);
        Assert.False(report.PdfCommand.CanExecute(null));
        var first = report.OnActivatedAsync();
        report.FilterIndex = 2;
        await report.OnActivatedAsync();
        await first;
        Assert.Empty(report.Rows);
        Assert.True(report.PdfCommand.CanExecute(null));

        report.FilterIndex = 1;
        await report.OnActivatedAsync();
        var row = Assert.Single(report.Rows).Row;
        Assert.Equal(person.Id, row.Person.Id);
        Assert.False(row.Figures.IsMoney);
        Assert.Equal(23.375m, row.Figures.Albaqi);
        for (int i = 0; i < 4; i++)
        {
            var pending = report.OnActivatedAsync();
            report.FilterIndex = 2;
            await Task.WhenAll(pending, report.OnActivatedAsync());
            Assert.Empty(report.Rows);
            Assert.EndsWith("افغانی", report.TotalText);
            report.FilterIndex = 1;
            await report.OnActivatedAsync();
            Assert.Equal(23.375m, Assert.Single(report.Rows).Row.Figures.Albaqi);
            Assert.EndsWith("لیتر", report.TotalText);
        }
        var members = new MembershipSectionViewModel(host);
        await members.OnActivatedAsync();
        Assert.Equal("Fuel", Assert.Single(members.Rows).Name);
        var summary = new DebtSummarySectionViewModel(host, false);
        await summary.OnActivatedAsync();
        Assert.Equal(row.Figures, Assert.Single(summary.Rows).Row.Figures);
    }

    [Fact]
    public async Task CurrentReportKeepsInsertionOrderAcrossDatesAndFuels()
    {
        var host = new AppHost(TempFile());
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin","1234");
        await using var db = host.Db.Create();
        var backdated = new ParchaReport { Fuel=FuelType.Petrol, DateKey=14050101, ReportNum=2,
            DayShift = new ShiftData(), NightShift = new ShiftData() };
        db.Reports.Add(new ParchaReport { Fuel=FuelType.Petrol, DateKey=14050201, ReportNum=1 });
        await db.SaveChangesAsync();
        db.Reports.Add(backdated);
        await db.SaveChangesAsync();
        db.Reports.Add(new ParchaReport { Fuel=FuelType.Diesel, DateKey=14050301, ReportNum=3 });
        await db.SaveChangesAsync();
        var latest = await host.ParchaData.CurrentAsync(FuelType.Petrol);
        Assert.Equal(backdated.Id,latest?.Id);
        Assert.Equal(backdated.DayShift.Id,latest?.DayShift?.Id);
        Assert.Equal(backdated.NightShift.Id,latest?.NightShift?.Id);
        Assert.Equal(3,(await host.ParchaData.CurrentAsync(FuelType.Diesel))?.ReportNum);
    }

    [Fact]
    public async Task PagesKeepIdenticalNamesSeparateAndOpenOffPageById()
    {
        var host = new AppHost(TempFile());
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        await using (var db = host.Db.Create())
        {
            for (var i = 0; i < DebtorService.DirectorySize + 5; i++)
                db.Debtors.Add(new Debtor { Name = "A", Phone = i % 2 == 0 ? null : "700", LegacyId="f"+i,
                    MainAccount = new DebtAccount() });
            await db.SaveChangesAsync();
        }
        var last = await host.Debtors.AddDebtorAsync("کریم", "0745999", false);
        var section = new DebtSectionViewModel(host);
        await section.EnsureLoadedAsync();
        Assert.Equal(DebtorService.DirectorySize, section.Cards.Count);
        var ids = section.Cards.Select(c => c.Entity.Id).ToHashSet();
        await section.TurnPageCommand.ExecuteAsync("+");
        Assert.Equal(6, section.Cards.Count);
        Assert.All(section.Cards, c => Assert.True(ids.Add(c.Entity.Id)));
        Assert.Contains(last.Id, ids);
        await section.TurnPageCommand.ExecuteAsync("-");
        Assert.False(section.CanGoBack);
        await section.OpenByNumberAsync(DebtorService.DirectorySize + 6);
        Assert.Equal(last.Id, section.Person?.Entity.Id);
        section.PersonOpen = false;
        await section.OpenByNumberAsync(DebtorService.DirectorySize + 7);
        Assert.False(section.PersonOpen);
        section.Search = "A";
        await section.RefreshAsync();
        await section.OpenByNumberAsync(DebtorService.DirectorySize + 5);
        Assert.True(section.PersonOpen);
        Assert.Equal("A", section.Person?.Entity.Name);
        section.PersonOpen = false;
        await section.OpenByNumberAsync(DebtorService.DirectorySize + 6);
        Assert.False(section.PersonOpen);
        section.Search = "unused";
        section.Search = "ریم";
        await section.RefreshAsync();
        Assert.Equal(last.Id, Assert.Single(section.Cards).Entity.Id);
        section.Search = "";
        await section.RefreshAsync();
        var other = await host.Debtors.AddDebtorAsync("Different directory", "", true);
        await section.OpenPersonAsync(other.Id);
        Assert.False(section.PersonOpen);
        var firstVisible = section.Cards[0];
        await section.OpenPersonAsync(last.Id);
        Assert.Same(firstVisible, section.Cards[0]);
        Assert.Equal(last.Id, section.Person?.Entity.Id);
        Assert.True(section.PersonOpen);
        section.IsShown = true;
        section.IsShown = false;
    }

    [Fact]
    public async Task IndexResumeEditsAndFilteredBalancesMatchFullResults()
    {
        var f = new PumpDbFactory(TempFile());
        f.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "Synthetic");
        var p = new PermissionService(session);
        var service = new DebtorService(f, p, new TrashService(f, p, session));
        var a = await service.AddDebtorAsync("A\"BC  صرافی کریم", "07001234", false);
        var b = await service.AddDebtorAsync("صرافی کریم", "07001234", true);
        var sub = await service.AddSubAccountAsync(a.Id, "دوم");
        await service.SaveRowAsync(new DebtRow { FuelAccountId = a.MainAccount.Id, Liters=1.25m, PricePerLiter=60.01m, Rasid=15.2m });
        await service.SaveRowAsync(new DebtRow { MoneyAccountId = sub.Id, ByMoney=true, Bardagi=110.75m, Rasid=0.25m });
        await service.SaveRowAsync(new DebtRow { MoneyAccountId = b.MainAccount.Id, ByMoney=true, Bardagi=999m });
        await service.SaveRowAsync(new DebtRow { FuelAccountId = sub.Id, Fuel = FuelType.Diesel, Liters=2.75m, PricePerLiter=58.39m });
        var full = await service.CardAccountsAsync();
        var expectedTotals = new PumpYaqobi.Application.Services.DebtCalculationService(new SettingsService(f,p)).SumTotals(full.Values.SelectMany(row=>row));
        Assert.Equal(expectedTotals, await service.ActiveTotalsAsync());
        Assert.Single((await service.PageAsync(false, "راف")).People);
        await service.PrepareSearchAsync();
        // Simulate a crash after the last chunk was committed but before Done.
        await using (var paused = f.Create())
            await paused.Database.ExecuteSqlRawAsync("UPDATE FbNameBuild1 SET Done=0");
        var pending = await service.AddDebtorAsync("در حال ساخت",null,true);
        Assert.Equal(pending.Id, Assert.Single((await service.PageAsync(true,"ساخت")).People).Id);
        await service.PrepareSearchAsync();
        Assert.Equal(pending.Id, Assert.Single((await service.PageAsync(true,"ساخت")).People).Id);
        foreach (var term in new[]{"راف", "a\"bc", "70012", "یم", "صرافی کریم", "ی کر"})
        {
            var page = await service.PageAsync(false, term);
            Assert.Equal(a.Id, Assert.Single(page.People).Id);
            Assert.Equal(2, page.Accounts[a.Id].Count);
            foreach (var item in page.Accounts[a.Id])
            {
                var expected = full[a.Id].Single(x=>x.Id==item.Id);
                Assert.Equal(expected.FuelRows.Select(r=>(r.Liters,r.Bardagi,r.Rasid,r.Albaqi)),
                    item.FuelRows.Select(r=>(r.Liters,r.Bardagi,r.Rasid,r.Albaqi)));
                Assert.Equal(expected.MoneyRows.Select(r=>r.Albaqi), item.MoneyRows.Select(r=>r.Albaqi));
            }
        }
        Assert.Equal(b.Id, Assert.Single((await service.PageAsync(true,"راف")).People).Id);
        var c = await service.AddDebtorAsync("یوسف", "86781", false);
        Assert.Equal(c.Id, Assert.Single(await service.ListAsync(search:"وسف")).Id);
        var x = await service.AddDebtorAsync("سعید 9123456", null, false);
        await service.AddDebtorAsync("احمد 9123456", null, false);
        Assert.Equal(x.Id, Assert.Single(await service.ListAsync(search:"سعید 9123456")).Id);
        Assert.Equal(x.Id, Assert.Single((await service.PageAsync(false,"سعید 9123456")).People).Id);
        Assert.Empty((await service.PageAsync(false,"سعید 8123456")).People);
        c.Name="خرم"; c.Phone="44556";
        await service.UpdateDebtorAsync(c);
        Assert.Empty((await service.PageAsync(false,"وسف")).People);
        Assert.Empty((await service.PageAsync(false,"86781")).People);
        Assert.Equal(c.Id, Assert.Single((await service.PageAsync(false,"455")).People).Id);
        Assert.Equal(c.Id, service.FindDuplicate(false, CompanyDataService.NormalizeName("خَرَّم"))?.Id);
        Assert.True(await service.LiveKeyAsync(false,a.Id,sub.Id));
        Assert.Contains(a.Name + " دوم", await service.CompletionNamesAsync(true));
        Assert.Equal("سعید 9123456", service.Complete("سعی", false, default));
        Assert.Equal(a.Name + " دوم", service.Complete(a.Name + " د", true, default));
        Assert.False(await service.LiveKeyAsync(false,b.Id,sub.Id));
        await service.DeleteDebtorAsync(c.Id);
        Assert.Empty((await service.PageAsync(false,"خرم")).People);
        Assert.Empty(await service.ListAsync(search:"خرم"));
    }
}