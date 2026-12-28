using Avalonia.Threading;

namespace PumpYaqobi.App.Services;

/// <summary>Give the startup curtain one layout pass without building any page.</summary>
public sealed class WarmUp
{
    public bool Done { get; private set; }

    public async Task RunAsync(Action layout, Action<double> report)
    {
        if (Done) return;
        Done = true;
        report(0.5);
        await Dispatcher.UIThread.InvokeAsync(layout, DispatcherPriority.Background);
        report(1);
    }
}
