using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.UiTests;

// Run one isolated process per sample. Do not accept a path to an existing database.
internal static class ReceiptScale
{
    public static int Run(string[] args)
    {
        int count = args.Length > 1 ? int.Parse(args[1]) : 1000;
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        bool filled = args.Contains("filled");
        var file = Path.Combine(Directory.CreateTempSubdirectory("receipt-scale-").FullName, "pump.db");
        AppHost.Start(file);
        FakeLicense.Grant();
        var host = AppHost.Current;
        host.Auth.CreateFirstAdmin("1234");
        var factory = new PumpDbFactory(file);
        AppBuilder.Configure<PumpYaqobi.App.App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        var win = new MainWindow { Width = 1440, Height = 900 };
        var vm = (MainViewModel)win.DataContext!;
        void Pump() { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
        void Until(Func<bool> ready)
        {
            var sw = Stopwatch.StartNew();
            while (!ready()) { Pump(); if (sw.Elapsed.TotalSeconds > 120) throw new TimeoutException(); Thread.Sleep(1); }
        }
        void Wait(Task task) { Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        win.Show(); Pump();
        vm.Lock.Password = "1234";
        LockIn.Wait(vm.Lock);
        Until(() => vm.Phase == MainViewModel.AppPhase.Ready);
        var page = vm.Sections.OfType<ParchaReceiptSectionViewModel>().Single();
        var home = vm.Sections.First(s => s.Id == "dashboard");
        Wait(vm.GoAsync(home)); Pump();
        // Generate records outside opening measurements. Exercise the real batch command separately.
        using (var db = factory.Create())
        {
            for (int start = 0; start < count; start += 1000)
            {
                var n = Math.Min(1000, count - start);
                for (int i = 0; i < n; i++)
                    db.ParchaReceipts.Add(new()
                    {
                        DateShamsi = "1405/01/01", Account = filled ? "نمونه " + (start + i) : null,
                        Liters = filled ? 10.125m : 0m, PricePerLiter = filled ? 60m : 0m, Rasid = filled ? 50m : 0m
                    });
                db.SaveChanges(); db.ChangeTracker.Clear();
            }
        }
        var seeded = count;
        var scroll = win.GetVisualDescendants().OfType<ScrollViewer>().Single(x => x.Name == "PageScroll");
        for (int i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            var open = vm.GoAsync(page);
            var dispatched = sw.Elapsed.TotalMilliseconds;
            Wait(open);
            var data = sw.Elapsed.TotalMilliseconds;
            Pump();
            var grid = win.GetVisualDescendants().OfType<DataGrid>().Single(g => g.IsEffectivelyVisible && ReferenceEquals(g.ItemsSource, page.Rows));
            var realized = grid.GetVisualDescendants().OfType<DataGridRow>().Where(r => r.Bounds.Height > 0).ToList();
            if (page.Rows.Count != count || !realized.Any(r => r.DataContext == page.Rows[0])) throw new Exception("First viewport missing");
            var layout = sw.Elapsed.TotalMilliseconds;
            grid.SelectedIndex = 0;
            grid.CurrentColumn = grid.Columns[1];
            grid.Focus();
            if (!grid.BeginEdit()) throw new Exception("Cannot enter first account cell");
            Pump();
            var editor = grid.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
            Console.WriteLine($"rows={count} filled={filled} pass={i+1} dispatch={dispatched:F2} navigate={data:F2} layout={layout:F2} edit={sw.Elapsed.TotalMilliseconds:F2} realized={realized.Count}");
            if (args.Contains("type"))
            {
                var row = page.Rows[0];
                string value = $"آزمایش {i + 1}";
                var typed = Stopwatch.StartNew();
                editor.Text = value;
                Pump();
                var echo = typed.Elapsed.TotalMilliseconds;
                if (!grid.CommitEdit()) throw new Exception("Commit declined");
                Pump();
                Wait(row.FlushAsync());
                using var proof = factory.Create();
                if (proof.ParchaReceipts.AsNoTracking().Single(x => x.Id == row.Entity.Id).Account != value)
                    throw new Exception("Typed value did not persist");
                Console.WriteLine($"echo={echo:F2} verifiedWrite={typed.Elapsed.TotalMilliseconds:F2} fromClick={sw.Elapsed.TotalMilliseconds:F2} ms");
            }
            else grid.CancelEdit();
            sw.Restart();
            scroll.ScrollToEnd(); Pump();
            Until(() => grid.GetVisualDescendants().OfType<DataGridRow>().Any(r => r.DataContext == page.Rows[^1] && r.Bounds.Height > 0));
            Console.WriteLine($"last={sw.Elapsed.TotalMilliseconds:F2} ms");
            scroll.ScrollToHome(); Pump();
            Wait(vm.GoAsync(home)); Pump();
        }
        Wait(vm.GoAsync(page)); Pump();
        if (args.Contains("add"))
        {
            var sw = Stopwatch.StartNew();
            Wait(page.AddRowsAsync(1000)); Pump();
            Console.WriteLine($"add1000={sw.Elapsed.TotalMilliseconds:F2} ms");
            count += 1000;
        }
        if (args.Contains("totals"))
        {
            var row = page.Rows[0];
            var original = (row.Liters, row.PricePerLiter, row.Rasid);
            void CheckTotals()
            {
                var cells = page.TotalCells;
                var expected = new[] {
                    page.Rows.Sum(r => r.Liters),
                    page.Rows.Sum(r => Math.Round(PumpYaqobi.Application.Services.PostingService.FuelBardagi(
                        r.Liters, r.PricePerLiter), 0, MidpointRounding.AwayFromZero)),
                    page.Rows.Sum(r => r.Rasid)
                };
                if (!cells.Select(c => c.Value).SequenceEqual(expected.Append(expected[1]-expected[2])
                    .Select(v => PumpYaqobi.Application.Localization.Shamsi.Money(v))))
                    throw new Exception("Stale receipt totals");
            }
            CheckTotals();
            row.Liters = 12.375m; CheckTotals();
            row.PricePerLiter = 31.5m; CheckTotals();
            row.Rasid = 19.75m; CheckTotals();
            (row.Liters, row.PricePerLiter, row.Rasid) = original;
            Wait(row.FlushAsync()); CheckTotals();
            Wait(page.RefreshAsync()); CheckTotals();
            Console.WriteLine("PASS totals after edits, reversal and reload");
        }
        using var check = factory.Create();
        if (check.ParchaReceipts.Count() != count || page.Rows.Count != count ||
            check.ParchaReceipts.Select(r => r.Id).Distinct().Count() != count ||
            page.Rows.Sum(r => r.Liters) != (filled ? seeded * 10.125m : 0m) ||
            page.TotalCells[1].Value != PumpYaqobi.Application.Localization.Shamsi.Money(filled ? seeded * 608m : 0m) ||
            page.Rows.Sum(r => r.Rasid) != (filled ? seeded * 50m : 0m))
            throw new Exception("Receipt reconciliation failed");
        Console.WriteLine($"verified={count} db={file}");
        return 0;
    }
}
