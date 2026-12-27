using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PumpYaqobi.App.Controls;

/// <summary>فهرست عمودی با لغزش و نمایان کردنِ بخش فعال.</summary>
public class NavStrip : ContentControl
{
    private ScrollViewer? _sv;
    private Button? _prev;
    private Button? _next;

    /// <summary>یک «صفحه» لغزش برای هر بار زدنِ دکمه یا چرخاندنِ چرخ.</summary>
    private const double Step = 132;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        _sv = e.NameScope.Find<ScrollViewer>("PART_Scroll");
        _prev = e.NameScope.Find<Button>("PART_Prev");
        _next = e.NameScope.Find<Button>("PART_Next");

        if (_sv is not null)
        {
            _sv.ScrollChanged += (_, _) => UpdateArrows();
            // ⚠️ فقط ‎ScrollChanged‎ کافی نیست: با عوض شدنِ بخش، نوشتهٔ دکمهٔ
            // فعال پررنگ می‌شود و پهنای کلِ نوار تغییر می‌کند بی‌آن‌که لغزشی
            // رخ دهد. آن‌وقت فلش‌ها روی حسابِ پهنای کهنه می‌ماندند و روی
            // آخرین بخش هم «باز هم هست» نشان می‌دادند.
            _sv.LayoutUpdated += (_, _) => UpdateArrows();
            _sv.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        }

        if (_prev is not null) _prev.Click += (_, _) => By(-Step);
        if (_next is not null) _next.Click += (_, _) => By(Step);

        Dispatcher.UIThread.Post(UpdateArrows, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// ══ چرخ و کشیدنِ افقی ══════════════════════════════════════════════════
    ///
    /// گزارشِ صاحب ریپو: «نوارِ بخش‌ها را من با لپ‌تاپ چپ و راست اسکرول
    /// می‌کنم، نمی‌شود.»
    ///
    /// علتش این بود: این‌جا فقط ‎Delta.Y‎ خوانده می‌شد — یعنی چرخِ عمودیِ
    /// ماوس. کشیدنِ دو‌انگشتیِ چپ/راست روی تاچ‌پدِ لپ‌تاپ ‎Delta.X‎ می‌فرستد و
    /// کاملاً نادیده می‌ماند.
    ///
    /// حالا هر سه راه کار می‌کنند: کشیدنِ افقیِ تاچ‌پد (‎Delta.X‎)، چرخِ سادهٔ
    /// ماوس (‎Delta.Y‎)، و ‎Shift‎+چرخ که قراردادِ همیشگیِ لغزشِ افقی است.
    /// </summary>
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_sv is null) return;

        // کشیدنِ افقیِ تاچ‌پد حرفِ اول را می‌زند؛ اگر نبود، چرخِ عمودی.
        var d = e.Delta.X != 0 ? -e.Delta.X : -e.Delta.Y;
        if (d == 0) return;

        By(d * Step * 0.5);
        e.Handled = true;
    }

    private void By(double delta)
    {
        if (_sv is null) return;
        var max = Math.Max(0, _sv.Extent.Height - _sv.Viewport.Height);
        var y = Math.Clamp(_sv.Offset.Y + delta, 0, max);
        _sv.Offset = _sv.Offset.WithY(y);
    }

    private void UpdateArrows()
    {
        if (_sv is null) return;
        var max = Math.Max(0, _sv.Extent.Height - _sv.Viewport.Height);
        if (_prev is not null) _prev.IsVisible = _sv.Offset.Y > 1;
        if (_next is not null) _next.IsVisible = _sv.Offset.Y < max - 1;
    }

    /// <summary>
    /// دکمهٔ بخشِ فعال را داخلِ قاب می‌آورد. صداکننده‌اش پوستهٔ برنامه است، هر
    /// بار که بخش عوض شود — از هر راهی که عوض شده باشد.
    /// </summary>
    public void BringActiveIntoView()
    {
        if (_sv is null) return;
        Dispatcher.UIThread.Post(() =>
        {
            var active = this.GetVisualDescendants().OfType<Button>()
                             .FirstOrDefault(b => b.Classes.Contains("active"));
            active?.BringIntoView();

            // حاشیهٔ ده‌پیکسلیِ دو سرِ نوار باعث می‌شد ‎BringIntoView‎ همان ده
            // پیکسل به‌اضافهٔ حاشیهٔ خودِ دکمه کم بلغزد (اندازه‌گیری: ۱۳ پیکسل
            // روی آخرین بخش)؛ نتیجه‌اش این بود که روی بخشِ اولی یا آخری، فلشِ
            // «باز هم هست» بی‌خود روشن می‌ماند در حالی که چیزی جز فاصله نمانده
            // بود. اگر تا لبه فقط همان فاصله‌ها مانده، تا ته می‌لغزیم.
            const double edge = 24;
            var max = Math.Max(0, _sv.Extent.Height - _sv.Viewport.Height);
            if (_sv.Offset.Y > max - edge) _sv.Offset = _sv.Offset.WithY(max);
            else if (_sv.Offset.Y < edge) _sv.Offset = _sv.Offset.WithY(0);

            UpdateArrows();
        }, DispatcherPriority.Background);
    }
}
