using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using PumpYaqobi.App.Controls;
using PumpYaqobi.App.Themes;
using PumpYaqobi.App.ViewModels.Sections;
using PumpYaqobi.Services.Data;

namespace PumpYaqobi.App.Views.Sections;

/// <summary>
/// ══ جدولِ تاریخچهٔ یک بخش با ستون‌های خودش (۱۴۰۵/۰۷/۱۲) ════════════════════
///
/// هر بخشی که ستون‌های خودش را دارد (‎HistoryService.ColumnsOf‎) یک جدولِ
/// **تازه** می‌گیرد — نه عوض کردنِ ستون‌های جدولِ قبلی: ‎ExcelGrid‎ پهنای
/// ستون‌ها را یک بار می‌سنجد و سفت می‌کند، و ستون‌های بخشِ دیگر روی همان
/// حالت یعنی پهنای غلط. نمونهٔ تازه حالتِ تازه دارد، و کلیدِ پهنای ذخیره‌شده‌اش
/// از نامِ سرستون‌ها ساخته می‌شود، پس هر بخش پهنای خودش را یادش می‌ماند.
/// </summary>
public partial class HistorySectionView : UserControl
{
    private HistorySectionViewModel? _vm;
    /// <summary>ستون‌هایی که جدولِ همین لحظه با آن‌ها ساخته شده — همان شیء.</summary>
    private readonly Grid _panels = new();
    // ExcelGrid may temporarily clear ItemsSource while the section is parked.
    private readonly Dictionary<object, ExcelGrid> _layouts = new(ReferenceEqualityComparer.Instance);
    private ExcelGrid? _visible;

    public HistorySectionView()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnVm;
            _panels.Children.Clear();
            _layouts.Clear();
            _visible = null;
            _vm = DataContext as HistorySectionViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnVm;
            Build();
        };
    }

    private void OnVm(object? s, PropertyChangedEventArgs e)
    {
        //  ⚠️ فقط با خودِ ستون‌ها، نه با ‎OpenKind‎: آن یکی پیش از ستون‌ها
        //  می‌نشیند و جدول با ستون‌های بخشِ **قبلی** ساخته می‌شد.
        if (e.PropertyName is nameof(HistorySectionViewModel.Columns)) Build();
    }

    private void Build()
    {
        if (this.FindControl<Border>("KindHost") is not { } host) return;
        // Each layout owns an empty source while inactive. Keep the columns
        // and row presenter pool without binding to another layout's records.
        if (_visible is not null) _visible.IsVisible = false;
        _visible = null;
        if (_vm?.Columns is not { } cols) return;
        if (host.Child is null) host.Child = _panels;
        if (!_layouts.TryGetValue(_vm.CustomRows, out var grid))
        {
            grid = CreateGrid(cols);
            grid.ItemsSource = _vm.CustomRows;
            _layouts.Add(_vm.CustomRows, grid);
            _panels.Children.Add(grid);
        }
        grid.IsVisible = true;
        _visible = grid;
    }

    private static ExcelGrid CreateGrid(IReadOnlyList<HistoryCol> cols)
    {

        //  ⛔ فقط تاریخچهٔ پارچه‌ها خانهٔ ویرایشی دارد (۱۴۰۵/۰۷/۱۷)؛ بقیه همان
        //  دفترچهٔ فقط‌خواندنی‌اند. ستونِ بی ‎Edit‎ حتی در آن جدول هم خواندنی است.
        var editable = cols.Any(c => c.Edit);
        var g = new ExcelGrid
        {
            // Eager construction of an extra half-screen is expensive for the wide history grids.
            // The scroll extent and the collection used for export stay unchanged.
            LimitRowOverscan = true,
            IsReadOnly = !editable,
            BorderThickness = new Avalonia.Thickness(0),
            CornerRadius = new Avalonia.CornerRadius(0),
            //  ⛔ سرستون با اسکرول همراه نمی‌آید — همان جدولِ کلی (‎HeaderFollows‎)
            HeaderFollows = false,
        };
        for (var i = 0; i < cols.Count; i++)
            g.Columns.Add(Column(cols[i], i));
        return g;
    }

    private static DataGridColumn Column(HistoryCol c, int i)
    {
        var width = c.Wide ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto;
        var path = string.IsNullOrEmpty(c.Path) ? "Cells[" + i + "]" : c.Path;
        //  خانهٔ ویرایشی: یک خاصیتِ رشته‌ایِ ساده، همان شکلی که ‎ExcelGrid.Write‎
        //  (کپی/پیست/‎Delete‎) و برگشت (‎Ctrl+Z‎) می‌شناسند.
        if (c.Edit)
            return new DataGridTextColumn
            {
                Header = c.Header, Width = width,
                Binding = new Binding(path) { Mode = BindingMode.TwoWay },
            };
        if (string.IsNullOrEmpty(c.Brush))
            return new DataGridTextColumn { Header = c.Header, Binding = new Binding(path), Width = width, IsReadOnly = true };

        //  ستونِ رنگی — همان کاری که ستونِ «مبلغ»ِ جدولِ کلی می‌کند
        return new DataGridTemplateColumn
        {
            Header = c.Header,
            Width = width,
            IsReadOnly = true,
            CellTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<HistoryRowViewModel>((_, _) =>
            {
                var t = new TextBlock
                {
                    FontWeight = FontWeight.Bold,
                    Margin = new Avalonia.Thickness(8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                t.Bind(TextBlock.TextProperty, new Binding(path));
                //  رنگِ ثابت از منبعِ تم (با تعویضِ تم عوض می‌شود)، «tone» از خودِ ردیف
                if (c.Brush == "tone")
                    t.Bind(TextBlock.ForegroundProperty, new Binding(nameof(HistoryRowViewModel.AmountBrushKey))
                        { Converter = ResourceKeyToBrushConverter.Instance });
                else
                    t.Bind(TextBlock.ForegroundProperty, t.GetResourceObservable(c.Brush));
                return t;
            }),
        };
    }
}
