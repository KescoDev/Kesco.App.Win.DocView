using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Единое прежнее оформление ListViewThumbnails для каждого просмотра и редактора.</summary>
internal static class ThumbnailVisuals
{
    internal const double InitialWidth = 150;
    // ImageModel.ThumbnailSize=110x110; ThumbnailMargin=8; legacy TileSize=126x142.
    internal const double ImageSize = 110;
    internal const double TileWidth = 126;
    internal const double TileHeight = 142;
    internal static void ApplyTile(ListBoxItem tile)
    {
        // Контейнеры являются производными элементами управления, поэтому WPF не находит неявный стиль ListBoxItem по типу.
        tile.SetResourceReference(FrameworkElement.StyleProperty, typeof(ListBoxItem));
        tile.Height = TileHeight;
        tile.BorderThickness = new Thickness(1);
        tile.Padding = new Thickness(7, 7, 7, 0);
        tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
    }
    internal static void Apply(ListBox list)
    {
        list.SetResourceReference(FrameworkElement.StyleProperty, typeof(ListBox));
        list.Background = InterfaceBrushes.AliceBlue;
        list.BorderBrush = InterfaceBrushes.ControlDark;
        list.BorderThickness = new Thickness(1);
        list.Padding = new Thickness(0);
        list.SetResourceReference(Control.FontFamilyProperty, ExperimentalVisualTheme.FontResource);
        list.SetResourceReference(Control.FontSizeProperty, ExperimentalVisualTheme.FontSizeResource);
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
