using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using Xunit;

namespace PumpYaqobi.Tests;

[Collection(AppHostCollection.Name)]
public class ReportRefreshTests
{
    [Fact]
    public async Task OverlappingProfitRefreshMatchesAFreshFullPeriodRead()
    {
        var host = AppHost.Start(Path.Combine(Path.GetTempPath(), "pump-profit-" + Guid.NewGuid().ToString("N"), "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        if (host.Auth.HasPassword()) host.Auth.SignIn("admin", "1234"); else host.Auth.OpenWithoutPassword();
        var view = new ProfitSectionViewModel(host);
        await Task.WhenAll(view.RefreshAsync(), view.RefreshAsync());
        var reference = new ProfitSectionViewModel(host);
        await reference.RefreshAsync();
        Assert.NotEmpty(view.SourcesNote);
        Assert.Equal(reference.SourcesNote, view.SourcesNote);
        Assert.Equal(reference.Sources.Count, view.Sources.Count);
        Assert.Equal(reference.Picker.SelectedKey, view.Picker.SelectedKey);
        Assert.Equal(reference.BulkSumText, view.BulkSumText);
        Assert.Equal(reference.ExpenseLineText, view.ExpenseLineText);
        Assert.Equal(reference.RealProfitShown, view.RealProfitShown);
        Assert.Equal(reference.SalesPetrolText, view.SalesPetrolText);
        Assert.Equal(reference.SalesDieselText, view.SalesDieselText);
    }

    [Fact]
    public async Task EqualReportKeepsPresentersButReadsNewAmountsAndIdentities()
    {
        var host = AppHost.Start(Path.Combine(Path.GetTempPath(), "pump-refresh-" + Guid.NewGuid().ToString("N"), "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        if (host.Auth.HasPassword()) host.Auth.SignIn("admin", "1234"); else host.Auth.OpenWithoutPassword();
        var d = await host.Debtors.AddDebtorAsync("آزمون-" + Guid.NewGuid().ToString("N")[..8], "12345", false);
        var account = (await host.Debtors.LoadFullAsync(d.Id))!.MainAccount;
        var row = new DebtRow
        {
            FuelAccountId = account.Id, Fuel = FuelType.Petrol, Liters = 320.625m,
            RasidFuel = 20m, DateShamsi = "1401/01/01",
        };
        await host.Debtors.SaveRowAsync(row);
        var membership = new MembershipSectionViewModel(host);
        var loans = new OldLoansSectionViewModel(host);
        var summary = new DebtSummarySectionViewModel(host, false);
        async Task Read()
        {
            await membership.OnActivatedAsync();
            await loans.OnActivatedAsync();
            await summary.OnActivatedAsync();
        }
        await Read();
        var first = summary.Rows.Single(v => v.Row.Person.Id == d.Id);
        var member = membership.Rows.Single(v => v.Name == d.Name);
        var loan = loans.Rows.Single(v => v.Row.Person.Id == d.Id);
        var figures = first.Row.Figures;
        await Read();
        Assert.Same(first, summary.Rows.Single(v => v.Row.Person.Id == d.Id));
        Assert.Same(member, membership.Rows.Single(v => v.Name == d.Name));
        Assert.Same(loan, loans.Rows.Single(v => v.Row.Person.Id == d.Id));
        row.Liters += 0.001m;
        await host.Debtors.SaveRowAsync(row);
        await Read();
        Assert.NotSame(first, summary.Rows.Single(v => v.Row.Person.Id == d.Id));
        Assert.NotSame(loan, loans.Rows.Single(v => v.Row.Person.Id == d.Id));
        Assert.NotEqual(figures, summary.Rows.Single(v => v.Row.Person.Id == d.Id).Row.Figures);
        Assert.Equal(summary.Rows.Single(v => v.Row.Person.Id == d.Id).Row.Figures, loans.Rows.Single(v => v.Row.Person.Id == d.Id).Row.Figures);

        int count = membership.Rows.Count;
        var next = await host.Debtors.AddDebtorAsync("آزمون دوم", "", false);
        await Read();
        Assert.Equal(count + 1, membership.Rows.Count);
        Assert.Contains(membership.Rows, v => v.Name == next.Name);
        Assert.Contains(loans.Rows, v => v.Row.Person.Id == d.Id);
    }
}
