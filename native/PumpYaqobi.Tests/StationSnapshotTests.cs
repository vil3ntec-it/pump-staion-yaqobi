using System.Text.Json;
using PumpYaqobi.App.Services;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ آن‌چه به گوشیِ کارمند می‌رسد ═══════════════════════════════════════════
///
/// خواستهٔ صاحب ریپو: «اپ برای اندروید برای کارمندان تا قرض‌داران را چک کنند
/// که موجودی دارند یا نه — که اضافه ندهند — و موجودیِ تیل در مخزن را ببینند»،
/// و «رباتی که هر بخش و هر ماه را جواب بدهد».
///
/// پس این‌جا سنجیده می‌شود که عکسِ منتشرشده واقعاً همان چیزهاست و عددهایش با
/// عددهای خودِ برنامه یکی است — نه یک حسابِ تازه.
/// </summary>
public class StationSnapshotTests
{
    [Fact]
    public async Task Background_tank_alerts_equal_the_complete_station_snapshot_beyond_the_purchase_window()
    {
        var host = Host();
        await using (var db = host.Db.Create())
        {
            for (int i = 1; i <= 1100; i++)
                db.FuelPurchases.Add(new FuelPurchase
                {
                    Fuel = i % 2 == 0 ? FuelType.Petrol : FuelType.Diesel,
                    DateShamsi = i % 3 == 0 ? "1404/02/15" : "1403/08/01",
                    Liters = i * .017m, TotalAfn = i * 11.125m, TotalUsd = i / 32m,
                    DeletedAt = i == 1 ? DateTime.UtcNow : null
                });
            await db.SaveChangesAsync();
        }
        var snapshot = await StationSnapshot.BuildAsync(host);
        var watch = new AlertWatch();
        Assert.True(await watch.CheckAsync(host, force: true));
        Assert.Equal(JsonSerializer.Serialize(snapshot["tank"]), JsonSerializer.Serialize(watch.Tank));
    }

    [Fact]
    public async Task CloudRetailWindowMatchesFullSnapshotTrimmingWithoutChangingTotals()
    {
        var host = Host();
        await using (var db = host.Db.Create())
        {
            for (int i = 0; i < 1200; i++)
                db.RetailRows.Add(new RetailRow
                {
                    DateShamsi = i < 1195 ? "1401/10/04" : i < 1199 ? "1402/03/12" : "1403/07/01",
                    Name = "خرید " + i, ByMoney = i % 3 == 0, Bardagi = i / 16m,
                    Liters = 1.125m, PricePerLiter = 72.5m, Rasid = 2.375m,
                    DeletedAt = i == 2 ? DateTime.UtcNow : null
                });
            await db.SaveChangesAsync();
        }
        await using (var db = host.Db.Create())
        {
            for (int i = 0; i < 240; i++)
            {
                db.Expenses.Add(new Expense { DateShamsi = PumpYaqobi.Application.Localization.Shamsi.Today(), Amount = 7.125m });
                db.SafeEntries.Add(new SafeEntry { DateShamsi = "1401/10/04", Amount = 0.125m });
                db.ExchangeRows.Add(new ExchangeRow { DateShamsi = "1402/03/12", Amount = 75.25m, Rate = 71.5m });
            }
            await db.SaveChangesAsync();
        }
        var original = await StationSnapshot.BuildAsync(host);
        Assert.Equal(1199, Json(original).GetProperty("sections").GetProperty("chakana").GetProperty("rows").GetArrayLength());
        foreach (var budget in new[] { 1, 2_800, 8_000, 23_000, 65_000, StationSnapshot.CloudBudgetBytes })
        {
            var expected = StationSnapshot.ForCloud(original, budget);
            var actual = await StationSnapshot.BuildCloudAsync(host, budget: budget);
            Assert.Equal(StationPublisher.HashOf(expected), StationPublisher.HashOf(actual));
        }
    }

