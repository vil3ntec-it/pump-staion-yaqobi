using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.Tests;

/// <summary>
/// ══ تاریخچه‌ها ═════════════════════════════════════════════════════════════
/// ‎_hcFeed‎ / ‎renderHistoryCenter‎ / ‎renderHistoryView‎.
///
/// دو چیز باید درست باشد و بس: **کدام ردیف‌ها** می‌آیند و **با چه عددی**.
/// عددها از همان سرویس‌های محاسباتیِ خودِ برنامه می‌آیند، پس اگر این‌جا با
/// آن‌ها یکی نباشند یعنی تاریخچه دارد عددِ دومی می‌سازد — بدترین حالت.
/// </summary>
public class HistoryTests : IDisposable
{
    private readonly string _file =
        Path.Combine(Path.GetTempPath(), $"pump-hist-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (File.Exists(_file)) File.Delete(_file); } catch { }
    }

    [Fact]
    public async Task Date_seek_matches_full_history_and_pdf_even_across_repeated_dates_and_deleted_rows()
    {
        var (history, factory) = Host();
        using (var db = factory.Create())
        {
            for (int i = 0; i < 2060; i++)
                db.RetailRows.Add(new RetailRow
                {
                    DateKey = i == 0 ? 0 : i < 300 ? 14040202 : 14050101,
                    DateShamsi = i == 0 ? "" : i < 300 ? "1404/02/02" : "1405/01/01",
                    Name = i % 13 == 0 ? "\t" : "حساب " + i,
                    Liters = i % 13 == 0 ? 0m : 2.125m,
                    PricePerLiter = 77.25m,
                });
            await db.SaveChangesAsync();
            db.RetailRows.Remove(db.RetailRows.First(x => x.Id == 8));
            await db.SaveChangesAsync();
        }
        var all = await history.FeedAsync("chakana");
        var first = (await history.TryPageAsync("chakana"))!;
        Assert.Equal(new[] {"1405/01", "1404/02"}, first.Months);
        Assert.Equal(all.Take(256), first.Rows);
        var next = (await history.TryPageAsync("chakana", anchor: first.Last, opening: false))!;
        Assert.Equal(all.Skip(256).Take(256), next.Rows);
        var back = (await history.TryPageAsync("chakana", anchor: next.First, reverse: true, opening: false))!;
        Assert.Equal(first.Rows, back.Rows);
        Assert.False(back.Previous);
        var output = new List<HistoryRow>();
        history.ForEachHistoryPage("chakana", int.MinValue, int.MaxValue, output.AddRange);
        Assert.Equal(all, output);
        output.Clear();
        history.ForEachHistoryPage("chakana", 14040200, 14040299, output.AddRange);
        Assert.Equal(all.Where(r => r.MonthKey == "1404/02"), output);
        foreach (var kind in new[] { "safe", "expense", "storage", "rasid", "debt", "invoice", "attend" })
        {
            Assert.Null(await history.TryPageAsync(kind));
            Assert.Empty((await history.TryPageAsync(kind, opening: false))!.Rows);
        }
    }

    [Fact]
    public async Task History_day_commands_reset_the_anchor_and_limit_across_sparse_months()
    {
        var (history, factory) = Host();
        using (var db = factory.Create())
        {
            // Three per day puts both page boundaries inside a tied date.
            for (int i = 0; i < 579; i++)
            {
                var month = 1 + i / 84;
                var day = 1 + (i / 3) % 28;
                db.RetailRows.Add(new RetailRow
                {
                    DateKey = 14050000 + 100 * month + day,
                    DateShamsi = $"1405/{month:00}/{day:00}",
                    Name = $"sample {i}", Liters = 2.125m, PricePerLiter = 77.25m,
                });
            }
            await db.SaveChangesAsync();
        }
        var all = await history.FeedAsync("chakana");
        Assert.Equal(579, all.Count);
        var first = (await history.TryPageAsync("chakana", opening: false))!;
        var next = (await history.TryPageAsync("chakana", anchor: first.Last, opening: false))!;
        var last = (await history.TryPageAsync("chakana", anchor: next.Last, opening: false))!;
        Assert.Equal(all, first.Rows.Concat(next.Rows).Concat(last.Rows));
        Assert.False(last.Next);
        var back = (await history.TryPageAsync("chakana", anchor: last.First, reverse: true, opening: false))!;
        Assert.Equal(next.Rows, back.Rows);
        var output = new List<HistoryRow>();
        history.ForEachHistoryPage("chakana", 14050200, 14050599, output.AddRange);
        Assert.Equal(all.Where(r => r.DateKey is >= 14050200 and <= 14050599), output);
    }

