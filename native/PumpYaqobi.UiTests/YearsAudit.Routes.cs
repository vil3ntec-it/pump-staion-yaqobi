using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views;
using PumpYaqobi.Application.Localization;

namespace PumpYaqobi.UiTests;

internal static partial class YearsAudit
{
    static partial void ProbeQueries(AppHost host, ref int? result) => result = QueryAudit(host);
    static partial void ProbeRoutes(MainWindow win, MainViewModel vm, string filter, ref int? result)
        => result = Routes(win, vm, filter);

    // Only run in the isolated years process, before Avalonia or any background
    // modules start. Do not use this process-wide pool limit in unit test hosts.
    private static int ReceiptPressure(AppHost host)
    {
        var section = new ParchaReceiptSectionViewModel(host);
        section.RefreshAsync().GetAwaiter().GetResult();
        var first = section.Rows.First().Entity.Id;
        section.LastPageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var last = section.Rows.First().Entity.Id;
        if (!section.IsPaged || first == last) throw new InvalidOperationException("Need two receipt pages");

        return PagePressure(toFirst =>
        {
            var command = toFirst ? section.FirstPageCommand : section.LastPageCommand;
            command.ExecuteAsync(null).GetAwaiter().GetResult();
            return section.Rows.Count == 256 && section.Rows[0].Entity.Id == (toFirst ? first : last);
        });
    }

    private static int DipPressure(AppHost host)
    {
        var section = new StorageSectionViewModel(host);
        section.EnsureLoadedAsync().GetAwaiter().GetResult();
        var first = section.Dips.First().Entity.Id;
        section.OlderDipsCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var second = section.Dips.First().Entity.Id;
        if (!section.NewerDipsVisible || first == second) throw new InvalidOperationException("Need two dip pages");
        return PagePressure(toFirst =>
        {
            var command = toFirst ? section.NewerDipsCommand : section.OlderDipsCommand;
            command.ExecuteAsync(null).GetAwaiter().GetResult();
            return section.Dips.Count > 0 && section.Dips[0].Entity.Id == (toFirst ? first : second);
        });
    }

