using Microsoft.EntityFrameworkCore;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;
public class CheckBalances
{
    static AppHost Host()
    {
        var host = new AppHost(Path.Combine(Path.GetTempPath(), $"pump-funds-{Guid.NewGuid():N}", "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        return host;
    }
    const string date = "1404/12/28";
    [Fact]
    public async Task TwoSimilarCompaniesWithdrawals()
    {
        var h = Host();
        var c = await h.Companies.AddAsync("نفت هرات");
        var b = await h.Companies.AddAsync("نفت هرات شرق");
        var fund = await h.SafeLedger.AddAsync(new SafeEntry { DateShamsi = date, Kind = SafeEntryKind.Mandagi, Title = "opening", Amount = 10000, Currency = Currency.Afn });
        var pay = await h.SafeLedger.AddAsync(new SafeEntry { DateShamsi = date, Kind = SafeEntryKind.Bardagi, Title = "نفت هرات شرق دیزل", Amount = 1234.5m, Currency = Currency.Afn });
        var ex = await h.ExchangeLedger.AddAsync(new ExchangeRow { DateShamsi = date, Description = "نفت هرات", Amount = 70000, Rate = 70, Bardagi = 201.75m });
        for (int i = 0; i < 2; i++) { await h.SafeSync.SyncAsync(pay); await h.ExchangeSync.SyncAsync(ex); }
        async Task Check(decimal safe, decimal usd)
        {
            Assert.Equal(10000 - safe, h.Safe.Summarize(await h.SafeLedger.ListAsync(null)).Net.Afn);
            Assert.Equal(1000 - usd, h.Exchange.Summarize(await h.ExchangeLedger.ListAsync(null)).Baqi);
            await using var db = h.Db.Create();
            var rows = await db.CompanyRows.AsNoTracking().Where(x => x.Poul > 0).ToListAsync();
            Assert.Equal(2, rows.Count);
            var a = rows.Single(x => x.CompanyId == b.Id); Assert.Equal(safe, a.Poul); Assert.Equal(Currency.Afn, a.PoulCurrency); Assert.Equal(FuelType.Diesel, a.Fuel);
            var v = rows.Single(x => x.CompanyId == c.Id); Assert.Equal(usd, v.Poul); Assert.Equal(Currency.Usd, v.PoulCurrency);
        }
        await Check(1234.5m, 201.75m);
        pay.Amount = 1321.5m; ex.Bardagi = 225.75m; await h.SafeLedger.UpdateAsync(pay); await h.ExchangeLedger.UpdateAsync(ex);
        await h.SafeSync.SyncAsync(pay); await h.ExchangeSync.SyncAsync(ex);
        await Check(1321.5m, 225.75m);
    }
    [Fact]
    public async Task RepostAndCorrectDebtAndExpense()
    {
        var h = Host();
        var first = await h.Debtors.AddDebtorAsync("احمد شاه", null, false);
        var other = await h.Debtors.AddDebtorAsync("احمد علی", null, false);
        long acc = (await h.Debtors.LoadFullAsync(first.Id))!.MainAccount.Id;
        var s = await h.ParchaData.SaveShiftFlowAsync(new ShiftSaveRequest(FuelType.Petrol, ShiftKind.Day, date, "کریم", 4, 100.5m, 203.25m, 60, 675m, 0, 0, "", 40, true, TestLiters: 2.75m));
        Assert.True(s.Ok, s.Error); Assert.Equal(100, s.Shift!.Sale);
        var w = await h.WaraqData.OpenOrCreateAsync(date, ""); var loaded = await h.WaraqData.LoadAsync(w.Id);
        var day = loaded!.Shifts.Single(x => x.Kind == ShiftKind.Day); var t = day.Transactions.First(); var e = day.Transactions.Skip(1).First();
        t.Name = "احمد شاه"; t.Liters = 10.25m; t.AmountAuto = true; t.Type = WaraqTxnType.Debt;
        e.Name = "نان"; e.Amount = 60; e.AmountAuto = false; e.Type = WaraqTxnType.Expense;
        await h.WaraqData.SaveTxnAsync(t); await h.WaraqData.SaveTxnAsync(e);
        async Task Check(decimal amount, long id, decimal cost)
        {
            await h.WaraqPosting.SyncAsync(w.Id); await h.WaraqPosting.SyncAsync(w.Id);
            await using var db = h.Db.Create();
            var debt = Assert.Single(await db.DebtRows.AsNoTracking().Where(x => x.Src == "waraq").ToListAsync());
            Assert.Equal(id, debt.FuelAccountId); Assert.Equal(amount, debt.Bardagi);
            Assert.Equal(cost, Assert.Single(await db.Expenses.Where(x => x.SrcKey != null && x.SrcKey != "").ToListAsync()).Amount);
            Assert.Equal(6000 - amount - cost, h.Safe.Summarize(await h.SafeLedger.ListAsync(null)).Net.Afn);
        }
        await Check(615m, acc, 60);
        t.Name = "احمد علی"; t.Liters = 12.5m; e.Amount = 75;
        await h.WaraqData.SaveTxnAsync(t); await h.WaraqData.SaveTxnAsync(e);
        await Check(750m, (await h.Debtors.LoadFullAsync(other.Id))!.MainAccount.Id, 75);
    }
}