    [Fact]
    public async Task Shift_pages_keep_both_shifts_and_skip_empty_reports_without_losing_print_rows()
    {
        var (history, factory) = Host();
        using (var db = factory.Create())
        {
            for (int i = 0; i < 275; i++)
                db.Reports.Add(new ParchaReport
                {
                    DateKey = 14040202, DateShamsi = "1404/02/02", ReportNum = i,
                    DayShift = i == 1 ? null : new ShiftData { Money = i + 0.25m },
                    NightShift = i < 2 ? null : new ShiftData { Money = i + 0.75m }
                });
            await db.SaveChangesAsync();
        }
        var all = await history.FeedAsync("shift");
        Assert.Equal(547, all.Count);
        var first = (await history.TryPageAsync("shift", opening: false))!;
        Assert.Equal(511, first.Rows.Count);
        var second = (await history.TryPageAsync("shift", anchor: first.Last, opening: false))!;
        static void Check(List<HistoryRow> expected, List<HistoryRow> actual)
        {
            Assert.Equal(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                // HistoryRow is a record, but Cells is an independently allocated array.
                Assert.Equal(expected[i] with { Cells = null }, actual[i] with { Cells = null });
                Assert.Equal(expected[i].Cells!.ToArray(), actual[i].Cells!.ToArray());
            }
        }
        Check(first.Rows, (await history.TryPageAsync("shift", anchor: second.First, reverse: true, opening: false))!.Rows);
        Check(all, first.Rows.Concat(second.Rows).ToList());
        var output = new List<HistoryRow>();
        history.ForEachHistoryPage("shift", 14040201, 14040231, output.AddRange);
        Check(all, output);
    }

    [Theory]
    [InlineData("sarrafi")]
    [InlineData("amanat")]
    [InlineData("company")]
    public async Task More_history_pages_match_feed_including_ties_reversal_hidden_accounts_and_print(string kind)
    {
        var (h, factory) = Host();
        using (var db = factory.Create())
        {
            var companies = new[] { new TilCompany { Name = "A" }, new TilCompany { Name = "B" },
                new TilCompany { Name = "hidden", DeletedAt = DateTime.UtcNow } };
            var accounts = new[] { new AmanatAccount { Name = "C" }, new AmanatAccount { Name = "D" },
                new AmanatAccount { Name = "hidden", DeletedAt = DateTime.UtcNow } };
            db.TilCompanies.AddRange(companies);
            db.AmanatAccounts.AddRange(accounts);
            await db.SaveChangesAsync();
            for (int i = 0; i < 410; i++)
            {
                int date = i < 400 ? 14040301 : 14040228;
                var owner = i % 17 == 0 ? 2 : i % 2;
                DateTime? deleted = i % 29 == 0 ? DateTime.UtcNow : null;
                if (kind == "company")
                    db.CompanyRows.Add(new CompanyRow { CompanyId = companies[owner].Id, DateKey = date,
                        Name = $"{i}", DeletedAt = deleted, Kg = i % 5 == 0 ? 0.0000000000000000000000000001m : i,
                        Usd = 1.03m, Poul = i % 3 == 0 ? 3.4m : 0m, Ton = i % 11 == 0 ? 1.5m : 0m });
                if (kind == "amanat")
                    db.AmanatRows.Add(new AmanatRow { AccountId = accounts[owner].Id, DateKey = date,
                        Name = $"{i}", DeletedAt = deleted, SortIndex = (410 - i) / 5,
                        Liters = i % 5 == 0 ? -2m : i + 0.023m });
                if (kind == "sarrafi")
                    db.ExchangeRows.Add(new ExchangeRow { Description = $"{i}", DateKey = date, DeletedAt = deleted,
                        Amount = i % 5 == 0 ? 0m : i, Rate = i % 7 == 0 ? 0m : 3.15m, Bardagi = i % 3 });
            }
            await db.SaveChangesAsync();
        }
        var all = await h.FeedAsync(kind);
        Assert.True(all.Count > 256);
        var first = (await h.TryPageAsync(kind, opening: false))!;
        Assert.True(first.Next);
        var next = (await h.TryPageAsync(kind, anchor: first.Last, opening: false))!;
        Assert.False(next.Next);
        static void Match(IEnumerable<HistoryRow> expected, IEnumerable<HistoryRow> actual) =>
            Assert.Equal(expected.Select(x => System.Text.Json.JsonSerializer.Serialize(x)),
                         actual.Select(x => System.Text.Json.JsonSerializer.Serialize(x)));
        Match(all, first.Rows.Concat(next.Rows));
        Match(first.Rows, (await h.TryPageAsync(kind, anchor: next.First, reverse: true, opening: false))!.Rows);
        var lines = new List<HistoryRow>();
        h.ForEachHistoryPage(kind, 14040301, 14040331, lines.AddRange);
        Match(all.Where(x => x.DateKey == 14040301), lines);
    }

