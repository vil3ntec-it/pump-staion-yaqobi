using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Persistence;
using PumpYaqobi.Services.Data;
using System.Text.Json;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ دفترِ تغییرات — «هر نوشتنی یک op، و هیچ نوشتنی بی op» ════════════════
///
/// بندِ ۲۰٫۱ پرامپت و بندِ ۱ی پرامپتِ ۲۲. این پرونده همان چهار چیزی را
/// قفل می‌کند که اگر بشکنند، همگام‌سازی بی‌صدا دروغ می‌گوید:
///
///   ۱) هر افزودن/ویرایش/حذف op می‌سازد، و ویرایش فقط فیلدِ عوض‌شده را دارد
///   ۲) جدول‌های مالِ همین کامپیوتر هیچ‌وقت op نمی‌سازند
///   ۳) op و خودِ داده در یک تراکنش‌اند
///   ۴) مهاجرت از دیتابیسِ امروز، هیچ ردیفی را نمی‌برد
///
/// ⚠️ روی SQLiteِ <b>واقعیِ روی دیسک</b>، نه درون‌حافظه‌ای — چیزی که باید
/// ثابت شود همان رفتارِ فایلِ واقعی است.
/// </summary>
[Collection(OpLogCollection.Name)]
public class SyncOpLogTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pump-oplog-{Guid.NewGuid():N}.db");
    private readonly PumpDbFactory _dbf;

    public SyncOpLogTests()
    {
        _dbf = new PumpDbFactory(_file);
        _dbf.EnsureReady();
    }

    public void Dispose()
    {
        OpLog.Enabled = true;
        foreach (var f in new[] { _file, _file + "-wal", _file + "-shm" })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        GC.SuppressFinalize(this);
    }

    private static SafeEntry Row(string title = "ردیفِ آزمون") =>
        new() { Title = title, Amount = 100m, DateKey = 14050701, MonthKey = "1405/07" };

    // ── ۱) هر نوشتن یک op ──────────────────────────────────────────────

    [Fact]
    public async Task NoteDraftKeepsSubmissionOrderAcrossSendAndLedgerSwitch()
    {
        using var other = new SyncOpLogTests();
        var notes = new SectionNoteService(_dbf);
        var writes = Enumerable.Range(1, 12).Select(i => notes.SaveDraftAsync("safe", $"v{i}")).ToList();
        var submitted = notes.SendAsync("safe", "v12", "1405/07/01");
        var next = notes.SaveDraftAsync("safe", "next draft");
        _dbf.SwitchTo(other._file);
        await notes.SaveDraftAsync("safe", "other account");

        await Task.WhenAll(writes.Append(next));
        Assert.Equal("v12", (await submitted)!.Text);
        Assert.Equal("other account", await notes.GetDraftAsync("safe"));
        Assert.Empty(await notes.ListAsync("safe"));
        _dbf.SwitchTo(_file);
        Assert.Equal("next draft", await notes.GetDraftAsync("safe"));
        Assert.Equal("v12", Assert.Single(await notes.ListAsync("safe")).Text);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            notes.SaveDraftAsync("safe", "cancelled", cancelled.Token));
        await notes.SaveDraftAsync("safe", "retry");
        Assert.Equal("retry", await notes.GetDraftAsync("safe"));
    }

    [Fact]
    public async Task DailySheetSavesOnlyTheColumnEachEditorChanged()
    {
        var host = new PumpYaqobi.App.Services.AppHost(_file);
        host.Session.SignIn(UserRole.Admin, "test");
        // Start with a settled row. A legacy null AmountAuto can legitimately
        // become true on the first liters edit under the sheet's pricing rules.
        var sheet = new WaraqEntry { DateShamsi = "1405/07/01" };
        var day = new WaraqShift { Kind = ShiftKind.Day };
        day.Transactions.Add(new WaraqTransaction { AmountAuto = true });
        sheet.Shifts.Add(day);
        using (var seed = _dbf.Create())
        {
            seed.WaraqEntries.Add(sheet);
            await seed.SaveChangesAsync();
        }
        var first = (await host.WaraqData.LoadAsync(sheet.Id))!;
        var second = (await host.WaraqData.LoadAsync(sheet.Id))!;
        var page = new PumpYaqobi.App.ViewModels.Sections.WaraqPageViewModel(host, first,
            new PumpYaqobi.App.ViewModels.Sections.WaraqSectionViewModel(host));
        var shift = first.Shifts.Single(s => s.Kind == ShiftKind.Day);
        var other = second.Shifts.Single(s => s.Id == shift.Id);
        var row = shift.Transactions.First();
        var remote = other.Transactions.Single(t => t.Id == row.Id);

        remote.Name = "updated on another device";
        await host.WaraqData.SaveTxnAsync(remote);
        row.Liters = 12m;
        await page.SaveTxnAsync(row);
        row.Liters = 14m;
        await page.SaveTxnAsync(row);
        other.WorkerName = "new worker";
        await host.WaraqData.SaveShiftAsync(other);
        shift.CashCount = "500:2";
        await host.WaraqData.SaveShiftAsync(shift);

        using var db = _dbf.Create();
        var saved = db.WaraqTransactions.Single(t => t.Id == row.Id);
        Assert.Equal(remote.Name, saved.Name);
        Assert.Equal(14m, saved.Liters);
        var header = db.WaraqShifts.Single(s => s.Id == shift.Id);
        Assert.Equal(other.WorkerName, header.WorkerName);
        Assert.Equal(shift.CashCount, header.CashCount);
        foreach (var (uid, expected) in new[] {
            (row.SyncUid, new[] { "Name", "Liters", "Liters" }),
            (shift.SyncUid, new[] { "WorkerName", "CashCount" }) })
        {
            var changes = db.SyncOps.Where(o => o.RowUid == uid && o.OpType == "update")
                .OrderBy(o => o.Id).Select(o => o.FieldsJson).ToList();
            Assert.Equal(expected, changes.Select(json =>
            {
                using var fields = JsonDocument.Parse(json);
                return string.Join(",", fields.RootElement.EnumerateObject().Select(p => p.Name));
            }));
        }
        await page.PostPendingAsync();
    }

    [Fact]
    public async Task CashboxAmountEditKeepsBlankCellsOutOfTheUpdate()
    {
        var host = new PumpYaqobi.App.Services.AppHost(_file);
        host.Session.SignIn(UserRole.Admin, "test");
        var entry = new SafeEntry { Amount = 100m, Note = null, DateShamsi = "1405/07/01" };
        await host.SafeLedger.AddAsync(entry);
        var section = new PumpYaqobi.App.ViewModels.Sections.SafeSectionViewModel(host);
        var row = new PumpYaqobi.App.ViewModels.Sections.SafeRowViewModel(
            Assert.Single(await host.SafeLedger.ListAsync(null)), section);
        row.AmountText = "250";
        await row.FlushAsync();

        using var db = _dbf.Create();
        var saved = Assert.Single(db.SafeEntries);
        Assert.Null(saved.Note);
        Assert.Equal(250m, saved.Amount);
        var update = Assert.Single(db.SyncOps.Where(o => o.OpType == "update" && o.RowUid == saved.SyncUid));
        using var fields = JsonDocument.Parse(update.FieldsJson);
        Assert.Equal(new[] { "Amount" }, fields.RootElement.EnumerateObject().Select(p => p.Name));

        row.Note = "receipt";
        await row.FlushAsync();
        row.Note = "";
        await row.FlushAsync();
        Assert.Equal("", (await host.SafeLedger.ListAsync(null)).Single().Note);
    }

    [Fact]
    public async Task DetachedEditorsSaveOnlyTheirOwnFields()
    {
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "test");
        var perm = new PermissionService(session);
        var ledger = new LedgerService<SafeEntry>(_dbf, perm, new TrashService(_dbf, perm, session),
            "safe", r => r.Title);
        await ledger.AddAsync(Row());
        var a = Assert.Single(await ledger.ListAsync(null));
        var b = Assert.Single(await ledger.ListAsync(null));
        a.Title = "updated";
        await ledger.UpdateAsync(a);
        b.Amount = 250;
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ledger.UpdateAsync(b, cancelled.Token));
        }
        await ledger.UpdateAsync(b);
        await ledger.UpdateAsync(b);

        using var db = _dbf.Create();
        var saved = db.SafeEntries.Single();
        Assert.Equal(a.Title, saved.Title);
        Assert.Equal(b.Amount, saved.Amount);
        var fields = db.SyncOps.Where(o => o.OpType == "update").OrderBy(o => o.Id)
            .Select(o => o.FieldsJson).ToList();
        Assert.Equal(2, fields.Count);
        Assert.Collection(fields, f => CheckField(f, "Title"), f => CheckField(f, "Amount"));

        static void CheckField(string json, string field)
        {
            using var doc = JsonDocument.Parse(json);
            Assert.Equal(new[] { field }, doc.RootElement.EnumerateObject()
                .Select(p => p.Name));
        }
    }

    [Fact]
    public void DetachedEditUsesTheSameWindowsFileBeforeAndAfterOpeningSQLite()
    {
        var slashPath = _file.Replace('\\', '/');
        var factory = new PumpDbFactory(slashPath);
        using (var seed = factory.Create())
        {
            seed.SafeEntries.Add(Row("seed"));
            seed.SaveChanges();
        }
        SafeEntry row;
        using (var reader = factory.Create())
            row = reader.SafeEntries.AsNoTracking().Single();
        row.Title = "edited";
        using (var writer = factory.Create())
        {
            writer.TrackEdit(row);
            writer.SaveChanges();
        }
        using var verify = _dbf.Create();
        Assert.Equal("edited", verify.SafeEntries.AsNoTracking().Single().Title);
    }

    [Fact]
    public void DetachedEditCannotWriteIntoAnotherLedgerWithTheSameLocalId()
    {
        using var other = new SyncOpLogTests();
        using var first = _dbf.Create();
        using var second = other._dbf.Create();
        first.SafeEntries.Add(Row("first"));
        second.SafeEntries.Add(Row("second"));
        first.SaveChanges();
        second.SaveChanges();
        var row = first.SafeEntries.AsNoTracking().Single();
        Assert.Equal(row.Id, second.SafeEntries.Single().Id);
        row.Title = "changed";
        Assert.Throws<InvalidOperationException>(() => second.TrackEdit(row));
        Assert.Equal("second", second.SafeEntries.AsNoTracking().Single().Title);
        Assert.Empty(second.SyncOps.Where(o => o.OpType == "update"));
    }

    [Fact]
    public void Afzoodan_Yek_Op_E_Insert_Misazad()
    {
        using (var db = _dbf.Create())
        {
            db.SafeEntries.Add(Row());
            db.SaveChanges();
        }

        using var read = _dbf.Create();
        var op = Assert.Single(read.SyncOps.Where(x => x.TableName == nameof(SafeEntry)).ToList());
        Assert.Equal("insert", op.OpType);
        Assert.False(op.Synced);
        //  شناسه ULID است و مرتب — سرور با همین «تکراری» را می‌شناسد
        Assert.True(Ulid.IsUlid(op.OpId));
        //  و شناسهٔ ردیف همان چیزی است که روی خودِ ردیف نشسته
        var row = read.SafeEntries.Single();
        Assert.Equal(row.SyncUid, op.RowUid);
        Assert.False(string.IsNullOrEmpty(row.SyncUid));
    }

    /// <summary>
    /// ⛔ <b>مهم‌ترین سنجهٔ این پرونده</b>: «تغییرِ یک حرف در یک اسم = یک op
    /// با یک فیلد». بی این، هر ویرایشِ کوچک کلِ ردیف را می‌فرستاد و قانونِ
    /// طلاییِ بندِ ۲۰٫۰ («فقط تغییر») بی‌معنا می‌شد.
    /// </summary>
    [Fact]
    public void Virayesh_Faghat_Filde_Avaz_Shode_Ra_Mibarad()
    {
        long id;
        using (var db = _dbf.Create())
        {
            var row = Row();
            db.SafeEntries.Add(row);
            db.SaveChanges();
            id = row.Id;
        }

        using (var db = _dbf.Create())
        {
            var row = db.SafeEntries.Single(x => x.Id == id);
            row.Title = "نامِ تازه";
            db.SaveChanges();
        }

        using var read = _dbf.Create();
        var update = read.SyncOps.Where(x => x.OpType == "update").OrderBy(x => x.Id).ToList().Last();
        using var doc = JsonDocument.Parse(update.FieldsJson);
        var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();

        Assert.Contains("Title", keys);
        //  مبلغ عوض نشده، پس نباید برود
        Assert.DoesNotContain("Amount", keys);
        Assert.DoesNotContain("UpdatedAt", keys);
        Assert.Equal("نامِ تازه", doc.RootElement.GetProperty("Title").GetString());
    }

    /// <summary>حذف فیلد ندارد — همان «چند صد بایت»ِ بندِ ۲۰٫۰.</summary>
    [Fact]
    public void Hazf_Hich_Fildi_Nadarad_Va_Zire_Yek_Kilobyte_Ast()
    {
        using (var db = _dbf.Create())
        {
            db.SafeEntries.Add(Row());
            db.SaveChanges();
        }

        using (var db = _dbf.Create())
        {
            db.SafeEntries.Remove(db.SafeEntries.Single());
            db.SaveChanges();
        }

        using var read = _dbf.Create();
        var del = read.SyncOps.Where(x => x.OpType == "delete").ToList();
        var op = Assert.Single(del);
        Assert.Equal("{}", op.FieldsJson);
        //  خودِ ردیف نرم حذف شده، نه واقعاً
        Assert.Empty(read.SafeEntries.ToList());
        Assert.NotEmpty(read.SafeEntries.IgnoreQueryFilters().ToList());
        //  بندِ ۲۰٫۱۰: «پاک کردنِ یک اسم = درخواستی کمتر از یک کیلوبایت»
        var wire = op.TableName.Length + op.RowUid.Length + op.OpId.Length + op.FieldsJson.Length + 64;
        Assert.True(wire < 1024, $"بدنهٔ حذف {wire} بایت شد");
    }

    // ── ۲) جدول‌های محلی ───────────────────────────────────────────────

    /// <summary>
    /// ⛔ رمزِ محلی، تنظیمات، سطلِ زباله و دفترِ کارها هیچ‌وقت به سرور
    /// نمی‌روند — همان چهارتایی که فهرستِ سفیدِ سرور هم ندارد. فرستادنشان
    /// یعنی رمزِ یک پمپ روی کامپیوترِ دیگری بنشیند.
    /// </summary>
    [Fact]
    public void Jadvalhaye_Mahalli_Hich_Opi_Nemisazand()
    {
        using (var db = _dbf.Create())
        {
            db.Settings.Add(new Setting { Key = "k", Value = "v" });
            db.Users.Add(new AppUser { UserName = "u", PasswordHash = "h", Role = UserRole.Admin });
            db.SaveChanges();
        }

        using var read = _dbf.Create();
        Assert.Empty(read.SyncOps.Where(x => x.TableName == nameof(Setting)).ToList());
        Assert.Empty(read.SyncOps.Where(x => x.TableName == nameof(AppUser)).ToList());
    }

    // ── ۳) op و داده در یک تراکنش ─────────────────────────────────────

    /// <summary>
    /// ⛔ هیچ‌وقت داده بی op و هیچ op بی داده نمی‌ماند: هر دو در یک
    /// <c>SaveChanges</c> می‌نشینند. سنجه‌اش شمارِ برابرِ ردیف و op است.
    /// </summary>
    [Fact]
    public void Op_Va_Dade_Ba_Ham_Minshinand()
    {
        using (var db = _dbf.Create())
        {
            for (var i = 0; i < 25; i++) db.SafeEntries.Add(Row("ردیف " + i));
            db.SaveChanges();
        }

        using var read = _dbf.Create();
        Assert.Equal(25, read.SafeEntries.Count());
        Assert.Equal(25, read.SyncOps.Count(x => x.TableName == nameof(SafeEntry) && x.OpType == "insert"));
    }

    /// <summary>خاموش بودنِ دفتر یعنی هیچ opی — برای مهاجرت و بازگردانی.</summary>
    [Fact]
    public void Daftar_Khamush_Hich_Opi_Nemisazad()
    {
        OpLog.Enabled = false;
        try
        {
            using var db = _dbf.Create();
            db.SafeEntries.Add(Row());
            db.SaveChanges();
        }
        finally { OpLog.Enabled = true; }

        using var read = _dbf.Create();
        Assert.Empty(read.SyncOps.ToList());
        //  ولی خودِ ردیف نشسته
        Assert.Single(read.SafeEntries.ToList());
    }

    // ── ۴) مهاجرت ─────────────────────────────────────────────────────

    /// <summary>
    /// ══ مهاجرت از دیتابیسِ امروزِ مشتری ═══════════════════════════════
    ///
    /// یک دیتابیسِ «قدیمی» ساخته می‌شود (بی ستونِ <c>SyncUid</c> و بی
    /// جدول‌های همگام‌سازی)، پر می‌شود، و بعد <see cref="PumpDbFactory.EnsureReady"/>
    /// رویش می‌دود.
    ///
    /// ⛔ هیچ ردیفی نباید گم شود، و هر ردیف باید شناسهٔ خودش را بگیرد —
    /// شناسه‌ای که با شناسهٔ ردیفِ دیگر یکی نباشد.
    /// </summary>
    [Fact]
    public void Mohajerat_Az_Daftare_Ghadimi_Hich_Radifi_Ra_Nemibarad()
    {
        var file = Path.Combine(Path.GetTempPath(), $"pump-mig-{Guid.NewGuid():N}.db");
        try
        {
            //  ۱) دیتابیسِ «قدیمی»: ستونِ SyncUid و جدول‌های Sync برداشته می‌شوند
            var dbf = new PumpDbFactory(file);
            dbf.EnsureReady();
            using (var db = dbf.Create())
            {
                for (var i = 0; i < 40; i++)
                    db.SafeEntries.Add(new SafeEntry
                    { Title = "کهنه " + i, Amount = i, DateKey = 14050700 + i, MonthKey = "1405/07" });
                db.SaveChanges();

                db.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS \"SyncOps\";");
                db.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS \"SyncState\";");
                //  SQLite ستون را حذف می‌کند (۳٫۳۵ به بعد)؛ نشد، خالی‌اش می‌کنیم
                try { db.Database.ExecuteSqlRaw("ALTER TABLE \"SafeEntries\" DROP COLUMN \"SyncUid\";"); }
                catch { db.Database.ExecuteSqlRaw("UPDATE \"SafeEntries\" SET \"SyncUid\" = NULL;"); }
                //  مهر را هم پاک می‌کنیم تا وصله‌ها واقعاً بدوند
                db.Database.ExecuteSqlRaw("DELETE FROM \"Settings\" WHERE \"Key\" = 'schema.stamp';");
            }

            //  ۲) نسخهٔ امروز بالا می‌آید
            var again = new PumpDbFactory(file);
            again.EnsureReady();

            //  ۳) هیچ ردیفی نرفته، و هر کدام شناسهٔ یکتای خودش را دارد
            using var read = again.Create();
            var rows = read.SafeEntries.ToList();
            Assert.Equal(40, rows.Count);
            Assert.All(rows, r => Assert.False(string.IsNullOrEmpty(r.SyncUid)));
            Assert.Equal(40, rows.Select(r => r.SyncUid).Distinct().Count());
            //  و مبالغ دست‌نخورده‌اند
            Assert.Equal(39m, rows.Single(r => r.Title == "کهنه 39").Amount);
        }
        finally
        {
            foreach (var f in new[] { file, file + "-wal", file + "-shm" })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    /// <summary>
    /// ⛔ ریشهٔ شناسه‌ها <b>یک بار</b> ساخته می‌شود و عوض نمی‌شود: عوض شدنش
    /// یعنی همان ردیف‌ها بارِ دوم با شناسهٔ دیگری به سرور می‌روند، یعنی
    /// کلِ دفتر دو برابر.
    /// </summary>
    [Fact]
    public void Risheye_Shenase_Yek_Bar_Sakhte_Mishavad()
    {
        string first;
        using (var db = _dbf.Create()) first = db.SyncState.Single(x => x.Id == 1).UidSeed;
        Assert.False(string.IsNullOrEmpty(first));

        new PumpDbFactory(_file).EnsureReady();

        using var read = _dbf.Create();
        Assert.Equal(first, read.SyncState.Single(x => x.Id == 1).UidSeed);
    }

    // ── ULID ──────────────────────────────────────────────────────────

    /// <summary>
    /// ⚠️ در یک میلی‌ثانیه هم تکراری نمی‌سازد. بی این، صد ردیفِ یک ذخیرهٔ
    /// دسته‌ای می‌توانست دو شناسهٔ برابر بسازد و سرور ردیفِ دوم را
    /// «تکراری» می‌شمرد — یعنی دادهٔ گم‌شده.
    /// </summary>
    [Fact]
    public void Ulid_Dar_Yek_Milisanie_Ham_Tekrari_Nemisazad()
    {
        var ids = new List<string>();
        for (var i = 0; i < 5_000; i++) ids.Add(Ulid.New(1_758_300_000_123));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.True(Ulid.IsUlid(id)));
        //  و مرتب است: همان زمان ⇒ همان ده نویسهٔ اول، و بقیه بالارونده
        Assert.Equal(ids.OrderBy(x => x, StringComparer.Ordinal).ToList(), ids);
    }

    [Fact]
    public void Ulid_Ba_Gozashte_Zaman_Bozorgtar_Mishavad()
    {
        var early = Ulid.New(1_000_000_000_000);
        var late = Ulid.New(2_000_000_000_000);
        Assert.True(string.CompareOrdinal(early, late) < 0);
    }
}