    private static int PagePressure(Func<bool, bool> navigate)
    {
        const int workers = 4;
        ThreadPool.GetMaxThreads(out var max, out var maxIo);
        ThreadPool.GetMinThreads(out var min, out var minIo);
        int failures = 0;
        try
        {
            if (!ThreadPool.SetMinThreads(workers, minIo) || !ThreadPool.SetMaxThreads(workers, maxIo))
                throw new NotSupportedException("Could not bound the worker pool");
            for (int pass = 1; pass <= 6; pass++)
            {
                using var ready = new CountdownEvent(workers);
                using var done = new CountdownEvent(workers);
                using var release = new ManualResetEventSlim();
                for (int i = 0; i < workers; i++)
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        ready.Signal();
                        release.Wait(10_000);
                        done.Signal();
                    });
                try
                {
                    if (!ready.Wait(5000)) throw new TimeoutException("Workers were not occupied");
                    var timer = new Thread(() => { Thread.Sleep(1500); release.Set(); }) { IsBackground = true };
                    timer.Start();
                    try
                    {
                        var toFirst = pass % 2 == 1;
                        var watch = Stopwatch.StartNew();
                        var ok = navigate(toFirst);
                        var ms = watch.Elapsed.TotalMilliseconds;
                        Console.WriteLine(FormattableString.Invariant($"PRESSURE pass={pass} workers={workers} ms={ms:F2} verified={ok}"));
                        if (!ok || ms > 300) failures++;
                    }
                    finally { timer.Join(); }
                }
                finally
                {
                    release.Set();
                    done.Wait();
                }
            }
        }
        finally
        {
            ThreadPool.SetMaxThreads(max, maxIo);
            ThreadPool.SetMinThreads(min, minIo);
        }
        return failures == 0 ? 0 : 1;
    }

    // Isolated fixture only. Open the month containing the generated rows, not just today's small month.
    private static void AuditLedger(Window win, SectionViewModel section, string path,
        Func<string, Func<Task>, Func<bool>, Func<int>?, bool> visit)
    {
        var table = Environment.GetEnvironmentVariable("PUMP_DENSE_TABLE");
        switch (section)
        {
            case ExpenseSectionViewModel e when table == "Expenses": Check(e, r => r.Entity); break;
            case SafeSectionViewModel s when table == "SafeEntries": Check(s, r => r.Entity); break;
            case ExchangeSectionViewModel x when table == "ExchangeRows": Check(x, r => r.Entity); break;
            case RetailSectionViewModel r when table == "RetailRows": Check(r, x => x.Entity); break;
        }

        void Check<TRow, T>(LedgerSectionViewModel<TRow,T> vm, Func<TRow,T> value)
            where TRow : RowViewModel
            where T : PumpYaqobi.Domain.Entities.EntityBase, PumpYaqobi.Domain.Entities.ILedgerRow, new()
        {
            using var db = AppHost.Current.Db.Create();
            var last = db.Set<T>().AsNoTracking().First(x => x.SyncUid == "q-0000000001");
            var month = last.MonthKey ?? "";
            if (month.Length != 7) throw new InvalidOperationException("Missing month for " + path);
            var selectedYear = month[..4];
            Console.WriteLine($"FIXTURE {path} fixture_id={last.Id} test_month={month}");
            Task Select(string year, string selection)
            {
                var picker = vm.Picker;
                picker.Year = picker.Years.First(y => y.Key == year);
                picker.Selected = picker.Months.First(m => m.Key == selection);
                var timer = Stopwatch.StartNew();
                while (vm.ReadingPage && timer.ElapsedMilliseconds < 60000) { Pump(win); Thread.Sleep(1); }
                return Task.CompletedTask;
            }
            bool Ready() => !vm.ReadingPage && vm.Rows.Count > 0 &&
                win.GetVisualDescendants().OfType<DataGrid>().Any(g => g.IsEffectivelyVisible && g.ItemsSource == vm.Rows);
            if (!visit(path + "/month", () => Select(selectedYear, month),
                () => Ready() && vm.Month == month && vm.Rows.All(r => value(r).MonthKey == month),
                () => vm.Rows.Count)) return;
            if (!vm.IsPaged) throw new InvalidOperationException("Expected dense page for " + path);
            if (vm.IsPaged)
            {
                foreach (var (key, command) in new[] { ("next", vm.NextPageCommand),
                    ("previous", vm.PreviousPageCommand), ("last", vm.LastPageCommand), ("first", vm.FirstPageCommand) })
                {
                    var old = value(vm.Rows[0]).Id;
                    visit(path + "/" + key, () => command.ExecuteAsync(null),
                        () => Ready() && value(vm.Rows[0]).Id != old &&
                            vm.Rows.All(r => value(r).MonthKey == month), () => vm.Rows.Count);
                    Console.WriteLine($"CURSOR {path}/{key} from={old} to={value(vm.Rows[0]).Id} totalsReady={vm.TotalsReady}");
                }
            }
            if (section is ExpenseSectionViewModel ex)
                EditExpense(ex);
            visit(path + "/year", () => Select(selectedYear, selectedYear + YearMonthPicker.AllMark),
                () => Ready() && vm.Month == selectedYear + YearMonthPicker.AllMark &&
                    vm.Rows.All(r => value(r).MonthKey?.StartsWith(selectedYear + "/") == true),
                () => vm.Rows.Count);
            visit(path + "/all", () => Select("", ""), () => Ready() && vm.Month == "", () => vm.Rows.Count);
            Console.WriteLine($"TOTALS {path} complete={vm.TotalsReady}");
        }

        void EditExpense(ExpenseSectionViewModel ex)
        {
            var grid = win.GetVisualDescendants().OfType<DataGrid>().First(g => g.IsEffectivelyVisible && g.ItemsSource == ex.Rows);
            var row = ex.Rows.First(r => r.Entity.SyncUid?.StartsWith("q-") == true);
            var id = row.Entity.Id;
            var original = row.Entity.DateShamsi!;
            var nextDate = original[..8] + (original.EndsWith("11") ? "12" : "11");
            foreach (var (header,input) in new[] { ("عنوان","آزمون"), ("مبلغ","117.35"), ("یادداشت","ثبت"), ("تاریخ",nextDate) })
            {
                visit(path + "/write/" + header, () =>
                {
                    var col = grid.Columns.First(c => c.Header?.ToString() == header);
                    grid.Focus();
                    grid.SelectedItem = row;
                    grid.CurrentColumn = col;
                    grid.ScrollIntoView(row, col);
                    Settle(win);
                    grid.BeginEdit();
                    Settle(win);
                    var editor = grid.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.DataContext == row);
                    editor.Focus();
                    editor.SelectAll();
                    var worst = 0d;
                    foreach (var c in input)
                    {
                        var sw = Stopwatch.StartNew();
                        win.KeyTextInput(c.ToString());
                        Settle(win);
                        var delay = sw.Elapsed.TotalMilliseconds;
                        worst = Math.Max(worst, delay);
                        Console.WriteLine(FormattableString.Invariant($"TYPING index={col.DisplayIndex} elapsed={delay:F2}"));
                    }
                    var clock = Stopwatch.StartNew();
                    grid.CommitEdit(DataGridEditingUnit.Cell, true);
                    grid.CommitEdit(DataGridEditingUnit.Row, true);
                    Settle(win);
                    Wait(win, row.FlushAsync(), 15000);
                    var save = clock.Elapsed.TotalMilliseconds;
                    using var verify = AppHost.Current.Db.Create();
                    var saved = verify.Expenses.AsNoTracking().Single(e => e.Id == id);
                    var match = !row.IsDirty && (header switch
                    {
                        "عنوان" => saved.Title == input,
                        "یادداشت" => saved.Note == input,
                        "مبلغ" => saved.Amount == 117.35m,
                        "تاریخ" => Shamsi.Key(saved.DateShamsi) == Shamsi.Key(input) && saved.DateKey == Shamsi.Key(input),
                        _ => false
                    });
                    Console.WriteLine(FormattableString.Invariant($"PERSIST row={id} field={header} verified={match} max_key_ms={worst:F2} commit_ms={save:F2}"));
                    if (!match) throw new InvalidOperationException("Reload mismatch: " + header);
                    return Task.CompletedTask;
                }, () => !row.IsDirty, () => ex.Rows.Count);
            }
        }
    }

    private static int QueryAudit(AppHost host)
    {
        if (Environment.GetEnvironmentVariable("PUMP_DIP_PRESSURE") == "1")
            return DipPressure(host);
        if (Environment.GetEnvironmentVariable("PUMP_RECEIPT_PRESSURE") == "1")
            return ReceiptPressure(host);
        var failures = 0;
        void Sample(string key, Func<int> query)
        {
            for (int i = 1; i <= 5; i++)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    int count = query();
                    var time = timer.Elapsed.TotalMilliseconds;
                    Console.WriteLine(FormattableString.Invariant($"QUERY {key} pass={i} ms={time:F2} rows={count}"));
                    if (time > 300 || count <= 0) failures++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"QUERY-ERROR {key} {ex}");
                    failures++;
                    break;
                }
            }
        }
        Sample("rasid", () => host.ParchaReceipts.ReadPage().Items.Count);
        Sample("debt/person/archive", () => host.Debtors.ReadArchives(1).Items.Count);
        foreach (var status in new PumpYaqobi.Domain.Entities.InvoiceStatus?[] { null,
            PumpYaqobi.Domain.Entities.InvoiceStatus.Pending, PumpYaqobi.Domain.Entities.InvoiceStatus.Approved })
            Sample("invoices/" + (status?.ToString() ?? "all"), () => host.Invoices.ReadWindow(status, null, null, false, default).Rows.Count);
        Sample("debtrasid/chakana", () => host.RetailLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        Sample("expenses", () => host.ExpenseLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        Sample("sarrafi", () => host.ExchangeLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        Sample("safe", () => host.SafeLedger.ReadPageAsync(null).GetAwaiter().GetResult().Items.Count);
        foreach (var kind in new[] { "chakana", "debt", "rasid", "invoice", "storage", "expense", "attend", "safe" })
        {
            Sample("history/" + kind, () => host.History.TryPageAsync(kind, opening: false).GetAwaiter().GetResult()!.Rows.Count);
            var init = host.History.TryPageAsync(kind).GetAwaiter().GetResult();
            if (init is not { Months.Length: > 0 }) continue;
            int month = int.Parse(init.Months[^1].Replace("/", ""));
            int year = month / 100;
            Sample("history/" + kind + "/old-month", () => host.History.TryPageAsync(kind, month*100, month*100+99,
                opening: false).GetAwaiter().GetResult()!.Rows.Count);
            Sample("history/" + kind + "/old-year", () => host.History.TryPageAsync(kind, year*10000, year*10000+9999,
                opening: false).GetAwaiter().GetResult()!.Rows.Count);
        }
        Console.WriteLine($"QUERY-END overBudgetOrMissing={failures}");
        return failures == 0 ? 0 : 1;
    }

    // Measure awaited navigation through final layout. Scroll is a separate operation.
    private static int Routes(MainWindow win, MainViewModel vm, string filter)
    {
        var dense = Environment.GetEnvironmentVariable("PUMP_DENSE_FIXTURE") == "1";
        var wanted = filter.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool Include(string id) => wanted.Contains("*") || wanted.Any(k => k == id || id.StartsWith(k + "/") || k.StartsWith(id + "/"));
        var failures = 0;
        var attempts = 0;
        var passes = int.TryParse(Environment.GetEnvironmentVariable("PUMP_ROUTE_PASSES"), out var n)
            ? Math.Clamp(n, 1, 10) : 1;
        for (int pass = 1; pass <= passes; pass++)
        {
            bool Visit(string name, Func<Task> open, Func<bool> loaded, Func<int>? count = null)
            {
                attempts++;
                Console.WriteLine($"START {name} pass={pass}");
                var clock = Stopwatch.StartNew();
                try
                {
                    var task = open();
                    var dispatch = clock.Elapsed.TotalMilliseconds;
                    Wait(win, task, 120000);
                    task.GetAwaiter().GetResult();
                    var ready = clock.Elapsed.TotalMilliseconds;
                    Settle(win);
                    var total = clock.Elapsed.TotalMilliseconds;
                    var shown = loaded() && win.IsMeasureValid && win.IsArrangeValid;
                    if (!shown || total > 300) failures++;
                    using var proc = Process.GetCurrentProcess();
                    Console.WriteLine(FormattableString.Invariant($"ROUTE {name} pass={pass} mounted={shown} dispatch={dispatch:F2} ready={ready:F2} settled={total:F2} rows={count?.Invoke() ?? -1} workingMiB={proc.WorkingSet64 / 1048576}"));
                    InventoryPage(win, name, shown);
                    if (shown && Environment.GetEnvironmentVariable("PUMP_ROUTE_SCROLL") == "1")
                        MeasurePage(win, name);
                    return shown;
                }
                catch (Exception ex)
                {
                    failures++;
                    Console.WriteLine($"ROUTE-ERROR {name} pass={pass} {ex}");
                    return false;
                }
            }
            foreach (var sec in vm.Sections.ToArray())
            {
                if (!Include(sec.Id)) continue;
                bool Active() => ReferenceEquals(vm.Current, sec) && sec.IsLoaded;
                if (!Visit(sec.Id, () => vm.GoAsync(sec), Active,
                    sec is ParchaReceiptSectionViewModel q ? () => q.Rows.Count : null)) continue;
                foreach (var sub in sec.SubSections.ToArray())
                {
                    string path = sec.Id + "/" + sub.Id;
                    if (!Include(path)) continue;
                    Visit(path, () => { sec.ShowSub(sub); return vm.LastSubOpen ?? Task.CompletedTask; },
                        () => Active() && ReferenceEquals(sec.OpenSub, sub) && sub.IsLoaded);
                    if (dense)
                        AuditLedger(win, sub, path, Visit);
                    if (dense && sub is RateHistorySectionViewModel rates && rates.HasOlder && rates.Rows.Count > 0)
                    {
                        var head = rates.Rows[0].Entity.Id;
                        Visit(path + "/older", () => rates.OlderCommand.ExecuteAsync(null),
                            () => rates.Rows.Count > 0 && rates.Rows[0].Entity.Id < head && rates.HasNewer, () => rates.Rows.Count);
                        var older = rates.Rows[0].Entity.Id;
                        Visit(path + "/newer", () => rates.NewerCommand.ExecuteAsync(null),
                            () => rates.Rows.Count > 0 && rates.Rows[0].Entity.Id == head && !rates.HasNewer, () => rates.Rows.Count);
                        Console.WriteLine($"RATE head={head} older={older} back={rates.Rows[0].Entity.Id}");
                    }
                    if (dense && sub is TankerSectionViewModel tank && tank.NextVisible && tank.Rows.Count > 0)
                    {
                        var first = tank.Rows[0].Entity.Id;
                        Visit(path + "/older", () => tank.OlderCommand.ExecuteAsync(null),
                            () => tank.Rows.Count > 0 && tank.Rows[0].Entity.Id != first && tank.PreviousVisible, () => tank.Rows.Count);
                        Visit(path + "/newer", () => tank.NewerCommand.ExecuteAsync(null),
                            () => tank.Rows.Count > 0 && tank.Rows[0].Entity.Id == first && !tank.PreviousVisible, () => tank.Rows.Count);
                        Console.WriteLine($"TANKER head={first} back={tank.Rows[0].Entity.Id} totalCells={tank.TotalCells.Count}");
                    }
                    sec.CloseSub();
                    Settle(win);
                }
                if (dense) AuditLedger(win, sec, sec.Id, Visit);
                if (sec is ParchaSectionViewModel pa && dense && Environment.GetEnvironmentVariable("PUMP_DENSE_TABLE") == "Reports")
                {
                    bool Mounted() => win.GetVisualDescendants().OfType<Avalonia.Controls.StackPanel>()
                        .Any(panel => panel.Name == "ReportsPanel" && panel.DataContext == pa);
                    if (Mounted()) throw new InvalidOperationException("Reports built before navigation");
                    Visit("shifts/reports", () => { pa.ReportsOpen = true; return pa.LogTask; },
                        () => Mounted() && pa.ShowReportList && pa.Reports.Count > 0, () => pa.Reports.Count);
                    if (pa.HasOlderReports && pa.Reports.Count > 0)
                    {
                        var first = pa.Reports.Select(x => x.Entity.Id).ToArray();
                        Visit("shifts/reports/older", () => pa.OlderReportsCommand.ExecuteAsync(null),
                            () => pa.HasNewerReports && pa.Reports.Count > 0 &&
                                  !pa.Reports.Any(x => first.Contains(x.Entity.Id)), () => pa.Reports.Count);
                        var olderIds = pa.Reports.Select(x => x.Entity.Id).ToArray();
                        Visit("shifts/reports/newer", () => pa.NewerReportsCommand.ExecuteAsync(null),
                            () => !pa.HasNewerReports && pa.Reports.Select(x => x.Entity.Id).SequenceEqual(first),
                            () => pa.Reports.Count);
                        Console.WriteLine($"REPORT head={string.Join(',', first)} older={string.Join(',', olderIds)} back={string.Join(',', pa.Reports.Select(x => x.Entity.Id))}");
                    }
                    pa.ReportsOpen = false;
                    Settle(win);
                    if (Mounted()) throw new InvalidOperationException("Reports retained after closing");
                }
                if (sec is AttendanceSectionViewModel att && dense && Environment.GetEnvironmentVariable("PUMP_DENSE_TABLE") == "Attendance")
                {
                    Console.WriteLine($"ATT month={att.Month} rows={att.Rows.Count} months={att.Months.Count} next={att.NextVisible}");
                    Visit("attendance/dense-month", () => { att.Month = "1401/01"; return att.MonthLoad; },
                        () => att.Rows.Count > 0 && att.NextVisible && att.Rows[0].Entity.DateKey == 14010101, () => att.Rows.Count);
                    if (att.Rows.Count > 0 && att.NextVisible)
                    {
                        var head = att.Rows[0].Entity.Id;
                        Visit("attendance/next", () => att.NextCommand.ExecuteAsync(null),
                            () => att.PreviousVisible && att.Rows[0].Entity.Id > head, () => att.Rows.Count);
                        var second = att.Rows[0].Entity.Id;
                        Visit("attendance/previous", () => att.PreviousCommand.ExecuteAsync(null),
                            () => !att.PreviousVisible && att.Rows[0].Entity.Id == head, () => att.Rows.Count);
                        Console.WriteLine($"ATT head={head} second={second} back={att.Rows[0].Entity.Id} totalCells={att.TotalCells.Count}");
                    }
                    Visit("attendance/current", () => { att.Month = PumpYaqobi.Application.Localization.Shamsi.ThisMonth(); return att.MonthLoad; },
                        () => att.Rows.Count == 0 || att.Rows[0].Entity.DateKey != 14010101, () => att.Rows.Count);
                }
                if (sec is StorageSectionViewModel storage && dense && Environment.GetEnvironmentVariable("PUMP_DENSE_TABLE") == "TankDips")
                {
                    Console.WriteLine($"DIP fuel={storage.Fuel} book={storage.Current} rows={storage.Dips.Count} older={storage.OlderDipsVisible}");
                    Visit("storage/dip", () => { storage.OpenDipCommand.Execute(null); return Task.CompletedTask; },
                        () => storage.IsDipOpen && storage.Dips.Count > 0, () => storage.Dips.Count);
                    if (storage.OlderDipsVisible && storage.Dips.Count != 0)
                    {
                        var head = storage.Dips[0].Entity.Id;
                        var current = storage.Current;
                        Visit("storage/dip/older", () => storage.OlderDipsCommand.ExecuteAsync(null),
                            () => storage.NewerDipsVisible && storage.Dips[0].Entity.Id != head && current == storage.Current,
                            () => storage.Dips.Count);
                        var tail = storage.Dips[0].Entity.Id;
                        Visit("storage/dip/newer", () => storage.NewerDipsCommand.ExecuteAsync(null),
                            () => !storage.NewerDipsVisible && storage.Dips[0].Entity.Id == head && current == storage.Current,
                            () => storage.Dips.Count);
                        Console.WriteLine($"DIP head={head} older={tail} back={storage.Dips[0].Entity.Id} book={storage.Current} totalCells={storage.DipTotalCells.Count}");
                        // The newest pages can contain only the five-year seed.
                        // Check a full page of injected rows, then retrace every anchor.
                        var anchors = new Stack<long[]>();
                        bool DensePage() => storage.Dips.Count > 0 &&
                            storage.Dips.All(r => r.Entity.SyncUid?.StartsWith("q-", StringComparison.Ordinal) == true);
                        while (!DensePage() && anchors.Count < 24 && storage.OlderDipsVisible)
                        {
                            var old = storage.Dips.Select(r => r.Entity.Id).ToArray();
                            anchors.Push(old);
                            if (!Visit("storage/dip/seek-" + anchors.Count, () => storage.OlderDipsCommand.ExecuteAsync(null),
                                () => storage.Dips.Count > 0 && !storage.Dips.Any(r => old.Contains(r.Entity.Id)) &&
                                    current == storage.Current, () => storage.Dips.Count)) break;
                        }
                        Console.WriteLine($"DIP-DENSE depth={anchors.Count} verified={DensePage()} id={storage.Dips.FirstOrDefault()?.Entity.Id}");
                        if (!DensePage()) failures++;
                        while (anchors.Count != 0 && storage.NewerDipsVisible)
                        {
                            var old = anchors.Pop();
                            if (!Visit("storage/dip/return-" + anchors.Count, () => storage.NewerDipsCommand.ExecuteAsync(null),
                                () => old.SequenceEqual(storage.Dips.Select(r => r.Entity.Id)) && current == storage.Current,
                                () => storage.Dips.Count)) break;
                        }
                        if (anchors.Count != 0 || storage.Dips.FirstOrDefault()?.Entity.Id != head) failures++;
                    }
                    storage.CloseDipCommand.Execute(null);
                    Settle(win);
                }
                if (dense && sec is CompanySectionViewModel companyList)
                    Console.WriteLine($"COMPANY cards={companyList.Cards.Count} pending={companyList.Cards.Count(x => x.IsPending)} head={companyList.Cards.FirstOrDefault()?.Entity.Id}");
                if (sec is InvoiceSectionViewModel invoices)
                {
                    foreach (var pane in new[] { "pending", "approved", "all" })
                    {
                        var key = "invoices/" + pane;
                        if (!Include(key)) continue;
                        Visit(key, () =>
                        {
                            invoices.OpenListCommand.Execute(pane);
                            return invoices.Pager.Current;
                        }, () => Active() && invoices.Pane.ToString().Equals(pane, StringComparison.OrdinalIgnoreCase),
                           () => invoices.Rows.Count);
                    }
                    invoices.CloseListCommand.Execute(null);
                }
                if (sec is ParchaReceiptSectionViewModel receipts && receipts.IsPaged)
                {
                    foreach (var (key, cmd) in new[] { ("next", receipts.NextPageCommand), ("previous", receipts.PreviousPageCommand),
                             ("last", receipts.LastPageCommand), ("first", receipts.FirstPageCommand) })
                    {
                        var start = receipts.Rows.First().Entity.Id;
                        Visit("rasid/" + key, () => cmd.ExecuteAsync(null),
                            () => Active() && receipts.Rows.Count > 0 && receipts.Rows[0].Entity.Id != start,
                            () => receipts.Rows.Count);
                    }
                }
                if (sec is HistorySectionViewModel { } pending && !pending.CardsTask.IsCompleted)
                    Console.WriteLine("PENDING history counts");
                if (sec is HistorySectionViewModel hs)
                    foreach (var (kind, _) in PumpYaqobi.Services.Data.HistoryService.Kinds)
                    {
                        var path = "history/" + kind;
                        if (!Include(path)) continue;
                        bool HistorySource()
                        {
                            var view = win.GetVisualDescendants().OfType<PumpYaqobi.App.Views.Sections.HistorySectionView>().Single();
                            var grids = view.GetVisualDescendants().OfType<Avalonia.Controls.DataGrid>().ToList();
                            var visible = grids.Where(g => g.IsEffectivelyVisible).ToList();
                            return (hs.HasColumns
                                ? hs.GenericRows.Count == 0 && ReferenceEquals(hs.Rows, hs.CustomRows)
                                : hs.CustomRows.Count == 0 && ReferenceEquals(hs.Rows, hs.GenericRows))
                                && (hs.IsEmpty || (visible.Count == 1 && ReferenceEquals(visible[0].ItemsSource, hs.Rows)))
                                && grids.Where(g => !g.IsEffectivelyVisible).All(g => g.ItemsSource?.Cast<object>().Any() != true);
                        }
                        if (!Visit(path, () => hs.OpenAsync(kind), () => Active() && hs.IsPageOpen
                                && hs.OpenKind == kind && HistorySource(),
                                () => hs.Rows.Count)) continue;
                        var old = hs.Months.LastOrDefault(m => m.Length == 7 && m[4] == '/');
                        if (old is null) continue;
                        foreach (var (suffix, selection) in new[] { ("month", old), ("year", old[..4] + YearMonthPicker.AllMark) })
                        {
                            Visit(path + "/" + suffix, () => { hs.Month = selection; return hs.FilterTask; },
                                () => Active() && HistorySource() && hs.Rows.Count > 0 && hs.Rows.All(r => suffix == "month"
                                    ? r.Entity.MonthKey == old : r.Entity.MonthKey.StartsWith(old[..4] + "/")),
                                () => hs.Rows.Count);
                        }
                    }
                if (sec is DebtSectionViewModel debt && Include("debt/person") &&
                    Visit("debt/person", () => debt.OpenPersonAsync(1),
                        () => Active() && debt.PersonOpen && debt.Person?.Current != null))
                {
                    var person = debt.Person!;
                    var acct = person.Current!;
                    if (Include("debt/person/archive"))
                    {
                        Visit("debt/person/archive", () => debt.OpenArchivesAsync(person, acct),
                            () => Active() && debt.Overlay is DebtArchivePageViewModel,
                            () => (debt.Overlay as DebtArchivePageViewModel)?.Archives.Count ?? -1);
                        if (debt.Overlay is DebtArchivePageViewModel archive && archive.Archives.FirstOrDefault() is { } table)
                        {
                            Visit("debt/person/archive/table", () => { table.ToggleCommand.Execute(null); return Task.CompletedTask; },
                                () => Active() && table.IsOpen, () => table.Rows.Count);
                            if (archive.Older)
                                Visit("debt/person/archive/older", () => archive.OlderPageCommand.ExecuteAsync(null),
                                    () => Active() && archive.Newer);
                        }
                        Wait(win, debt.CloseOverlayAsync());
                    }
                    if (Include("debt/person/hawala"))
                    {
                        Visit("debt/person/hawala", () => debt.OpenHawalasAsync(person, acct),
                            () => Active() && debt.Overlay is HawalaPageViewModel);
                        Wait(win, debt.CloseOverlayAsync());
                    }
                    debt.PersonOpen = false;
                    Settle(win);
                }
                if (sec is WaraqSectionViewModel w && w.Sheets.Count > 0 && Include("waraq/sheet"))
                {
                    foreach (var (key, sheet) in new[] { ("recent", w.Sheets.First()), ("old", w.Sheets.Last()) })
                    {
                        Visit("waraq/sheet/" + key, () => w.OpenCommand.ExecuteAsync(sheet),
                            () => Active() && w.Page != null, () => w.Page?.Txns.Count ?? 0);
                        Wait(win, w.BackCommand.ExecuteAsync(null));
                    }
                }
            }
        }
        Console.WriteLine($"ROUTE-END attempts={attempts} overBudgetOrNotMounted={failures}");
        return attempts > 0 && failures == 0 ? 0 : 1;
    }

}
