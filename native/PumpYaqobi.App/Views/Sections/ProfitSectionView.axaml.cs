using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace PumpYaqobi.App.Views.Sections;

public partial class ProfitSectionView : UserControl
{
    public ProfitSectionView()
    {
        AvaloniaXamlLoader.Load(this);
        // Keep the original tab order even when a user never scrolls.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Tab or Key.End && LowerForms.MinHeight > 0)
            {
                LowerForms.Open();
                UpdateLayout();
            }
        }, RoutingStrategies.Tunnel);
    }
}
