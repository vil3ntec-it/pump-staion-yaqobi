using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>
/// «رسید پارچه‌ها» تا آخرِ راه: از صف تا داخلِ حسابِ صاحبش.
///
/// این‌جا همان چیزی آزموده می‌شود که در نسخهٔ وب چند بار خراب شده بود —
/// رسید باید به حسابِ درست برود، در حسابِ فرعیِ هم‌نام بنشیند، و اگر پیش‌تر
/// از راهِ ورق آمده باشد دوباره ثبت نشود.
/// </summary>
public class ParchaReceiptTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pump-pr-{Guid.NewGuid():N}.db");
    private readonly PumpDbFactory _dbf;
    private readonly DebtorService _debtors;
    private readonly ParchaReceiptService _svc;

    [Fact]
    public async Task A_failed_receipt_save_keeps_the_editor_and_retry_persists_the_exact_amount()
    {
        var host = new PumpYaqobi.App.Services.AppHost(_file);
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        await host.ParchaReceipts.AddRangeAsync(270);
        var queue = new PumpYaqobi.App.ViewModels.Sections.ParchaReceiptSectionViewModel(host);
        await queue.RefreshAsync();
        var first = queue.Rows[0];
        var id = first.Entity.Id;
        await using var db = host.Db.Create();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER FailReceipt BEFORE UPDATE ON ParchaReceipts
            BEGIN SELECT RAISE(ABORT, 'synthetic write failure'); END;
            """);
        first.Rasid = 19.375m;
        await queue.NextPageCommand.ExecuteAsync(null);
        Assert.True(first.IsDirty);
        Assert.Same(first, queue.Rows[0]);
        Assert.Equal(19.375m, first.Rasid);
        Assert.Equal(0m, (await db.ParchaReceipts.AsNoTracking().SingleAsync(r => r.Id == id)).Rasid);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailReceipt");
        await queue.NextPageCommand.ExecuteAsync(null);
        Assert.False(first.IsDirty);
        Assert.NotEqual(id, queue.Rows[0].Entity.Id);
        await queue.PreviousPageCommand.ExecuteAsync(null);
        Assert.Equal(id, queue.Rows[0].Entity.Id);
        Assert.Equal(19.375m, queue.Rows[0].Rasid);
        Assert.Equal(270, await db.ParchaReceipts.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Posting_does_not_use_old_amount_when_saving_the_editor_fails(bool all)
    {
        var host = new PumpYaqobi.App.Services.AppHost(_file);
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        await _debtors.AddDebtorAsync("نور محمد", null, false);
        var saved = await Queue("نور محمد", "دیزل", 40m, 62m, 500m);
        var queue = new PumpYaqobi.App.ViewModels.Sections.ParchaReceiptSectionViewModel(host);
        await queue.RefreshAsync();
        var edit = Assert.Single(queue.Rows);
        await using var db = host.Db.Create();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER NoUpdate BEFORE UPDATE OF Rasid ON ParchaReceipts
            BEGIN SELECT RAISE(ABORT, 'synthetic write failure'); END;
            """);
        edit.Rasid = 875.625m;
        Task Post() => all ? queue.PostAllCommand.ExecuteAsync(null) : queue.PostRowCommand.ExecuteAsync(edit);
        await Post();
        Assert.True(edit.IsDirty);
        Assert.Equal(saved.Id, Assert.Single(await _svc.ListAsync()).Id);
        var person = Assert.Single(await _debtors.ListAsync());
        Assert.Empty((await _debtors.LoadFullAsync(person.Id))!.MainAccount.FuelRows);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER NoUpdate");
        await Post();
        Assert.Empty(await _svc.ListAsync());
        var result = Assert.Single((await _debtors.LoadFullAsync(person.Id))!.MainAccount.FuelRows);
        Assert.Equal(875.625m, result.Rasid);
        Assert.Equal(40m, result.Liters);
    }

    [Fact]
    public async Task A_thousand_blank_receipts_are_read_in_windows_without_missing_any()
    {
        await _svc.AddRangeAsync(1000);
        var expected = await _svc.ListAsync();
        var page = _svc.ReadPage();
        Assert.Equal(256, page.Items.Count);
        Assert.False(page.HasPrevious);
        var ids = new List<long>();
        while (true)
        {
            ids.AddRange(page.Items.Select(x => x.Id));
            Assert.True(ids.Count <= expected.Count);
            if (!page.HasNext) break;
            var cursor = page.Items[^1];
            page = _svc.ReadPage(new(cursor.DateKey, cursor.Id));
        }
        Assert.Equal(expected.Select(x => x.Id), ids);
        Assert.Equal(expected.TakeLast(256).Select(x => x.Id),
            _svc.ReadPage(null, true).Items.Select(x => x.Id));
    }

    [Fact]
    public async Task Receipt_pages_seek_equal_dates_in_both_directions_and_total_unrounded_inputs()
    {
        var e = await _svc.AddAsync();
        e.DateShamsi = "1401/01/01";
        e.Liters = 1.125m;
        e.PricePerLiter = 12m;
        e.Rasid = 2.75m;
        await _svc.SaveAsync(e);
        Assert.Equal(e.Id, Assert.Single(_svc.ReadPage().Items).Id);
        using (var db = _dbf.Create())
            db.Database.ExecuteSqlRaw("""
                WITH RECURSIVE seq(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM seq WHERE i<20200)
                INSERT INTO ParchaReceipts(DateShamsi,DateKey,Liters,PricePerLiter,Rasid,Posted,CreatedAt,UpdatedAt,SyncUid)
                SELECT '1402/01/01',14020101,'1.125','12','2.75',0,CreatedAt,UpdatedAt,'page-'||i
                FROM ParchaReceipts CROSS JOIN seq WHERE Id=1
                """);
        var first = _svc.ReadPage();
        Assert.False(first.HasPrevious);
        Assert.True(first.HasNext);
        Assert.Equal(256, first.Items.Count);
        var next = _svc.ReadPage(new(first.Items[^1].DateKey, first.Items[^1].Id));
        Assert.Equal(257L, next.Items[0].Id);
        var back = _svc.ReadPage(new(next.Items[0].DateKey, next.Items[0].Id), true);
        Assert.Equal(first.Items.Select(r => r.Id), back.Items.Select(r => r.Id));
        var last = _svc.ReadPage(null, true);
        Assert.False(last.HasNext);
        Assert.True(last.HasPrevious);
        Assert.Equal(20201L, last.Items[^1].Id);
        await _svc.DeleteAsync(last.Items[^1].Id);
        Assert.Equal(20200L, _svc.ReadPage(null, true).Items[^1].Id);
        var outside = _svc.SumExcept(first.Items.Select(r => r.Id).ToHashSet(), default);
        const int n = 20200 - 256;
        Assert.Equal((1.125m*n, 14m*n, 2.75m*n), outside);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => _svc.ReadPage(ct: cancel.Token));
    }

    [Fact]
    public async Task Adding_a_batch_preserves_dates_individual_sync_ids_and_previous_values()
    {
        var old = await _svc.AddAsync();
        old.Liters = 123.125m;
        old.Rasid = 27.75m;
        await _svc.SaveAsync(old);
        await _svc.AddRangeAsync(1000);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _svc.AddRangeAsync(50, cancelled.Token));
        var rows = await _svc.ListAsync();
        Assert.Equal(1001, rows.Count);
        Assert.Equal(rows.Count, rows.Select(x => x.SyncUid).Distinct().Count());
        Assert.All(rows, x => Assert.False(string.IsNullOrWhiteSpace(x.SyncUid)));
        Assert.Equal(123.125m, rows.Single(x => x.Id == old.Id).Liters);
        Assert.Equal(27.75m, rows.Sum(x => x.Rasid));
        Assert.All(rows.Where(x => x.Id != old.Id), x =>
        {
            Assert.True(x.DateKey > 0);
            Assert.Equal(PumpYaqobi.Application.Localization.Shamsi.Key(x.DateShamsi!), x.DateKey);
            Assert.Equal(0m, x.Liters);
            Assert.Null(x.Account);
        });
    }

    public ParchaReceiptTests()
    {
        _dbf = new PumpDbFactory(_file);
        _dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "admin");
        var perm = new PermissionService(session);
        var trash = new TrashService(_dbf, perm, session);
        _debtors = new DebtorService(_dbf, perm, trash);
        _svc = new ParchaReceiptService(_dbf, perm, trash, _debtors);
    }

    public void Dispose() { try { if (File.Exists(_file)) File.Delete(_file); } catch { } }

    private async Task<ParchaReceipt> Queue(string account, string name, decimal liters,
                                            decimal price, decimal rasid = 0, string hawala = "")
    {
        var r = await _svc.AddAsync();
        r.DateShamsi = "1405/06/15";
        r.Account = account; r.Name = name; r.Hawala = hawala;
        r.Liters = liters; r.PricePerLiter = price; r.Rasid = rasid;
        await _svc.SaveAsync(r);
        return r;
    }

    [Fact]
    public async Task Posting_puts_the_row_in_the_right_persons_ledger_and_clears_the_queue()
    {
        await _debtors.AddDebtorAsync("احمد خان", "0700000001", false);

        var r = await Queue("احمد خان", "بردگیِ روز", 100, 62, rasid: 1000, hawala: "ح7");
        var (res, person) = await _svc.PostAsync(r.Id);

        Assert.Equal(PostResult.Ok, res);
        Assert.Equal("احمد خان", person);
        Assert.Empty(await _svc.ListAsync());          // از صف برداشته شد

        var full = (await _debtors.ListAsync()).Single();
        var loaded = (await _debtors.LoadFullAsync(full.Id))!;
        var row = loaded.MainAccount.FuelRows.Single();
        Assert.Equal(100m, row.Liters);
        Assert.Equal(6200m, row.Bardagi);              // ۱۰۰ × ۶۲
        Assert.Equal(1000m, row.Rasid);
        Assert.Equal(5200m, row.Albaqi);
        Assert.Equal("ح7", row.Hawala);
        Assert.Equal("parcha", row.Src);
    }

    /// <summary>نوعِ سوخت از متن خوانده می‌شود و همان کلمه از نامِ نمایشی می‌افتد.</summary>
    [Fact]
    public async Task The_fuel_type_is_read_from_the_text_and_stripped_from_the_shown_name()
    {
        await _debtors.AddDebtorAsync("نور محمد", null, false);

        var r = await Queue("نور محمد", "دیزل حواله", 50, 58);
        Assert.Equal(PostResult.Ok, (await _svc.PostAsync(r.Id)).Result);

        var id = (await _debtors.ListAsync()).Single().Id;
        var row = (await _debtors.LoadFullAsync(id))!.MainAccount.FuelRows.Single();
        Assert.Equal(FuelType.Diesel, row.Fuel);
        Assert.Equal("حواله", row.Name);               // «دیزل» از نام برداشته شد
    }

    [Fact]
    public async Task A_receipt_already_taken_from_the_waraq_is_refused()
    {
        var d = await _debtors.AddDebtorAsync("ولی جان", null, false);
        var full = (await _debtors.LoadFullAsync(d.Id))!;
        await _debtors.SaveRowAsync(new DebtRow
        {
            FuelAccountId = full.MainAccount.Id,
            Src = "waraq", Liters = 80, Bardagi = 4960, Hawala = "ح3",
            DateShamsi = "1405/06/14",
        });

        var r = await Queue("ولی جان", "بردگی", 80, 62, hawala: "ح3");
        var (res, _) = await _svc.PostAsync(r.Id);

        Assert.Equal(PostResult.Duplicate, res);
        Assert.Single(await _svc.ListAsync());          // در صف ماند
    }

    [Fact]
    public async Task A_name_nobody_owns_is_reported_not_silently_dropped()
    {
        await _debtors.AddDebtorAsync("احمد", null, false);
        var r = await Queue("کسی که نیست", "بردگی", 10, 60);
        var (res, _) = await _svc.PostAsync(r.Id);

        Assert.Equal(PostResult.NotFound, res);
        Assert.Single(await _svc.ListAsync());
    }

    /// <summary>«ثبت همه» ردیف‌های بی‌نام را دست نمی‌زند.</summary>
    [Fact]
    public async Task Post_all_leaves_the_unnamed_rows_alone()
    {
        await _debtors.AddDebtorAsync("سید آغا", null, false);

        await Queue("سید آغا", "بردگی", 20, 60);
        await Queue("", "", 0, 0);                      // ردیفِ خالیِ تازه‌ساخته
        await Queue("هیچ‌کس", "بردگی", 10, 60);

        var rep = await _svc.PostAllAsync();
        Assert.Equal(1, rep.Ok);
        Assert.Equal(0, rep.Duplicate);
        Assert.Equal(1, rep.NotFound);
        Assert.Equal(2, (await _svc.ListAsync()).Count);   // خالی + ناشناس
    }
}
