using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PumpYaqobi.App.Services;
using PumpYaqobi.App.ViewModels;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.App.Views.Sections;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;

static class DenseWindow
{
    // Only pass the fresh fixture created by this run.
    public static void Measure(string file)
    {
        SyncEngine.Disabled = true;
        ExitBackup.Disabled = true;
        var host = AppHost.Start(file);
        if (host.Auth.NeedsFirstRun()) host.Auth.CreateFirstAdmin("1234");
        host.Auth.SignIn("admin", "1234");
        AppBuilder.Configure<PumpYaqobi.App.App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var window = new Window { Width = 1366, Height = 768 };
        var viewer = new ScrollViewer { Name = "PageScroll" };
        window.Content = viewer;
        window.Show();

        void Paint()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Render failed");
        }

        void Visit<TRow, T>(LedgerSectionViewModel<TRow,T> model, UserControl view)
            where TRow : RowViewModel where T : EntityBase, ILedgerRow, new()
        {
            if (model.PresentedPage != null || model.IsLoaded) throw new Exception("Eager page " + model.Id);
            model.IsShown = true;
            view.DataContext = model;
            viewer.Content = view;
            model.Month = "1404/11";
            Paint();
            var switches = new List<double>();
            var old = new List<double>();
            var moves = new List<double>();
            for (int i = 0; i <= 20; i++)
            {
                var sw = Stopwatch.StartNew();
                model.Month = "1404/12";
                Paint();
                if (i > 0) switches.Add(sw.Elapsed.TotalMilliseconds);
                if (!model.IsPaged || model.Rows.Count != LedgerService<T>.PageSize)
                    throw new Exception("Large month missing " + model.Id);
                if (i == 0)
                {
                    var buttons = view.GetVisualDescendants().OfType<Button>()
                        .Where(x => x.IsEffectivelyVisible && x.Command == model.NextPageCommand).ToList();
                    if (buttons.Count != 1 || !buttons[0].IsEnabled) throw new Exception("Pager unavailable " + model.Id);
                    model.NextPageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    Paint();
                    if (!model.HasPreviousPage) throw new Exception("Navigation " + model.Id);
                    for (int j = 0; j < 24; j++)
                    {
                        var y = viewer.Offset.Y;
                        sw.Restart();
                        viewer.Offset = new Vector(0, y + 85);
                        Paint();
                        if (viewer.Offset.Y != y) moves.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    viewer.Offset = new Vector();
                }
                sw.Restart();
                model.Month = "1404/11";
                Paint();
                if (i > 0) old.Add(sw.Elapsed.TotalMilliseconds);
                if (model.IsPaged || model.Rows.Count != 1) throw new Exception("Wrong previous month " + model.Id);
            }
            static double P95(List<double> obs) => obs.Order().ElementAt((int)Math.Ceiling(obs.Count * .95) - 1);
            Console.WriteLine($"WINDOW {model.Id} dense95={P95(switches):F2} previous95={P95(old):F2} moves={moves.Count} scroll95={P95(moves):F2} ms");
            // Let the delayed total start, then navigate away without waiting for a
            // full scan. Pump the dispatcher so cooperative cancellation can finish.
            model.Month = "1404/12";
            Paint();
            var worker = model.TotalsTask;
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 650)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            var pending = !worker.IsCompleted;
            timer.Restart();
            model.IsShown = false;
            while (!worker.IsCompleted && timer.ElapsedMilliseconds < 5000)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(1);
            }
            if (!worker.IsCompletedSuccessfully || (pending && model.TotalsReady))
                throw new Exception("Hidden scan " + model.Id);
            Console.WriteLine($"HIDDEN {model.Id} pending={pending} settled={timer.Elapsed.TotalMilliseconds:F2} ms");
            model.IsShown = true;
            model.Month = "1404/11";
            Paint();
            if (model.Rows.Count != 1 || !model.TotalsReady) throw new Exception("Resume failed " + model.Id);
            model.IsShown = false;
            viewer.Content = null;
            Paint();
        }

        Visit(new RetailSectionViewModel(host), new RetailSectionView());
        Visit(new ExpenseSectionViewModel(host), new ExpenseSectionView());
        Visit(new SafeSectionViewModel(host), new SafeSectionView());
        Visit(new ExchangeSectionViewModel(host), new ExchangeSectionView());
        window.Close();
    }
}
