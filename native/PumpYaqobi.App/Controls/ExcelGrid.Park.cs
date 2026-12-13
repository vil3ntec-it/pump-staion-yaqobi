using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PumpYaqobi.App.Controls;

/// <summary>
/// ══ مهلتِ پارکِ جدول‌ها (۱۴۰۵/۰۷/۲۲، بندِ ۱ِ کندی‌ها) ══
/// جدولی که پنهان شد ردیف‌هایش را ‎ParkGrace‎ نگه می‌دارد تا برگشتِ تند ارزان باشد؛ فقط آخرین
/// صفحه، و تعویضِ تم همه را همان لحظه پارک می‌کند. شرحش بالای ‎OnShownChanged‎.
/// </summary>
public partial class ExcelGrid
{
    /// <summary>چند ثانیه پس از پنهان شدن، ردیف‌ها دور ریخته شوند (صفر ⇒ همان لحظه).</summary>
    public static TimeSpan ParkGrace { get; set; } = TimeSpan.FromSeconds(8);

    private static readonly Dictionary<ExcelGrid, DateTime> _parkAt = new();
    // The timer only queues work. The collection and controls are accessed on the UI thread.
    private static readonly System.Threading.Timer ParkTimer = new(
        _ => Dispatcher.UIThread.Post(() => ParkDue(PumpYaqobi.Domain.AppClock.Mono)),
        null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    private void ParkNow()
    {
        if (_parkedAway || _editing || ItemsSource is null) return;

        _parked = ItemsSource;
        _parkedAway = true;
        SetCurrentValue(ItemsSourceProperty, null);
    }

    /// <summary>شمارهٔ «موجِ» پنهان شدن — هر عوض شدنِ صفحه یک موج (‎NotifyPagesChanged‎).</summary>
    private static int _wave;
    private static readonly Dictionary<ExcelGrid, int> _parkWave = new();

    private static void ParkSoon(ExcelGrid g)
    {
        //  ⛔ فقط **آخرین** صفحه‌ای که بسته شد مهلت دارد (سنجهٔ ‎perf-compare‎، ۱۴۰۵/۰۷/۲۲): ردیف‌های
        //  زندهٔ پنهانِ چند صفحه، تعویضِ تم را ۴ برابر کند می‌کردند و پارکِ دیرشان وسطِ کارِ بعدی
        //  می‌افتاد. جدول‌های موجِ پیشین همین حالا پارک می‌شوند — همان هزینه‌ای که همیشه سرِ رفتن بود.
        foreach (var (old, w) in _parkWave.ToList())
            if (w != _wave) { _parkAt.Remove(old); _parkWave.Remove(old); if (!old.IsEffectivelyVisible && !old.SectionShown()) old.ParkNow(); }
        _parkWave[g] = _wave;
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
            _parkWave.Remove(g);
            if (g.GetVisualRoot() is null || g.IsEffectivelyVisible || g.SectionShown()) continue;
            g.ParkNow();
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
