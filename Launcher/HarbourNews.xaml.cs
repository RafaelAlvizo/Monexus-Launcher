using System.Windows;
using System.Windows.Controls;

namespace SidneyHarbour;

internal partial class HarbourNews : UserControl
{
    public HarbourNews() => InitializeComponent();

    private void OnSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (!args.WidthChanged || ActualWidth <= 80) return;
        bool compact = ActualWidth < 950;
        Grid.SetColumnSpan(FeatureCopy, compact ? 2 : 1);
        Grid.SetColumn(PropertyImage, compact ? 0 : 1);
        Grid.SetColumnSpan(PropertyImage, compact ? 2 : 1);
        Grid.SetRow(PropertyImage, compact ? 1 : 0);
        FeatureCopy.CornerRadius = compact ? new(40, 40, 0, 0) : new(40, 0, 0, 40);
        FeatureCopy.MinHeight = compact ? 220 : 344;
        PropertyImage.CornerRadius = compact ? new(0, 0, 40, 40) : new(0, 40, 40, 0);
        PropertyImage.Height = compact ? Math.Min(344, (ActualWidth - 80) * 344 / 580) : double.NaN;
        Stitchery.Height = Math.Min(282, (ActualWidth - 64) * 282 / 706);
    }
}
