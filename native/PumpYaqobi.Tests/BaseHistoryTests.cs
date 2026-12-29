using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ پایهٔ کمتر، و تاریخچهٔ پایه‌ها ═══════════════════════════════════════════
///
/// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۷/۰۶):
///   «اگر پارچهٔ اول ۲۲۳۰۰۰ بود و چندین پارچه با عددهای بالاتر دادم و بعد یکی
///    پیدا شد که ۲۲۲۰۰۰ باشد… یک پیام بیاید بغلِ همان کادرِ شروع پایه و بگوید
///    این کمتر است و مانعی نباشد… و در تاریخچهٔ پارچه‌ها همهٔ شروع و ختم‌ها،
///    شب و روز، پشتِ سرِ هم با اسمِ کارمند و تاریخ و شماره و چندشنبه.»
/// </summary>
public class BaseHistoryTests : IDisposable
{
    private readonly string _file =
        Path.Combine(Path.GetTempPath(), $"pump-base-{Guid.NewGuid():N}.db");

    public void Dispose() { try { if (File.Exists(_file)) File.Delete(_file); } catch { } }

    private (ParchaDataService Parcha, PumpDbFactory Db) Host()
    {
        var dbf = new PumpDbFactory(_file);
        dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "آزمون");
        var perm = new PermissionService(session);
        var trash = new TrashService(dbf, perm, session);
        var settings = new SettingsService(dbf, perm);
        var sync = new ShiftWaraqSyncService(dbf, perm, new WaraqService(), settings);
        return (new ParchaDataService(dbf, perm, trash, new ParchaService(), sync, () => "1405/07/01"), dbf);
    }

    [Fact]
    public async Task Month_picker_skips_ties_and_deleted_months_and_keeps_fuels_separate()
    {
        var (service, factory) = Host();
        using var db = factory.Create();
        foreach (var date in new[] { "1404/12/29", "1405/02/01", "1405/02/01", "1405/02/30", "1405/04/05" })
            db.Reports.Add(new ParchaReport { Fuel = FuelType.Petrol, DateShamsi = date });
        db.Reports.Add(new ParchaReport { Fuel = FuelType.Diesel, DateShamsi = "1405/01/31" });
        await db.SaveChangesAsync();
        db.Reports.Remove(db.Reports.Single(r => r.DateShamsi == "1405/04/05"));
        await db.SaveChangesAsync();
        Assert.Equal(new[] { "1405/02", "1404/12" }, await service.MonthsAsync(FuelType.Petrol));
        Assert.Equal(new[] { "1405/01" }, await service.MonthsAsync(FuelType.Diesel));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.MonthsAsync(FuelType.Diesel, new CancellationToken(true)));
    }

    [Fact]
    public async Task Report_cards_seek_within_a_day_then_cross_months_without_losing_shifts()
    {
        var (service, factory) = Host();
        using var db = factory.Create();
        for (int i = 1; i <= 143; ++i)
        {
            var date = i < 66 ? "1404/12/01" : "1405/01/02";
            db.Reports.Add(new ParchaReport
            {
                Fuel = i % 7 == 0 ? FuelType.Diesel : FuelType.Petrol, ReportNum = i,
                DateKey = PumpYaqobi.Application.Localization.Shamsi.Key(date), DateShamsi = date,
                DayShift = new ShiftData { Name = $"Day{i}" },
                NightShift = i % 2 == 0 ? new ShiftData { Name = $"Night{i}" } : null
            });
        }
        await db.SaveChangesAsync();
        db.Reports.Remove(db.Reports.OrderBy(r => r.Id).First());
        await db.SaveChangesAsync();
        foreach (var fuel in new[] { FuelType.Petrol, FuelType.Diesel })
        {
            var all = await service.ListAsync(fuel, null);
            Assert.Equal(all.Count, await service.CountAsync(fuel));
            foreach (var f in new[] { "", "1404/", "/01/", "missing" })
            {
                var expected = all.Where(r => r.DateShamsi.Contains(f)).Reverse().ToList();
                var page = service.ReadLogPage(fuel, f, null, false);
                var seen = new List<ParchaReport>();
                while (true)
                {
                    Assert.InRange(page.Rows.Count, 0, ParchaDataService.LogPageSize);
                    seen.AddRange(page.Rows);
                    if (!page.More) break;
                    var last = page.Rows[^1];
                    var next = service.ReadLogPage(fuel, f, new(last.DateKey, last.Id), false);
                    var first = next.Rows[0];
                    var back = service.ReadLogPage(fuel, f, new(first.DateKey, first.Id), true);
                    Assert.Equal(page.Rows.Select(r => r.Id), back.Rows.Select(r => r.Id));
                    Assert.Equal(seen.Count > page.Rows.Count, back.More);
                    page = next;
                }
                Assert.Equal(expected.Select(r => (r.Id, r.DayShift?.Name, r.NightShift?.Name)),
                    seen.Select(r => (r.Id, r.DayShift?.Name, r.NightShift?.Name)));
            }
        }
        Assert.Throws<OperationCanceledException>(() =>
            service.ReadLogPage(FuelType.Petrol, "", null, false, new CancellationToken(true)));
    }

    private static Task<ShiftSaveResult> Save(ParchaDataService p, string date, string name,
                                              int num, decimal start, decimal end, bool force = true,
                                              bool low = false) =>
        p.SaveShiftFlowAsync(new ShiftSaveRequest(
            FuelType.Petrol, ShiftKind.Day, date, name, num,
            start, end, 60m, 0m, 0m, 0m, "", 20m, force, low));

    /// <summary>
    /// «بزرگ‌ترین ختمِ ثبت‌شده» — و **فقط همان شمارهٔ پایه**، چون هر پایه
    /// شمارندهٔ خودش را دارد و مقایسهٔ پایهٔ ۱ با پایهٔ ۳ بی‌معناست.
    /// </summary>
    [Fact]
    public async Task LastBase_IsTheHighestEndOfThatPumpOnly()
    {
        var (p, _) = Host();
        await Save(p, "1405/07/01", "احمد", 1, 222000m, 223000m);
        await Save(p, "1405/07/02", "محمود", 1, 223000m, 224500m);
        await Save(p, "1405/07/02", "کریم", 3, 10m, 90m);

        Assert.Equal(224500m, await p.LastBaseAsync(FuelType.Petrol, 1));
        Assert.Equal(90m, await p.LastBaseAsync(FuelType.Petrol, 3));
        Assert.Equal(224500m, await p.LastBaseAsync(FuelType.Petrol, 0));   // «هر شماره‌ای»
        Assert.Equal(0m, await p.LastBaseAsync(FuelType.Diesel, 1));        // دیزل دفترِ خودش را دارد
    }

    /// <summary>
    /// تاریخچه: از قدیم به تازه، با نام و تاریخ و شماره و روزِ هفته — و
    /// ستونِ سرخِ «کمتر» دقیقاً روی همان پارچه‌ای که عقب رفته.
    /// </summary>
    [Fact]
    public async Task BaseHistory_IsOldestFirstAndFlagsTheOneThatWentBackwards()
    {
        var (p, _) = Host();
        await Save(p, "1405/07/01", "احمد", 1, 222000m, 223000m);
        await Save(p, "1405/07/02", "محمود", 1, 223000m, 224000m);
        await Save(p, "1405/07/03", "کریم", 1, 222000m, 222500m);   // ← عقب رفت

        var h = await p.BaseHistoryAsync(FuelType.Petrol);
        Assert.Equal(3, h.Count);
        Assert.Equal(new[] { "احمد", "محمود", "کریم" }, h.Select(x => x.Name).ToArray());
        Assert.All(h, r => Assert.Equal(1, r.PumpNum));
        Assert.All(h, r => Assert.NotEqual("", r.DayName));          // چندشنبه است
        Assert.All(h, r => Assert.Equal(ShiftKind.Day, r.Kind));

        Assert.False(h[0].Low);      // اولی مبنا است، عقب‌رفتنی ندارد
        Assert.False(h[1].Low);
        Assert.True(h[2].Low);       // ۲۲۲۰۰۰ < ۲۲۴۰۰۰
    }

    /// <summary>
    /// ⛔ نشان فقط **رنگ** است: ذخیره انجام می‌شود، عددها دست نمی‌خورند، و
    /// ردیفِ ورق همان ردیفِ همیشگی است — فقط ‎LowBase‎ش راست می‌شود.
    /// </summary>
    [Fact]
    public async Task TheLowBaseMarkNeverBlocksTheSaveAndChangesNoNumber()
    {
        var (p, dbf) = Host();
        var res = await Save(p, "1405/07/05", "احمد", 2, 100m, 500m, low: true);
        Assert.True(res.Ok);
        Assert.Equal(100m, res.Shift!.Start);
        Assert.Equal(500m, res.Shift.End);

        // ⚠️ هر خواندن در بلوکِ خودش بسته می‌شود: اتصالِ بازِ خواننده حینِ
        // نوشتنِ بعدی روی SQLite یعنی «database is locked»ِ گاه‌به‌گاه.
        await using (var db = dbf.Create())
        {
            var pump = await db.WaraqPumps.AsNoTracking().SingleAsync();
            Assert.True(pump.LowBase);
            Assert.Equal(100m, pump.Start);
            Assert.Equal(500m, pump.End);
        }

        // و ذخیرهٔ بعدیِ همان پارچه بی نشان، سرخی را برمی‌دارد
        await p.SaveShiftFlowAsync(new ShiftSaveRequest(
            FuelType.Petrol, ShiftKind.Day, "1405/07/05", "احمد", 2,
            100m, 500m, 60m, 0m, 0m, 0m, "", 20m, false, false));

        await using (var db2 = dbf.Create())
            Assert.False((await db2.WaraqPumps.AsNoTracking().SingleAsync()).LowBase);
    }
}
