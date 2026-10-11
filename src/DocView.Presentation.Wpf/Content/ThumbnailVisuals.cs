using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>One legacy ListViewThumbnails presentation for every preview and editor.</summary>
internal static class ThumbnailVisuals
{
    internal const double InitialWidth = 150;
    // ImageModel.ThumbnailSize=110x110; ThumbnailMargin=8; legacy TileSize=126x142.
    internal const double ImageSize = 110;
    internal const double TileWidth = 126;
    internal const double TileHeight = 142;
    internal static void ApplyTile(ListBoxItem tile)
    {
        tile.Height = TileHeight;
        tile.BorderThickness = new Thickness(1);
        tile.Padding = new Thickness(7, 7, 7, 0);
        tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
    }
    internal static void Apply(ListBox list)
    {
        list.Background = Brushes.AliceBlue;
        list.BorderBrush = SystemColors.ControlDarkBrush;
        list.BorderThickness = new Thickness(1);
        list.Padding = new Thickness(0);
        list.FontFamily = new FontFamily("Microsoft Sans Serif");
        list.FontSize = 11;
        list.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        list.UseLayoutRounding = true;
        list.SnapsToDevicePixels = true;
        list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(ThumbnailTilePanel)));
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        VirtualizingPanel.SetCacheLength(list, new VirtualizationCacheLength(0));
        ScrollViewer.SetCanContentScroll(list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
    }
}