    [Fact]
    public void StreamingSizeHashAndCloudBoundaryMatchOriginalUtf8()
    {
        var section = new Dictionary<string, object?>
        {
            ["m"] = new List<string> { "1404/01", "1404/02", "1404/03" },
            ["rows"] = new List<string[]> { new[] { new string('پ', 50000) }, new[] { "۲" }, new[] { "۳" } },
        };
        var snap = new Dictionary<string, object?>
        {
            ["sections"] = new Dictionary<string, object?> { ["safe"] = section },
            ["title"] = "قرض 💧", ["amount"] = 45.125m,
        };
        var hash = System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snap));
        snap["atUtc"] = 1;
        snap["seq"] = 2;
        snap["at"] = 3;
        Assert.Equal(Convert.ToHexString(hash), StationPublisher.HashOf(snap));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snap, StationSnapshot.Compact).Length;
        Assert.Equal(bytes, StationSnapshot.WireBytes(snap));
        Assert.Same(snap, StationSnapshot.ForCloud(snap, bytes));
        var trimmed = StationSnapshot.ForCloud(snap, bytes - 1);
        Assert.Equal(2, Json(trimmed).GetProperty("sections").GetProperty("safe").GetProperty("rows").GetArrayLength());
        Assert.Equal(3, Json(snap).GetProperty("sections").GetProperty("safe").GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task SnapshotReadsCurrentExpensesAndRetailHistoryOnEveryBuild()
    {
        var host = Host();
        var today = PumpYaqobi.Application.Localization.Shamsi.Today();
        await host.ExpenseLedger.AddAsync(new Expense { DateShamsi = today, Title = "A", Amount = 77m });
        await host.ExpenseLedger.AddAsync(new Expense { DateShamsi = "1399/02/01", Title = "B", Amount = 9m });
        var first = Json(await StationSnapshot.BuildAsync(host));
        Assert.Equal("77", first.GetProperty("banner")[3][1].GetString());
        await host.ExpenseLedger.AddAsync(new Expense { DateShamsi = today, Title = "C", Amount = 23m });
        var second = Json(await StationSnapshot.BuildAsync(host));
        Assert.Equal("100", second.GetProperty("banner")[3][1].GetString());
        Assert.Equal(3, second.GetProperty("sections").GetProperty("expense").GetProperty("rows").GetArrayLength());
        await host.RetailLedger.AddAsync(new RetailRow
            { DateShamsi = today, Name = "A", ByMoney = true, Bardagi = 123m, Rasid = 23m });
        await host.RetailLedger.AddAsync(new RetailRow
            { DateShamsi = today, Name = "B", Liters = 2.5m, PricePerLiter = 50m, Rasid = 5m });
        var rows = await host.History.FeedAsync("chakana");
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, x => x.Amount == 123m && x.Detail.Contains("100"));
        Assert.Contains(rows, x => x.Amount == 125m && x.Detail.Contains("120"));
    }

    [Fact]
    public void SmallNumberFormattingMatchesDecimalIncludingFractionalAndBoundaryValues()
    {
        foreach (var x in new[] { -1m, 0m, 0.005m, 7.00m, 999.99m, 1000m, 1001m, decimal.MaxValue })
        {
            var expected = x.ToString(x == decimal.Truncate(x) ? "#,##0" : "#,##0.##",
                System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(expected, PumpYaqobi.Application.Localization.Shamsi.Money(x));
        }
    }

    private static AppHost Host()
    {
        var host = new AppHost(
            Path.Combine(Path.GetTempPath(), "pump-live-" + Guid.NewGuid().ToString("N"), "pump.db"));
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        return host;
    }

    private static JsonElement Json(Dictionary<string, object?> snap) =>
        JsonDocument.Parse(JsonSerializer.Serialize(snap)).RootElement.Clone();

    /// <summary>
    /// عکس باید <b>سریال‌شدنی</b> باشد — وگرنه روی سرور هیچ‌وقت نمی‌نشیند و
    /// گوشی صفحهٔ خالی می‌بیند.
    /// </summary>
    [Fact]
    public async Task TheSnapshotIsRealJsonWithEverySectionInIt()
    {
        var snap = await StationSnapshot.BuildAsync(Host());
        var j = Json(snap);

        Assert.Equal(StationSnapshot.Version, j.GetProperty("v").GetInt32());
        Assert.True(j.GetProperty("seq").GetInt64() > 0);
        Assert.True(j.TryGetProperty("tank", out _));
        Assert.True(j.TryGetProperty("debtors", out _));

        var sections = j.GetProperty("sections");
        //  «حساب‌های پمپ» در گوشی همان بخش‌های برنامهٔ کامپیوتر است — پارچه، ورق،
        //  رسیدها و حاضری هم باید بروند (خواستهٔ صاحب ریپو، ۱۴۰۵/۰۶/۲۶).
        Assert.Equal(4, j.GetProperty("banner").GetArrayLength());
        foreach (var id in new[] { "safe", "sarrafi", "expense", "chakana", "extraincome",
                                   "company", "amanat", "invoice", "storage", "staff",
                                   "parcha", "waraq", "debtrasid", "parcharasid", "attendance" })
        {
            Assert.True(sections.TryGetProperty(id, out var sec), "بخشِ " + id + " نیست");
            // شکلِ واحدِ هر بخش — رباتِ گوشی روی همین حساب می‌کند
            foreach (var k in new[] { "t", "head", "rows", "m", "sum" })
                Assert.True(sec.TryGetProperty(k, out _), id + " کلیدِ " + k + " ندارد");
            Assert.Equal(sec.GetProperty("rows").GetArrayLength(),
                         sec.GetProperty("m").GetArrayLength());
        }
    }

    /// <summary>
    /// قفلِ اپ، همان رمزِ برنامهٔ نیتیو است — نه رمزِ جدا، و نه رمزِ خام.
    /// </summary>
    [Fact]
    public async Task TheGateIsTheDesktopPasswordAndNeverThePasswordItself()
    {
        var host = Host();
        var gate = Json(await StationSnapshot.BuildAsync(host)).GetProperty("gate").GetString()!;

        Assert.DoesNotContain("1234", gate);
        Assert.True(PasswordHasher.IsHashed(gate));
        Assert.True(PasswordHasher.Verify("1234", gate));
        Assert.False(PasswordHasher.Verify("4321", gate));

        // رمزِ برنامه که عوض شد، قفلِ اپ هم خودبه‌خود عوض می‌شود
        host.Auth.ChangePassword("admin", "1234", "5678");
        var gate2 = Json(await StationSnapshot.BuildAsync(host)).GetProperty("gate").GetString()!;
        Assert.True(PasswordHasher.Verify("5678", gate2));
        Assert.False(PasswordHasher.Verify("1234", gate2));
    }

    /// <summary>
    /// عددِ قرض‌دار در گوشی = عددِ همان حساب در برنامه. اگر این دو از هم جدا
    /// شوند، کارمند به کسی تیل می‌دهد که نباید.
    /// </summary>
    [Fact]
    public async Task ADebtorReachesThePhoneWithTheSameNumbersAsTheApp()
    {
        var host = Host();
        var person = await host.Debtors.AddDebtorAsync("هارون", "0700", false);
        var full = (await host.Debtors.LoadFullAsync(person.Id))!;
        var acct = full.MainAccount;

        await host.Debtors.SaveRowAsync(new DebtRow
        {
            FuelAccountId = acct.Id, Fuel = FuelType.Petrol,
            Liters = 300m, RasidFuel = 100m, DateShamsi = "1405/06/10",
        });

        var j = Json(await StationSnapshot.BuildAsync(host));
        var d = j.GetProperty("debtors").EnumerateArray()
                 .Single(x => x.GetProperty("name").GetString() == "هارون");

        Assert.Equal(person.Id, d.GetProperty("id").GetInt64());
        var a = d.GetProperty("accounts")[0];
        Assert.Equal("fuel", a.GetProperty("unit").GetString());
        Assert.Single(a.GetProperty("rows").EnumerateArray());

        // «الباقی» همان ۳۰۰ − ۱۰۰ است (فیصدیِ این حساب صفر است)
        var albaqi = a.GetProperty("sum").EnumerateArray()
                      .Single(b => b[0].GetString() == "الباقی")[1].GetString();
        Assert.Equal(200m, PumpYaqobi.Application.Localization.Shamsi.Num(albaqi));

        // سربرگِ مربعیِ هر تیل (۱۴۰۵/۰۷/۱۶): [تیل، بردگی، رسید، فیصدی، الباقی] —
        // جمعِ الباقیِ تیل‌ها همان الباقیِ دفتر است، پس عددِ تازه‌ای ساخته نشده.
        var fuels = a.GetProperty("fuels").EnumerateArray().ToList();
        Assert.Equal(2, fuels.Count);
        Assert.StartsWith("پطرول", fuels[0][0].GetString());
        Assert.Equal(300m, PumpYaqobi.Application.Localization.Shamsi.Num(fuels[0][1].GetString()));
        Assert.Equal(100m, PumpYaqobi.Application.Localization.Shamsi.Num(fuels[0][2].GetString()));
        Assert.Equal(200m, fuels.Sum(f => PumpYaqobi.Application.Localization.Shamsi.Num(f[4].GetString())));
        Assert.Contains(a.GetProperty("st").GetString(), new[] { "ok", "low", "out", "none" });
    }

    /// <summary>مخزن: همان عددی که بخشِ مخزن و داشبورد نشان می‌دهند.</summary>
    [Fact]
    public async Task TheTankStockReachesThePhone()
    {
        var host = Host();
        await host.StorageData.AddPurchaseAsync(new FuelPurchase
        {
            Fuel = FuelType.Petrol, Kg = 8000m, Density = 0.8m,
            PriceTon = 700m, UsdRate = 70m, DateShamsi = "1405/06/01",
        });

        var tank = Json(await StationSnapshot.BuildAsync(host)).GetProperty("tank");
        Assert.Equal(10000d, tank.GetProperty("petrol").GetProperty("in").GetDouble(), 2);
        Assert.Equal(10000d, tank.GetProperty("petrol").GetProperty("current").GetDouble(), 2);
        Assert.False(tank.GetProperty("petrol").GetProperty("low").GetBoolean());
        Assert.True(tank.TryGetProperty("diesel", out _));
    }

    /// <summary>
    /// ⛔ «دقیق مخزن‌ها را نشان نمی‌دهد» (۱۴۰۵/۰۷/۲۰): ظرفیت و درصد همان بخشِ مخزن —
    /// ظرفیتِ نوشته‌شده، وگرنه پیش‌فرضِ ‎DashboardService.TankCapacity‎؛ درصد = موجودی ÷ ظرفیت.
    /// </summary>
    [Fact]
    public async Task TheTankCapacityAndPercentAreTheStorageSectionNumbers()
    {
        var host = Host();
        await host.StorageData.AddPurchaseAsync(new FuelPurchase
        {
            Fuel = FuelType.Petrol, Kg = 8000m, Density = 0.8m,
            PriceTon = 700m, UsdRate = 70m, DateShamsi = "1405/06/01",
        });

        var tank = Json(await StationSnapshot.BuildAsync(host)).GetProperty("tank").GetProperty("petrol");
        Assert.Equal((double)PumpYaqobi.Application.Services.DashboardService.DefaultTankCapacity, tank.GetProperty("cap").GetDouble(), 2);
        Assert.False(tank.GetProperty("capSet").GetBoolean());
        Assert.Equal(100d, tank.GetProperty("pct").GetDouble(), 2);
        Assert.False(tank.TryGetProperty("tanks", out _));   // بی مخزنِ شماره‌دار ⇒ کلید نمی‌آید

        host.Settings.Set("tankCapacity_petrol", 32000m);
        tank = Json(await StationSnapshot.BuildAsync(host)).GetProperty("tank").GetProperty("petrol");
        Assert.Equal(32000d, tank.GetProperty("cap").GetDouble(), 2);
        Assert.True(tank.GetProperty("capSet").GetBoolean());
        Assert.Equal(31.3d, tank.GetProperty("pct").GetDouble(), 2);   // ۱۰٬۰۰۰ ÷ ۳۲٬۰۰۰ = ۳۱٫۲۵ ⇒ ۳۱٫۳
        Assert.Equal(31.3m, StationSnapshot.FillPercent(10000m, 32000m));
        Assert.Equal(0m, StationSnapshot.FillPercent(-50m, 1000m));
        Assert.Equal(100m, StationSnapshot.FillPercent(5000m, 1000m));
    }

    /// <summary>هر مخزنِ شماره‌دار جدا — همان ‎TankLevelsAsync‎ِ بخشِ مخزن، با شماره، ظرفیت و «در حالِ کشیدن».</summary>
    [Fact]
    public async Task EveryNumberedTankReachesThePhoneWithItsOwnLevel()
    {
        var host = Host();
        host.Settings.Set(SettingsService.LowStockThreshold, 7000m);
        Assert.Null(await host.StorageData.SaveTankAsync(new FuelTank { Fuel = FuelType.Petrol, Num = 1, Capacity = 8000m }));
        Assert.Null(await host.StorageData.SaveTankAsync(new FuelTank { Fuel = FuelType.Petrol, Num = 2, Capacity = 5000m }));
        var defs = await host.StorageData.TanksAsync(FuelType.Petrol);
        var buy = new FuelPurchase
        {
            Fuel = FuelType.Petrol, Kg = 8000m, Density = 0.8m,
            PriceTon = 700m, UsdRate = 70m, DateShamsi = "1405/06/01",
        };
        await host.StorageData.AddPurchaseAsync(buy);
        Assert.Null(await host.StorageData.SetFillsAsync(buy.Id, new Dictionary<long, decimal>
            { [defs[0].Id] = 6000m, [defs[1].Id] = 4000m }));

        var tanks = Json(await StationSnapshot.BuildAsync(host)).GetProperty("tank").GetProperty("petrol").GetProperty("tanks");
        var levels = await host.StorageData.TankLevelsAsync(FuelType.Petrol);
        Assert.Equal(2, tanks.GetArrayLength());
        for (var i = 0; i < 2; i++)
        {
            var t = tanks[i];
            Assert.Equal(levels[i].Num, t.GetProperty("n").GetInt32());
            Assert.Equal((double)levels[i].Capacity, t.GetProperty("cap").GetDouble(), 2);
            Assert.Equal((double)levels[i].Display, t.GetProperty("cur").GetDouble(), 2);
            Assert.Equal(levels[i].Active, t.GetProperty("act").GetBoolean());
        }
        Assert.Equal(6000d, tanks[0].GetProperty("cur").GetDouble(), 2);
        Assert.Equal(75d, tanks[0].GetProperty("pct").GetDouble(), 2);
        Assert.True(tanks[0].GetProperty("act").GetBoolean());
        Assert.True(tanks[0].GetProperty("low").GetBoolean());       // در حالِ کشیدن و زیرِ ۷٬۰۰۰
        Assert.Equal(80d, tanks[1].GetProperty("pct").GetDouble(), 2);
        Assert.False(tanks[1].GetProperty("low").GetBoolean());      // منتظر ⇒ هشدار ندارد
        Assert.False(Json(await StationSnapshot.BuildAsync(host)).GetProperty("tank").GetProperty("diesel").TryGetProperty("tanks", out _));
    }

    /// <summary>
    /// ⚠️ «چیزی عوض شده؟» نباید به زمان نگاه کند، وگرنه هر بیست ثانیه کلِ
    /// داده بی‌دلیل روی شبکه می‌رود.
    /// </summary>
    [Fact]
    public async Task TwoSnapshotsOfTheSameDataLookIdenticalToThePublisher()
    {
        var host = Host();
        var a = await StationSnapshot.BuildAsync(host);

        // همان داده، فقط با مهرِ زمانِ دیگر — دقیقاً کاری که حلقهٔ بیست‌ثانیه‌ای
        // هر بار می‌کند.
        var b = new Dictionary<string, object?>(a)
        {
            ["seq"] = (long)a["seq"]! + 9999,
            ["at"] = "1499/01/01",
            ["atUtc"] = DateTime.UtcNow.AddHours(3).ToString("O"),
        };
        Assert.Equal(StationPublisher.HashOf(a), StationPublisher.HashOf(b));

        // ولی اگر واقعاً چیزی عوض شود، حتماً دیده می‌شود
        await host.Debtors.AddDebtorAsync("کسی تازه", null, false);
        var c = await StationSnapshot.BuildAsync(host);
        Assert.NotEqual(StationPublisher.HashOf(a), StationPublisher.HashOf(c));
    }

    /// <summary>
    /// شاخهٔ انتشار جداست تا نسخهٔ وبِ قدیمی که کلِ ‎stations/&lt;کد&gt;‎ را یک‌جا
    /// ‎set‎ می‌کند، آن را پاک نکند.
    /// </summary>
    [Fact]
    public void ThePublishPathNeverCollidesWithTheOldSiteBranch()
    {
        Assert.Equal("stations/pump1-live", StationPublisher.PathOf("pump1"));
        //  ⛔ کدِ خالی دیگر «pump1»ی مشترک نمی‌شود — هیچ مسیری نمی‌سازد
        Assert.Equal("", StationPublisher.PathOf(""));
        Assert.Equal("", StationPublisher.PathOf(null));
        Assert.Equal("stations/kabul-live", StationPublisher.PathOf(" kabul "));
    }

    /// <summary>
    /// ══ خواندنِ دسته‌جمعی، همان چیزی که تک‌تک می‌داد ═══════════════════════
    ///
    /// ⚠️ ‎LoadAllAsync‎ برای این هست که کسی ‎LoadFullAsync‎ را در حلقه صدا
    /// نزند (چهار کوئری برای هر نفر). ولی «سریع‌تر» فقط وقتی ارزش دارد که
    /// <b>همان</b> را بدهد — پس این‌جا دو راه کنارِ هم گذاشته می‌شوند.
    /// </summary>
    [Fact]
    public async Task LoadingEveryoneAtOnceGivesTheSameThingAsOneByOne()
    {
        var host = Host();

        var a = await host.Debtors.AddDebtorAsync("هارون", "0700", false);
        var b = await host.Debtors.AddDebtorAsync("محمد", null, false);
        await host.Debtors.AddDebtorAsync("بی‌فاکتور", null, true);   // نباید بیاید

        var aMain = (await host.Debtors.LoadFullAsync(a.Id))!.MainAccount;
        var sub = await host.Debtors.AddSubAccountAsync(a.Id, "حسابِ دوم");

        await host.Debtors.SaveRowAsync(new DebtRow
        { FuelAccountId = aMain.Id, Fuel = FuelType.Petrol, Liters = 100m, RasidFuel = 40m, SortIndex = 0 });
        await host.Debtors.SaveRowAsync(new DebtRow
        { FuelAccountId = aMain.Id, Fuel = FuelType.Diesel, Liters = 50m, SortIndex = 1 });
        await host.Debtors.SaveRowAsync(new DebtRow
        { MoneyAccountId = sub.Id, Fuel = FuelType.Petrol, ByMoney = true, Bardagi = 900m, SortIndex = 0 });

        var all = await host.Debtors.LoadAllAsync(false);
        Assert.Equal(2, all.Count);
        Assert.DoesNotContain(all, p => p.Name == "بی‌فاکتور");

        foreach (var lite in new[] { a, b })
        {
            var one = (await host.Debtors.LoadFullAsync(lite.Id))!;
            var many = all.Single(p => p.Id == lite.Id);

            Assert.Equal(one.AllAccounts().Count(), many.AllAccounts().Count());

            // ⚠️ دو دفتر جدا می‌مانند — ردیفِ پولی نباید در دفترِ تیل بنشیند
            foreach (var (x, y) in one.AllAccounts().Zip(many.AllAccounts()))
            {
                Assert.Equal(x.Id, y.Id);
                Assert.Equal(x.FuelRows.Count, y.FuelRows.Count);
                Assert.Equal(x.MoneyRows.Count, y.MoneyRows.Count);
            }
        }

        var haroun = all.Single(p => p.Name == "هارون");
        Assert.Equal(2, haroun.MainAccount.FuelRows.Count);
        Assert.Empty(haroun.MainAccount.MoneyRows);
        Assert.Single(haroun.SubAccounts);
        Assert.Single(haroun.SubAccounts[0].MoneyRows);
        Assert.Empty(haroun.SubAccounts[0].FuelRows);

        // و شمارنده هم همان سه ردیف را می‌بیند، بی خواندنشان
        Assert.Equal(3, await host.Debtors.RowCountAsync());
    }

    /// <summary>ماهِ هر ردیف از تاریخِ شمسیِ خودش درمی‌آید — ورودیِ «ماه فلان»ِ ربات.</summary>
    [Theory]
    [InlineData("1405/06/22", "1405/06")]
    [InlineData("1404/12/01", "1404/12")]
    [InlineData("1405/06", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void TheMonthOfARowIsReadFromItsOwnDate(string? date, string expected)
        => Assert.Equal(expected, StationSnapshot.MonthOf(date));
}
