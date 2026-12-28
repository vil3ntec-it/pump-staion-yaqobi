using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PumpYaqobi.App.Controls;

/// <summary>Bounded retention for recently displayed grid viewports. Theme changes flush the cache.</summary>
public partial class ExcelGrid
{
    /// <summary>چند ثانیه پس از پنهان شدن، ردیف‌ها دور ریخته شوند (صفر ⇒ همان لحظه).</summary>
    public static TimeSpan ParkGrace { get; set; } = TimeSpan.FromSeconds(8);

    private static readonly Dictionary<ExcelGrid, DateTime> _parkAt = new();
    // The timer only queues work. The collection and controls are accessed on the UI thread.
    private static readonly System.Threading.Timer ParkTimer = new(
        _ => Dispatcher.UIThread.Post(() => ParkDue(PumpYaqobi.Domain.AppClock.Mono), DispatcherPriority.Background),
        null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    private void ParkNow()
    {
        if (_parkedAway || _editing || ItemsSource is null) return;

        _parked = ItemsSource;
        _parkedAway = true;
        SetCurrentValue(ItemsSourceProperty, null);
    }

    // Count realized viewports, never the number of transactions in a ledger.
    private static int ViewportBudget()
    {
        var memory = GC.GetGCMemoryInfo();
        long high = memory.HighMemoryLoadThresholdBytes;
        if (high > 0 && memory.MemoryLoadBytes >= high - high / 8) return 1;
        const long GiB = 1024L * 1024 * 1024;
        if (!Environment.Is64BitProcess || memory.TotalAvailableMemoryBytes < 5 * GiB) return 2;
        return memory.TotalAvailableMemoryBytes < 10 * GiB ? 6 : 16;
    }

    private static void ParkSoon(ExcelGrid g)
    {
        // Notifications for other pages must not extend a hidden grid's lifetime.
        if (_parkAt.ContainsKey(g)) return;
        int budget = ViewportBudget();
        while (_parkAt.Count >= budget)
        {
            var oldest = _parkAt.MinBy(pair => pair.Value).Key;
            _parkAt.Remove(oldest);
            if (!oldest.IsEffectivelyVisible && !oldest.SectionShown()) oldest.ParkNow();
        }
        _parkAt[g] = PumpYaqobi.Domain.AppClock.Mono + ParkGrace;
        ScheduleNextPark();
    }

    private static void ScheduleNextPark()
    {
        var delay = Timeout.InfiniteTimeSpan;
        if (_parkAt.Count > 0)
        {
            delay = _parkAt.Values.Min() - PumpYaqobi.Domain.AppClock.Mono;
            if (delay < TimeSpan.FromMilliseconds(1)) delay = TimeSpan.FromMilliseconds(1);
        }
        ParkTimer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>هر جدولی که مهلتش گذشته و هنوز پنهان است پارک می‌شود.</summary>
    private static void ParkDue(DateTime now)
    {
        foreach (var (g, at) in _parkAt.ToList())
        {
            if (at > now) continue;
            _parkAt.Remove(g);
            if (g.GetVisualRoot() is null || g.IsEffectivelyVisible || g.SectionShown()) continue;
            g.ParkNow();
            // Yield between expired viewports. Explicit flushes for a theme change
            // or diagnostics must still release everything synchronously.
            if (now != DateTime.MaxValue) break;
        }
        ScheduleNextPark();
    }

    /// <summary>سنجه‌ها: همهٔ جدول‌های در صف همین حالا پارک شوند (مثلِ گذشتنِ مهلت).</summary>
    public static void ParkPendingNow() => ParkDue(DateTime.MaxValue);

    /// <summary>شمارِ جدول‌هایی که منتظرِ پارک‌اند — برای سنجه.</summary>
    public static int ParkPendingCount => _parkAt.Count;

    /// <summary>
    /// جدول‌هایی که مهلتشان (به‌اضافهٔ ‎slack‎) گذشته و هنوز در صف‌اند — یعنی تپشِ پارک کار نکرد.
    /// ⚠️ جدولی که وسطِ صبر دوباره پنهان شد مهلتِ تازه گرفته و این‌جا شمرده نمی‌شود.
    /// </summary>
    public static int ParkOverdueCount(TimeSpan slack)
    {
        var limit = PumpYaqobi.Domain.AppClock.Mono - slack;
        return _parkAt.Values.Count(at => at <= limit);
    }
}
