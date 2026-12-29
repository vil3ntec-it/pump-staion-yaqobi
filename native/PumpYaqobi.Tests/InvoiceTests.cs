using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>
/// فاکتورها — همان قاعده‌هایی که در نسخهٔ وب با باگ‌های گزارش‌شده به دست آمدند:
///   • بخشِ پولیِ فاکتور همیشه در دفترِ «واحد پول» می‌نشیند، هرگز در دفترِ تیل.
///   • یک فاکتور می‌تواند هم بخشِ پولی داشته باشد هم بخشِ تیل، و هر دو شمرده شوند.
///   • برگشتِ فاکتور دقیقاً همان مقداری را پس می‌گیرد که اضافه کرده بود.
/// </summary>
public class InvoiceTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pump-inv-{Guid.NewGuid():N}.db");
    private readonly PumpDbFactory _dbf;
    private readonly InvoiceService _svc;
    private readonly DebtorService _debtors;

    [Fact]
    public async Task Account_lookup_matches_by_id_name_or_alias_once_and_excludes_deleted_invoices()
    {
        var owner = await _debtors.AddDebtorAsync("مشتری", null, false);
        var id = (await _debtors.LoadFullAsync(owner.Id))!.MainAccount.Id;
        using (var db = _dbf.Create())
        {
            var deleted = new Invoice { InvoiceNumber = 6, CustomerName = "مشتری", DebtAccountId = id };
            db.Invoices.AddRange(
                new Invoice { InvoiceNumber = 1, CustomerName = "دیگر", DebtAccountId = id },
                new Invoice { InvoiceNumber = 2, CustomerName = "مشتری" },
                new Invoice { InvoiceNumber = 3, CustomerName = "دیگر", DebtAlias = "مشتری" },
                new Invoice { InvoiceNumber = 4, CustomerName = "مشتری", DebtAlias = "مشتری", DebtAccountId = id },
                new Invoice { InvoiceNumber = 5, CustomerName = "", DebtAlias = "" },
                deleted);
            await db.SaveChangesAsync();
            db.Invoices.Remove(deleted);
            await db.SaveChangesAsync();
        }
        var matches = await _svc.ForAccountAsync(id, " مشتری ");
        Assert.Equal(new[] { 4, 3, 2, 1 }, matches.Select(x => (int)x.InvoiceNumber));
        foreach (var empty in new string?[] { null, "", "   " })
            Assert.Equal(new[] { 4, 1 }, (await _svc.ForAccountAsync(id, empty)).Select(x => (int)x.InvoiceNumber));
    }

    [Fact]
    public async Task Paged_invoices_and_archives_keep_status_order_and_account_boundaries()
    {
        var a = await _debtors.AddDebtorAsync("الف", null, false);
        var b = await _debtors.AddDebtorAsync("ب", null, false);
        var id = (await _debtors.LoadFullAsync(a.Id))!.MainAccount.Id;
        var other = (await _debtors.LoadFullAsync(b.Id))!.MainAccount.Id;
        using (var db = _dbf.Create())
        {
            for (int i = 1; i <= 2050; i++)
                db.Invoices.Add(new Invoice { InvoiceNumber = i, CustomerName = "مشتری " + i,
                    Status = i % 2 == 0 ? InvoiceStatus.Approved : InvoiceStatus.Pending });
            for (int i = 1; i <= 25; i++)
                db.DebtTableArchives.Add(new DebtTableArchive { AccountId = i % 4 == 0 ? other : id, RowsJson = "[]" });
            await db.SaveChangesAsync();
        }
        Assert.True(_svc.IsLarge());
        var expected = await _svc.ListAsync(InvoiceStatus.Pending);
        var first = _svc.ReadWindow(InvoiceStatus.Pending, null, null, false, default);
        Assert.Equal(expected.Take(128).Select(v => v.Id), first.Rows.Select(v => v.Id));
        var edge = first.Rows[^1];
        var next = _svc.ReadWindow(InvoiceStatus.Pending, null, new(edge.InvoiceNumber, edge.Id), false, default);
        Assert.Equal(expected.Skip(128).Take(128).Select(v => v.Id), next.Rows.Select(v => v.Id));
        var back = _svc.ReadWindow(InvoiceStatus.Pending, null, new(next.Rows[0].InvoiceNumber, next.Rows[0].Id), true, default);
        Assert.Equal(first.Rows.Select(v => v.Id), back.Rows.Select(v => v.Id));
        var match = Assert.Single(_svc.ReadWindow(null, v => v.InvoiceNumber == 7, null, false, default).Rows);
        Assert.Equal(7, (await _svc.FindAsync(match.Id))!.InvoiceNumber);
        int count = 0;
        _svc.VisitRates(_ => count++, default);
        Assert.Equal(2050, count);

        var all = await _debtors.ListArchivesAsync(id);
        var head = _debtors.ReadArchives(id);
        var middle = _debtors.ReadArchives(id, head.Items[^1].Id);
        var tail = _debtors.ReadArchives(id, middle.Items[^1].Id);
        Assert.Equal(all.Count, head.FirstNumber);
        Assert.Equal(all.Count-8, middle.FirstNumber);
        Assert.False(tail.Older);
        Assert.Equal(all.Select(h => h.Id), head.Items.Concat(middle.Items).Concat(tail.Items).Select(h => h.Id));
        Assert.Equal(head.Items.Select(h => h.Id), _debtors.ReadArchives(id, middle.Items[0].Id, true).Items.Select(h => h.Id));
    }

    public InvoiceTests()
    {
        _dbf = new PumpDbFactory(_file);
        _dbf.EnsureReady();
        var session = new Application.Security.UserSession();
        session.SignIn(UserRole.Admin, "admin");
        var perm = new PermissionService(session);
        var trash = new TrashService(_dbf, perm, session);
        _debtors = new DebtorService(_dbf, perm, trash);
        _svc = new InvoiceService(_dbf, perm, trash, _debtors);
    }

    public void Dispose() { try { if (File.Exists(_file)) File.Delete(_file); } catch { } }

    private static Invoice Fuel(string name, decimal liters, decimal price) => new()
    {
        CustomerName = name, Liters = liters, PricePerLiter = price,
        Fuel = FuelType.Petrol, DateShamsi = "1405/06/15",
    };

    [Fact]
    public void NumbersAreUniqueAndIncreasing()
    {
        var a = _svc.AddAsync(Fuel("الف", 100, 60)).Result;
        var b = _svc.AddAsync(Fuel("ب", 100, 60)).Result;
        Assert.True(b.InvoiceNumber > a.InvoiceNumber);
    }

    [Fact]
    public void MoneyOnlyInvoice_IsDetected()
    {
        Assert.True(InvoiceService.IsMoneyOnly(new Invoice { Amount = 5000 }));
        Assert.False(InvoiceService.IsMoneyOnly(new Invoice { Amount = 5000, Liters = 10, PricePerLiter = 60 }));
        Assert.False(InvoiceService.IsMoneyOnly(new Invoice()));
    }

    [Fact]
    public void ApprovingMoneyInvoice_PutsTheRowInTheMoneyLedger_NotTheFuelOne()
    {
        var v = _svc.AddAsync(new Invoice { CustomerName = "کریم", Amount = 5000, DateShamsi = "1405/06/15" }).Result;
        _svc.ApproveAsync(v.Id, todayRate: 62m).Wait();

        using var db = _dbf.Create();
        var row = db.DebtRows.Single(r => r.InvoiceId == v.Id);
        Assert.NotNull(row.MoneyAccountId);
        Assert.Null(row.FuelAccountId);        // ⚠️ باگی که گزارش شده بود
        Assert.True(row.ByMoney);
        Assert.Equal(5000m, row.Rasid);
        Assert.Equal(-5000m, row.Albaqi);
        Assert.Equal(0m, row.Liters);
    }

    /// <summary>
    /// رسیدِ تیلِ فاکتور هم یک **ردیفِ واقعی** است، مثلِ هر رسیدِ دیگری — نه
    /// عددی که فقط روی خودِ حساب بنشیند.
    ///
    /// ⚠️ پیش از این ‎Assert.Empty(db.DebtRows)‎ بود و همان درست بود، چون
    /// رسیدِ تیل جایی جز عددِ حساب نداشت. حالا رسید یک انبار بیشتر ندارد، پس
    /// ردیفش هست و در جدولِ شخص هم دیده می‌شود.
    /// </summary>
    [Fact]
    public void ApprovingFuelInvoice_AddsFuelReceiptToTheAccount()
    {
        var v = _svc.AddAsync(Fuel("نعیم", 250, 62)).Result;
        _svc.ApproveAsync(v.Id, 62m).Wait();

        using var db = _dbf.Create();
        var acc = db.DebtAccounts.Single();
        Assert.Equal(250m, acc.RasidFuelPetrol);

        var row = db.DebtRows.Single(r => r.InvoiceId == v.Id);
        Assert.Equal(250m, row.RasidFuel);     // در ستونِ «رسید تیل»
        Assert.NotNull(row.FuelAccountId);     // در دفترِ تیل
        Assert.Equal(0m, row.Liters);          // رسید است، نه بردگی
    }

    [Fact]
    public void OneInvoiceCanCarryBothMoneyAndFuel()
    {
        var v = _svc.AddAsync(new Invoice
        {
            CustomerName = "هردو", Liters = 100, PricePerLiter = 62, Amount = 3000,
            DateShamsi = "1405/06/15",
        }).Result;
        _svc.ApproveAsync(v.Id, 62m).Wait();

        using var db = _dbf.Create();
        Assert.Equal(100m, db.DebtAccounts.Single().RasidFuelPetrol);

        // دو ردیف: بخشِ پولی در دفترِ پول، و رسیدِ تیل در دفترِ تیل
        var rows = db.DebtRows.Where(r => r.InvoiceId == v.Id).ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(3000m, rows.Single(r => r.MoneyAccountId != null).Rasid);
        Assert.Equal(100m, rows.Single(r => r.FuelAccountId != null).RasidFuel);
    }

    [Fact]
    public void Reverting_TakesBackExactlyWhatWasAdded()
    {
        var v = _svc.AddAsync(new Invoice
        {
            CustomerName = "برگشتی", Liters = 400, PricePerLiter = 62, Amount = 1000,
            DateShamsi = "1405/06/15",
        }).Result;
        _svc.ApproveAsync(v.Id, 62m).Wait();
        _svc.RevertAsync(v.Id).Wait();

        using var db = _dbf.Create();
        Assert.Equal(0m, db.DebtAccounts.Single().RasidFuelPetrol);
        Assert.Empty(db.DebtRows);
        Assert.Equal(InvoiceStatus.Pending, db.Invoices.Single().Status);
    }

    [Fact]
    public void ApprovingTwice_DoesNotDoubleThePosting()
    {
        var v = _svc.AddAsync(Fuel("دوباره", 100, 62)).Result;
        _svc.ApproveAsync(v.Id, 62m).Wait();
        _svc.ApproveAsync(v.Id, 62m).Wait();

        using var db = _dbf.Create();
        Assert.Equal(100m, db.DebtAccounts.Single().RasidFuelPetrol);
    }

    [Fact]
    public void ApprovalLocksBothRates_ForThePriceLossReport()
    {
        var v = _svc.AddAsync(Fuel("نرخ", 100, 60)).Result;
        _svc.ApproveAsync(v.Id, todayRate: 68m).Wait();

        using var db = _dbf.Create();
        var saved = db.Invoices.Single();
        Assert.Equal(60m, saved.RateOnCreate);
        Assert.Equal(68m, saved.RateOnApprove);
    }

    [Fact]
    public void ApprovingReusesTheSamePerson_WhenTheNameMatches()
    {
        _svc.ApproveAsync(_svc.AddAsync(Fuel("حاجی رحیم", 100, 62)).Result.Id, 62m).Wait();
        _svc.ApproveAsync(_svc.AddAsync(Fuel("حاجي رحيم", 50, 62)).Result.Id, 62m).Wait();  // ی/ي عربی

        using var db = _dbf.Create();
        Assert.Single(db.Debtors);
        Assert.Equal(150m, db.DebtAccounts.Single().RasidFuelPetrol);
    }
}