    [Fact]
    public async Task Waraq_streamed_cards_and_history_preserve_all_day_night_figures()
    {
        var (h, factory) = Host();
        var user = new UserSession();
        user.SignIn(UserRole.Admin, "آزمون");
        var perm = new PermissionService(user);
        var data = new WaraqDataService(factory, perm, new TrashService(factory, perm, user));
        var calc = new WaraqService();
        using (var db = factory.Create())
        {
            for (int day = 1; day <= 15; day++)
            {
                var entry = new WaraqEntry { DateKey = 14040200 + day, DateShamsi = $"1404/02/{day:00}",
                    DeletedAt = day == 6 ? DateTime.UtcNow : null };
                db.WaraqEntries.Add(entry);
                foreach (var kind in new[] { ShiftKind.Night, ShiftKind.Day })
                {
                    var s = new WaraqShift { Kind = kind, WorkerName = $"worker{day}", FabricDebt = day + .01m,
                        PricePerLiter = 30m, PricePerLiterDiesel = 35m,
                        DeletedAt = day == 3 && kind == ShiftKind.Night ? DateTime.UtcNow : null };
                    entry.Shifts.Add(s);
                    if (day == 5) continue;
                    if (day != 7)
                    {
                        s.Pumps.Add(new WaraqPump { PricePerLiter = 31m, Debt = .11m, Start = 10, End = 31, TestLiters = .5m });
                        s.Pumps.Add(new WaraqPump { PricePerLiter = 36m, Fuel = FuelType.Diesel, End = day + .5m });
                        s.Pumps.Add(new WaraqPump { End = 1000, PricePerLiter = 80, DeletedAt = DateTime.UtcNow });
                    }
                    for (int i = 0; i < (day == 15 ? 1100 : 12); i++)
                        s.Transactions.Add(new WaraqTransaction
                        {
                            Name = i % 4 == 0 ? "   " : $"n{i}", Fuel = i % 2 == 0 ? FuelType.Diesel : FuelType.Petrol,
                            AmountAuto = i % 3 == 0 ? null : i % 3 == 1,
                            Type = i % 5 == 0 ? WaraqTxnType.Expense : WaraqTxnType.Debt,
                            Liters = 2m, Amount = i % 6 == 0 ? 70m : 3.125m,
                            DeletedAt = i % 7 == 0 ? DateTime.UtcNow : null
                        });
                }
            }
            await db.SaveChangesAsync();
        }
        var full = await data.ListAsync("1404/02");
        var cards = data.ReadCards("1404/02", calc, default);
        Assert.Equal(full.Select(w => w.Id), cards.Select(c => c.Header.Id));
        foreach (var (sheet, card) in full.Zip(cards))
        {
            Assert.All(card.Header.Shifts, s => Assert.Empty(s.Transactions));
            Assert.Equal(calc.ShiftTotals(sheet.Shifts.FirstOrDefault(s => s.Kind == ShiftKind.Day)!), card.Day);
            Assert.Equal(calc.ShiftTotals(sheet.Shifts.FirstOrDefault(s => s.Kind == ShiftKind.Night)!), card.Night);
        }
        Assert.Empty(data.ReadCards("1404/01", calc, default));
        var page = await h.TryPageAsync("waraq");
        Assert.NotNull(page);
        Assert.True(page!.Next);
        var lines = new List<HistoryRow>();
        h.ForEachHistoryPage("waraq", 14040201, 14040231, lines.AddRange);
        var feed = await h.FeedAsync("waraq");
        Assert.Equal(25, feed.Count);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(feed), System.Text.Json.JsonSerializer.Serialize(lines));
    }

    [Fact]
    public async Task Amanat_directory_stream_matches_full_account_and_search_and_observes_cancellation()
    {
        var (_, factory) = Host();
        var user = new UserSession();
        user.SignIn(UserRole.Admin, "آزمون");
        var perm = new PermissionService(user);
        var data = new AmanatDataService(factory, perm, new TrashService(factory, perm, user),
            new SettingsService(factory, perm));
        Assert.Null(await data.DirectoryAsync());
        var a = await data.AddAsync(FuelType.Diesel);
        using (var db = factory.Create())
        {
            db.AmanatRows.AddRange(
                new AmanatRow { AccountId = a.Id, Name = "علي", ToAccount = "کابل", SortIndex = 1, Liters = 54.0025m },
                new AmanatRow { AccountId = a.Id, Name = "عمر", ToAccount = "بامیان", SortIndex = 2, Liters = 0.0001m },
                new AmanatRow { AccountId = a.Id, Name = "حذف", SortIndex = 3, Liters = 20000, DeletedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            // This fixture tests the switch to directory mode, without inserting
            // thousands of unrelated customers into the change tracker.
            await db.Database.ExecuteSqlRawAsync("""
                WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<20001)
                INSERT INTO AmanatRows(AccountId, SortIndex, DateKey, State, CreatedAt, UpdatedAt, SyncUid, Liters)
                SELECT (SELECT min(Id) FROM AmanatAccounts), i+5, 14050101, 1, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP,
                    'test-amanat-'||i,'0.001' FROM n
                """);
        }
        var header = Assert.Single((await data.DirectoryAsync())!);
        Assert.Empty(header.Rows);
        var full = Assert.Single(await data.ListAsync(FuelType.Diesel));
        var calc = new AmanatService();
        Assert.Equal(calc.AccountCalc(full, data.Settings(), _ => 5),
            data.ReadTotals(header, calc, data.Settings(), _ => 5, default));
        foreach (var term in new[] { "علی", "كابل عمر", "بامیان", "حذف", "نیست" })
            Assert.Equal(AmanatService.Matches(full, "all", term), data.MatchesDirectory(header, term, default));
        Assert.Equal(full.Rows.Count, (await data.FullAccountAsync(header.Id))!.Rows.Count);
        Assert.Throws<OperationCanceledException>(() =>
            data.ReadTotals(header, calc, data.Settings(), _ => 5, new CancellationToken(true)));
    }

    private (HistoryService H, PumpDbFactory Db) Host()
    {
        var dbf = new PumpDbFactory(_file);
        dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Admin, "آزمون");
        var perm = new PermissionService(session);
        var settings = new SettingsService(dbf, perm);
        var trash = new TrashService(dbf, perm, session);
        var amanatData = new AmanatDataService(dbf, perm, trash, settings);
        return (new HistoryService(dbf, perm, new ExchangeService(), new RetailService(),
                                   new CompanyService(), new AmanatService(), amanatData), dbf);
    }

    /// <summary>سیزده کارت، به همان ترتیبِ ‎HC_KINDS‎.</summary>
    [Fact]
    public void TheThirteenSectionsAreTheSameOnesTheWebVersionHad()
    {
        var keys = HistoryService.Kinds.Select(k => k.Key).ToArray();
        Assert.Equal(new[]
        {
            "safe", "amanat", "sarrafi", "storage", "debt", "rasid", "chakana",
            "company", "expense", "waraq", "invoice", "shift", "attend",
        }, keys);
    }

    /// <summary>«بردگی» پولِ آمده است (سبز) و «ماندگی» پولِ رفته (نارنجی).</summary>
    [Fact]
    public async Task SafeRowsCarryTheirDirection()
    {
        var (h, dbf) = Host();
        await using (var db = dbf.Create())
        {
            db.SafeEntries.Add(new SafeEntry
            {
                DateShamsi = "1405/06/12", DateKey = 14050612, Kind = SafeEntryKind.Bardagi,
                Title = "فروشِ روز", Amount = 12000m,
            });
            db.SafeEntries.Add(new SafeEntry
            {
                DateShamsi = "1405/06/13", DateKey = 14050613, Kind = SafeEntryKind.Mandagi,
                Title = "پرداخت", Amount = 5000m,
            });
            await db.SaveChangesAsync();
        }

        var rows = await h.FeedAsync("safe");
        Assert.Equal(2, rows.Count);

        // از تازه به کهنه
        Assert.Equal("پرداخت", rows[0].Title);
        Assert.Equal("out", rows[0].Tone);
        Assert.Equal("فروشِ روز", rows[1].Title);
        Assert.Equal("in", rows[1].Tone);
        Assert.Equal(12000m, rows[1].Amount);
    }

    /// <summary>
    /// ردیفِ قرض‌دار باید بردگیِ درست و نامِ درستِ حساب را داشته باشد — و
    /// «واحد تیل» با «واحد پول» قاطی نشود.
    /// </summary>
    [Fact]
    public async Task DebtRowsShowTheAccountAndTheRightBardagi()
    {
        var (h, dbf) = Host();
        await using (var db = dbf.Create())
        {
            var p = new Debtor { Name = "کریم جان", LegacyId = "p1" };
            p.MainAccount.FuelRows.Add(new DebtRow
            {
                DateShamsi = "1405/06/12", DateKey = 14050612,
                Name = "بردگی", Liters = 40m, PricePerLiter = 80m,
            });
            p.SubAccounts.Add(new DebtAccount
            {
                Name = "موتر دوم", LegacySubId = "s1", Mode = LedgerMode.Money,
                MoneyRows =
                {
                    new DebtRow
                    {
                        DateShamsi = "1405/06/11", DateKey = 14050611,
                        Name = "قرضِ نقدی", ByMoney = true, Bardagi = 2500m,
                    },
                },
            });
            db.Debtors.Add(p);
            await db.SaveChangesAsync();
        }

        var rows = await h.FeedAsync("debt");
        Assert.Equal(2, rows.Count);

        var fuel = rows.Single(r => r.Title.Contains("بردگی"));
        Assert.Equal(3200m, fuel.Amount);                 // ۴۰ × ۸۰
        Assert.StartsWith("کریم جان", fuel.Title);
        Assert.DoesNotContain("›", fuel.Title);           // حسابِ اصلی، نه زیرحساب
        Assert.Contains("واحد تیل", fuel.Detail);

        var money = rows.Single(r => r.Title.Contains("قرضِ نقدی"));
        Assert.Equal(2500m, money.Amount);                // دستی، نه لیتر×فی
        Assert.Contains("کریم جان › موتر دوم", money.Title);
        Assert.Contains("واحد پول", money.Detail);
    }

    /// <summary>
    /// یک سطرِ صرافی می‌تواند دو ردیفِ تاریخچه بدهد — رسید و بردگی — و رسید
    /// باید همان دالری باشد که خودِ بخشِ صرافی نشان می‌دهد.
    /// </summary>
    [Fact]
    public async Task AnExchangeRowSplitsIntoReceiptAndBardagi()
    {
        var (h, dbf) = Host();
        var row = new ExchangeRow
        {
            DateShamsi = "1405/06/12", DateKey = 14050612, Description = "صرافیِ نور",
            Amount = 1000m, Rate = 50m, Bardagi = 4m, Currency = ExchangeCurrency.Toman,
        };
        await using (var db = dbf.Create()) { db.ExchangeRows.Add(row); await db.SaveChangesAsync(); }

        var rows = await h.FeedAsync("sarrafi");
        Assert.Equal(2, rows.Count);

        var expected = new ExchangeService().ToUsd(row);
        Assert.Equal(Math.Round(expected, 2), rows.Single(r => r.Tone == "in").Amount);
        Assert.Equal(4m, rows.Single(r => r.Tone == "out").Amount);
    }

    /// <summary>پارچه دو ردیف می‌دهد — روز و شب — نه یکی.</summary>
    [Fact]
    public async Task AParchaGivesOneRowPerShift()
    {
        var (h, dbf) = Host();
        await using (var db = dbf.Create())
        {
            db.Reports.Add(new ParchaReport
            {
                DateShamsi = "1405/06/12", DateKey = 14050612, ReportNum = 1,
                Fuel = FuelType.Petrol,
                DayShift = new ShiftData { Name = "احمد", Sale = 300m, Money = 24000m },
                NightShift = new ShiftData { Name = "محمود", Sale = 200m, Money = 16000m },
            });
            await db.SaveChangesAsync();
        }

        var rows = await h.FeedAsync("shift");
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.Detail.Contains("احمد") && r.Amount == 24000m);
        Assert.Contains(rows, r => r.Detail.Contains("محمود") && r.Amount == 16000m);
    }

    /// <summary>کارت‌ها شمار و تازه‌ترین تاریخِ هر بخش را درست می‌دهند.</summary>
    [Fact]
    public async Task TheCardsCountRowsAndNameTheNewestDate()
    {
        var (h, dbf) = Host();
        await using (var db = dbf.Create())
        {
            db.Expenses.Add(new Expense { DateShamsi = "1405/06/10", DateKey = 14050610, Title = "برق", Amount = 900m });
            db.Expenses.Add(new Expense { DateShamsi = "1405/06/14", DateKey = 14050614, Title = "نان", Amount = 300m });
            await db.SaveChangesAsync();
        }

        var cards = await h.CardsAsync();
        Assert.Equal(HistoryService.Kinds.Length, cards.Count);

        var exp = cards.Single(c => c.Key == "expense");
        Assert.Equal(2, exp.Count);
        Assert.Equal("1405/06/14", exp.LatestDate);

        Assert.Equal(0, cards.Single(c => c.Key == "waraq").Count);
    }

    /// <summary>
    /// کارت‌ها دیگر از ‎FeedAsync‎ ساخته نمی‌شوند (با پنج سال داده ۳٫۵ ثانیه
    /// بود)، پس باید ثابت شود که شمار و تازه‌ترین تاریخِ هر کارت با خودِ
    /// فهرست یکی است — از جمله ردیف‌های خالی که فهرست رد می‌کند و سطرِ
    /// صرافی‌ای که دو ردیف می‌دهد.
    /// </summary>
    [Fact]
    public async Task TheCardsMatchTheFeed()
    {
        var (h, dbf) = Host();
        await using (var db = dbf.Create())
        {
            db.SafeEntries.Add(new SafeEntry { DateShamsi = "1405/06/10", DateKey = 14050610, Amount = 0m, Title = " " }); // خالی ⇒ رد
            db.SafeEntries.Add(new SafeEntry { DateShamsi = "1405/06/11", DateKey = 14050611, Amount = 500m });
            db.ExchangeRows.Add(new ExchangeRow { DateShamsi = "1405/06/12", DateKey = 14050612, Amount = 700m, Rate = 70m, Bardagi = 3m }); // دو ردیف
            db.ExchangeRows.Add(new ExchangeRow { DateShamsi = "1405/06/13", DateKey = 14050613 });                                           // هیچ
            db.DebtQuickReceipts.Add(new DebtQuickReceipt { LegacyId = "q1", DateShamsi = "1405/06/14", DateKey = 14050614, Account = "" });                    // رد
            db.DebtQuickReceipts.Add(new DebtQuickReceipt { LegacyId = "q2", DateShamsi = "1405/06/15", DateKey = 14050615, Amount = 10m });
            db.RetailRows.Add(new RetailRow { DateShamsi = "1405/06/16", DateKey = 14050616, Liters = 5m, PricePerLiter = 60m });
            db.RetailRows.Add(new RetailRow { DateShamsi = "1405/06/17", DateKey = 14050617 });                                                 // رد
            db.DebtRows.Add(new DebtRow { DateShamsi = "1405/06/18", DateKey = 14050618, Liters = 4m, PricePerLiter = 60m });
            db.DebtRows.Add(new DebtRow { DateShamsi = "1405/06/19", DateKey = 14050619 });                                                    // رد
            db.Expenses.Add(new Expense { DateShamsi = "1405/06/01", DateKey = 14050601, Title = "برق", Amount = 900m });
            db.Reports.Add(new ParchaReport { DateShamsi = "1405/06/20", DateKey = 14050620, DayShift = new ShiftData { Sale = 1m } });
            await db.SaveChangesAsync();
        }

        var cards = await h.CardsAsync();
        foreach (var (key, _) in HistoryService.Kinds)
        {
            var feed = await h.FeedAsync(key);
            var card = cards.Single(c => c.Key == key);
            Assert.Equal(feed.Count, card.Count);
            Assert.Equal(feed.Count > 0 ? feed[0].DateShamsi : "", card.LatestDate);
        }
        Assert.Equal(1, cards.Single(c => c.Key == "safe").Count);
        Assert.Equal(2, cards.Single(c => c.Key == "sarrafi").Count);
        Assert.Equal(1, cards.Single(c => c.Key == "shift").Count);
    }

    /// <summary>گروهِ ماه از کلیدِ تاریخ می‌آید — خوراکِ کشویِ «سال و ماه».</summary>
    [Fact]
    public void MonthKeyComesFromTheDateKey()
    {
        var withDate = new HistoryRow("safe", "1405/06/12", 14050612, "", "", null, "", "");
        Assert.Equal("1405/06", withDate.MonthKey);

        var noDate = new HistoryRow("safe", "", 0, "", "", null, "", "");
        Assert.Equal("", noDate.MonthKey);
    }

    /// <summary>بیننده می‌تواند ببیند؛ تاریخچه فقط خواندنی است.</summary>
    [Fact]
    public async Task AViewerCanReadTheHistory()
    {
        var dbf = new PumpDbFactory(_file);
        dbf.EnsureReady();
        var session = new UserSession();
        session.SignIn(UserRole.Viewer, "بیننده");
        var perm = new PermissionService(session);
        var h = new HistoryService(dbf, perm, new ExchangeService(), new RetailService(),
                                   new CompanyService(), new AmanatService(),
                                   new AmanatDataService(dbf, perm, new TrashService(dbf, perm, session),
                                                         new SettingsService(dbf, perm)));

        Assert.Empty(await h.FeedAsync("safe"));
    }

    [Fact]
    public async Task HiddenCardIndexesFollowEditsDeletesTiesAndUnicode()
    {
        var (h, factory) = Host();
        await using var db = factory.Create();
        var empty = new RetailRow { DateKey = 3, DateShamsi = "blank", Name = "\t\u2002\u2028\u3000" };
        var first = new RetailRow { DateKey = 2, DateShamsi = "first", Name = "\u200b" };
        var next = new RetailRow { DateKey = 2, DateShamsi = "second", Rasid = -0.0000000000000000000000000001m };
        db.RetailRows.AddRange(empty, first, next);
        var debt = new DebtRow { DateKey = 2, DateShamsi = "debt", Bardagi = 30m };
        db.DebtRows.Add(debt);
        await db.SaveChangesAsync();

        async Task Check(int retailCount, string date, int debtCount)
        {
            var cards = await h.CardsAsync();
            var retail = cards.Single(x => x.Key == "chakana");
            Assert.Equal((retailCount, date), (retail.Count, retail.LatestDate));
            Assert.Equal(debtCount, cards.Single(x => x.Key == "debt").Count);
            Assert.Equal(retailCount, (await h.FeedAsync("chakana")).Count);
            Assert.Equal(debtCount, (await h.FeedAsync("debt")).Count);
        }

        await Check(2, "first", 0);
        first.DeletedAt = DateTime.UtcNow;
        debt.ByMoney = true;
        await db.SaveChangesAsync();
        await Check(1, "second", 1);
        empty.Liters = 1.25m;
        debt.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await Check(2, "blank", 0);
        empty.Liters = 0;
        next.Rasid = 0;
        await db.SaveChangesAsync();
        await Check(0, "", 0);
    }

    [Fact]
    public async Task LargeLedgerCardsPreserveMoneyPrecisionVisibilityAndDate()
    {
        var (h, factory) = Host();
        await using (var db = factory.Create())
        {
            db.RetailRows.AddRange(
                new RetailRow { Liters = 0.0000000000000000000000000001m },
                new RetailRow { Rasid = -0.000000001m },
                new RetailRow { Bardagi = 5m },
                new RetailRow { ByMoney = true, Bardagi = 3.51m },
                new RetailRow { Name = "فروش", DateKey = 14050101, DateShamsi = "1405/01/01" },
                new RetailRow { DateKey = 14050201, Name = "\t\u00a0 " },
                new RetailRow { DateKey = 14050301, Liters = 50m, DeletedAt = DateTime.UtcNow });
            db.DebtRows.AddRange(
                new DebtRow { Name = "خالی", DateKey = 14050102 },
                new DebtRow { Liters = 1m },
                new DebtRow { Rasid = 0.01m },
                new DebtRow { DateKey = 14050101, DateShamsi = "1405/01/01", ByMoney = true, Bardagi = 9m },
                new DebtRow { DateKey = 14050103, Rasid = 1m, DeletedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var cards = await h.CardsAsync();
        foreach (var (key, count) in new[] { ("chakana", 4), ("debt", 3) })
        {
            var card = cards.Single(x => x.Key == key);
            var feed = await h.FeedAsync(key);
            Assert.Equal(count, card.Count);
            Assert.Equal(feed.Count, card.Count);
            Assert.Equal("1405/01/01", card.LatestDate);
            Assert.Equal(feed[0].DateShamsi, card.LatestDate);
        }
    }
}
