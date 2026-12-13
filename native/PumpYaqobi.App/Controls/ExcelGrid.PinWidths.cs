using Avalonia.Controls;

namespace PumpYaqobi.App.Controls;

public partial class ExcelGrid
{
    /// <summary>
    /// ══ کاربر که ستونی را کشید، همه پیکسلی می‌شوند ══════════════════════════
    ///
    /// خواستهٔ صاحب ریپو: «اگه زیاد بزرگ شد به چپ و راست هم اسکرول بشه.»
    ///
    /// ⚠️ با پهنای ستاره‌ای این هرگز رخ نمی‌داد و سنجش هم همین را گرفت: ستون
    /// را ۹۰۰ کردم، بقیه خودشان جمع شدند تا جمع در قاب بماند، و نوارِ لغزش
    /// نیامد. ستاره یعنی «سهم از قاب»، پس جدولِ ستاره‌ای **هیچ‌وقت** از قابش
    /// پهن‌تر نمی‌شود.
    ///
    /// پس همان لحظه که یکی از ستون‌ها پیکسلی شد (یعنی کاربر کشیدش)، بقیه هم
    /// روی پهنای همان لحظه‌شان قفل می‌شوند. از آن به بعد جمعِ ستون‌ها آزاد
    /// است از قاب بزند بیرون و جدول افقی بلغزد — مثلِ اکسل.
    /// </summary>
    private void PinOnUserResize()
    {
        //  ستونی پیکسلی شد (کشیدن، دوبار-کلیک، یا پهنای ذخیره‌شده) ⇒ کفِ
        //  «پهنای طبیعی» دیگر خواستهٔ خودکار نیست و باید برود، وگرنه ستون را
        //  نمی‌شد باریک‌تر از محتوایش کرد (سنجهٔ ‎cells‎ گرفتش: ۳۰ ⇒ ۱۱۶).
        if (_starNatural is not null
            && Columns.Any(c => c.IsVisible && c.Width.UnitType == DataGridLengthUnitType.Pixel))
            ReleaseStarFloors();
        if (!_spread || _pinned) return;

        var cols = Columns.Where(c => c.IsVisible).ToList();
        if (cols.Count == 0) return;

        // ⛔ همهٔ ستون‌ها هنوز ستاره‌ای‌اند ⇒ کاربر چیزی نکشیده. پهنای همین
        // لحظه **خطِ پایه** است: همان که کشیدنِ بعدی با آن سنجیده می‌شود.
        // تا ۱۴۰۵/۰۷/۱۲ خطِ پایه **پس از** کشیدن گرفته می‌شد، پس ستونِ
        // کشیده‌شده با خودش برابر درمی‌آمد و هیچ‌وقت ذخیره نمی‌شد.
        if (!cols.Any(c => c.Width.UnitType == DataGridLengthUnitType.Pixel))
        {
            if (cols.All(c => !double.IsNaN(c.ActualWidth) && c.ActualWidth > 0))
                _starBase = cols.Select(c => c.ActualWidth).ToArray();
            return;
        }
        if (cols.All(c => c.Width.UnitType == DataGridLengthUnitType.Pixel)) { _pinned = true; return; }

        foreach (var c in cols)
        {
            var w = c.ActualWidth;
            if (double.IsNaN(w) || w <= 0) return;   // هنوز چیده نشده
        }
        //  ⚠️ ستونی که کاربر کشیده (پیکسلی) همان پهنای خودش را نگه می‌دارد.
        foreach (var c in cols)
            if (c.Width.UnitType != DataGridLengthUnitType.Pixel)
                c.Width = new DataGridLength(c.ActualWidth, DataGridLengthUnitType.Pixel);

        _pinned = true;
        // ⚠️ خطِ پایهٔ **پیش از** کشیدن — شرحش بالا و بالای ‎RememberWidths‎.
        _autoWidths = _starBase is { } b && b.Length == cols.Count ? b : null;
    }

    /// <summary>پهنای ستون‌ها وقتی هنوز همه ستاره‌ای بودند — خطِ پایهٔ «خودکار».</summary>
    private double[]? _starBase;

    // With no pixel columns, the only resize bookkeeping is the current pre-drag baseline.
    private bool CaptureFlexibleWidths()
    {
        if (!_spread || _pinned || _headerDown) return false;
        int visible = 0;
        for (int i = 0; i < Columns.Count; i++)
        {
            var column = Columns[i];
            if (!column.IsVisible) continue;
            if (column.Width.UnitType == DataGridLengthUnitType.Pixel) return false;
            if (!(column.ActualWidth > 0)) return false;
            visible++;
        }
        if (visible == 0) return false;
        if (_starBase?.Length != visible || ReferenceEquals(_starBase, _autoWidths))
            _starBase = new double[visible];
        int slot = 0;
        for (int i = 0; i < Columns.Count; i++)
            if (Columns[i].IsVisible) _starBase[slot++] = Columns[i].ActualWidth;
        return true;
    }

    private bool _pinned;

    /// <summary>پهنای خودکارِ همین جدول در لحظهٔ سنجاق شدن.</summary>
    private double[]? _autoWidths;
}
