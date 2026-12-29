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
                        var command = toFirst ? section.FirstPageCommand : section.LastPageCommand;
                        var watch = Stopwatch.StartNew();
                        command.ExecuteAsync(null).GetAwaiter().GetResult();
                        var ms = watch.Elapsed.TotalMilliseconds;
                        var ok = section.Rows.Count == 256 && section.Rows[0].Entity.Id == (toFirst ? first : last);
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

    private static int QueryAudit(AppHost host)
    {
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
                    sec.CloseSub();
                    Settle(win);
                }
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
                        if (!Visit(path, () => hs.OpenAsync(kind), () => Active() && hs.IsPageOpen && hs.OpenKind == kind,
                                () => hs.Rows.Count)) continue;
                        var old = hs.Months.LastOrDefault(m => m.Length == 7 && m[4] == '/');
                        if (old is null) continue;
                        foreach (var (suffix, selection) in new[] { ("month", old), ("year", old[..4] + YearMonthPicker.AllMark) })
                        {
                            Visit(path + "/" + suffix, () => { hs.Month = selection; return hs.FilterTask; },
                                () => Active() && hs.Rows.Count > 0 && hs.Rows.All(r => suffix == "month"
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
