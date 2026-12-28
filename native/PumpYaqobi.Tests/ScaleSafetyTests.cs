using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using System.Text.Json;
using Xunit;

namespace PumpYaqobi.Tests;

[Collection(OpLogCollection.Name)]
public class ScaleSafetyTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("pump-scale-test-").FullName;
    private readonly PumpDbFactory factory;
    private readonly UserSession user = new();
    private readonly PermissionService permission;
    public ScaleSafetyTests()
    {
        factory = new PumpDbFactory(Path.Combine(dir, "station.db"));
        factory.EnsureReady();
        user.SignIn(UserRole.Admin, "test");
        permission = new PermissionService(user);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task ConcurrentLedgerInsertsAndReopenKeepEveryRow()
    {
        var ledger = new LedgerService<RetailRow>(factory, permission,
            new TrashService(factory, permission, user), "chakana", r => r.Name ?? "");
        await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() =>
            ledger.AddAsync(new RetailRow { Name = "counter" + i, DateShamsi = "1405/01/01",
                Liters = 10.125m, PricePerLiter = 60m }))));
        using var db = new PumpDbFactory(factory.DbPath).Create();
        Assert.Equal(50, db.RetailRows.Select(r => r.Name).Distinct().Count());
        Assert.Equal(506.25m, db.RetailRows.Select(r => r.Liters).AsEnumerable().Sum());
        Assert.Equal(50, db.RetailRows.Select(r => r.SyncUid).Distinct().Count());
    }

    [Fact]
    public void ReinstallingIndexesPreservesSaleAndPrefixPlan()
    {
        using (var db = factory.Create())
        {
            db.RetailRows.Add(new RetailRow { Name = "کیوان", SrcKey = "wq-demo|day|1", Liters = 7.5m });
            db.SaveChanges();
            db.Database.ExecuteSqlRaw("DROP INDEX IX_RetailRows_SrcPrefix; DROP INDEX IX_RetailRows_Blanks;");
        }
        factory.EnsureReady();
        factory.EnsureReady();
        using var read = factory.Create();
        Assert.Equal(7.5m, read.RetailRows.Single(r => r.SrcKey != null && r.SrcKey.StartsWith("wq-demo|")).Liters);
        read.Database.OpenConnection();
        using var cmd = read.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = "EXPLAIN QUERY PLAN " + read.RetailRows.Where(r => r.SrcKey != null && r.SrcKey.StartsWith("wq-demo|")).ToQueryString();
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Contains("IX_RetailRows_SrcPrefix", reader.GetString(3));
    }

    [Fact]
    public async Task ActiveSearchRetainsPartialPhoneAndNameAndSeparatesLedgers()
    {
        using (var db = factory.Create())
        {
            db.Debtors.AddRange(new Debtor { LegacyId = "a", Name = "احمد علی", Phone = "07012345" },
                new Debtor { LegacyId = "b", Name = "علی رضا", Phone = "099" },
                new Debtor { LegacyId = "c", Name = "علی", IsNoInvoice = true },
                new Debtor { LegacyId = "d", Name = "علی", DeletedAt = DateTime.UtcNow });
            db.SaveChanges();
        }
        var service = new DebtorService(factory, permission, new TrashService(factory, permission, user));
        Assert.Equal(2, (await service.ListAsync(false, " علی ")).Count);
        Assert.Single(await service.ListAsync(true, "علی"));
        Assert.Equal("احمد علی", Assert.Single(await service.ListAsync(false, "0123")).Name);
    }

    [Fact]
    public async Task HistorySummaryKeepsSoftDeletesTiesAndEmptyDatesConsistent()
    {
        var h = new HistoryService(factory, permission, new ExchangeService(), new RetailService(),
            new CompanyService(), new AmanatService(), new AmanatDataService(factory, permission,
                new TrashService(factory, permission, user), new SettingsService(factory, permission)));
        var empty = (await h.CardsAsync()).Single(x => x.Key == "expense");
        Assert.Equal((0, ""), (empty.Count, empty.LatestDate));
        using (var db = factory.Create())
        {
            db.Expenses.AddRange(new Expense { Amount = 12.345m, DateShamsi = "1405/02/12" },
                new Expense { Amount = 5m, DateShamsi = "1405/02/12" },
                new Expense { Amount = 9m, DateShamsi = null },
                new Expense { Amount = 88m, DateShamsi = "1405/03/15" });
            db.SaveChanges();
            db.Database.ExecuteSqlRaw("UPDATE Expenses SET DeletedAt = '2026-01-01' WHERE DateKey = 14050315;");
            db.Database.ExecuteSqlRaw("UPDATE Expenses SET DateShamsi = 'second' WHERE Id = 2;");
        }
        var card = (await h.CardsAsync()).Single(x => x.Key == "expense");
        Assert.Equal((3, "1405/02/12"), (card.Count, card.LatestDate));
        Assert.Equal(card.Count, (await h.FeedAsync("expense")).Count);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.CardsAsync(cancel.Token));
    }

    [Fact]
    public void ReopeningRepairsModelAndUidIndexesWithoutRekeyingExistingRows()
    {
        string? uid;
        using (var db = factory.Create())
        {
            db.Expenses.AddRange(new Expense { Amount = 3.875m }, new Expense { Amount = 4.25m });
            db.SaveChanges();
            uid = db.Expenses.Single(x => x.Id == 1).SyncUid;
            db.Database.ExecuteSqlRaw("""
                DROP INDEX IX_Expenses_SyncUid;
                DROP INDEX IX_Expenses_DateKey;
                DROP INDEX IX_Expenses_ActiveHistory;
                UPDATE Expenses SET SyncUid = '' WHERE Id = 2;
                """);
        }
        factory.EnsureReady();
        factory.EnsureReady();
        using var read = factory.Create();
        var rows = read.Expenses.OrderBy(x => x.Id).ToArray();
        Assert.Equal(8.125m, rows.Sum(x => x.Amount));
        Assert.Equal(uid, rows[0].SyncUid);
        Assert.False(string.IsNullOrEmpty(rows[1].SyncUid));
        Assert.NotEqual(uid, rows[1].SyncUid);
        read.Database.OpenConnection();
        using var command = read.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='index' AND name IN ('IX_Expenses_SyncUid','IX_Expenses_DateKey')";
        Assert.Equal(2L, command.ExecuteScalar());
        // SQLite appends rowid in ascending order to break ties in this index.
        command.CommandText = """
            EXPLAIN QUERY PLAN SELECT DateShamsi FROM Expenses
            WHERE DeletedAt IS NULL ORDER BY DateKey DESC, Id ASC LIMIT 1
            """;
        using var reader = command.ExecuteReader();
        var plan = new List<string>();
        while (reader.Read()) plan.Add(reader.GetString(3));
        Assert.Contains(plan, line => line.Contains("IX_Expenses_ActiveHistory"));
        Assert.DoesNotContain(plan, line => line.Contains("TEMP B-TREE"));
    }

    [Fact]
    public async Task RetailHistoryCountsExactlyTheVisibleRows()
    {
        using(var db=factory.Create())
        {
            db.RetailRows.AddRange(new RetailRow { Name="  ", Bardagi=70, ByMoney=false },
                new RetailRow { DateShamsi="1405/01/01", Liters=0.125m },
                new RetailRow { DateShamsi="1405/01/02", Name="نام" },
                new RetailRow { DateShamsi="1405/01/03", ByMoney=true, Bardagi=2.25m });
            db.SaveChanges();
        }
        var h=new HistoryService(factory, permission, new ExchangeService(),new RetailService(),
            new CompanyService(),new AmanatService(),new AmanatDataService(factory,permission,
                new TrashService(factory,permission,user),new SettingsService(factory,permission)));
        var card=(await h.CardsAsync()).Single(x=>x.Key=="chakana");
        var feed=await h.FeedAsync("chakana");
        Assert.Equal(3,card.Count);
        Assert.Equal(feed.Count,card.Count);
        Assert.Equal(feed[0].DateShamsi,card.LatestDate);
    }

    [Fact]
    public void MixedIncomingPageKeepsDeferredResultsAndReplaysIdempotently()
    {
        var store=new SyncStore(factory);
        var entry=new IncomingOp("a","SafeEntry","audit1","insert",JsonSerializer.SerializeToElement(new { Title="audit", Amount=120.50m }),1);
        var second=entry with { OpId="b",RowUid="audit2",ServerSeq=2 };
        var page=new[]{entry,second,entry with {OpId="c",Table="UnknownTable",ServerSeq=3}};
        for (var i=0;i<2;i++)
        {
            var res=store.ApplyIncoming(page);
            Assert.Equal(2,res.Applied);
            Assert.Equal(1,res.Skipped);
            Assert.Equal(0,res.Failed);
        }
        using var db=factory.Create();
        Assert.Equal(2,db.SafeEntries.Count());
        Assert.Equal(241m,db.SafeEntries.Select(r=>r.Amount).AsEnumerable().Sum());
        Assert.Equal(0,store.Pending());
    }
}
