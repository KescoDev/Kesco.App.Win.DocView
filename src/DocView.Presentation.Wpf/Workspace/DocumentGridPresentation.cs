using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Shared Work/Found/SavedQuery text presentation, without replacing profiles or granting row capabilities.</summary>
internal static class DocumentGridPresentation
{
    private static readonly Style text = Create();
    internal const string BorderResource = "DocView.DocumentList.Border";
    internal static Brush BorderBrush => System.Windows.Application.Current?.TryFindResource(BorderResource) as Brush ?? InterfaceBrushes.LightGray;
    internal static void InstallThemeResource()
    {
        if (System.Windows.Application.Current is { } app && !app.Resources.Contains(BorderResource)) app.Resources.Add(BorderResource, InterfaceBrushes.LightGray);
    }
    private static readonly Style rows = CreateRows();
    private static Style CreateRows()
    {
        var style = new Style(typeof(DataGridRow));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding("AutomationId")));
        var unread = new DataTrigger { Binding = new Binding("IsRead"), Value = false };
        unread.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold)); style.Triggers.Add(unread);
        style.Seal(); return style;
    }
    private static Style Create()
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self }));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0)));
        style.Seal(); return style;
    }
    internal static void Apply(DataGrid grid)
    {
        DocumentRowSelection60.Apply(grid);
        InstallThemeResource();
        grid.BorderBrush = BorderBrush; grid.HorizontalGridLinesBrush = BorderBrush; grid.VerticalGridLinesBrush = BorderBrush;
        grid.SetResourceReference(Control.BorderBrushProperty, BorderResource);
        grid.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, BorderResource);
        grid.SetResourceReference(DataGrid.VerticalGridLinesBrushProperty, BorderResource);
        grid.GridLinesVisibility = DataGridGridLinesVisibility.Horizontal;
        grid.HeadersVisibility = DataGridHeadersVisibility.Column; grid.RowHeaderWidth = 0;
        grid.SelectionUnit = DataGridSelectionUnit.FullRow; grid.SelectionMode = DataGridSelectionMode.Extended;
        grid.EnableRowVirtualization = true; grid.EnableColumnVirtualization = true;
        grid.RowStyle = rows;
        ScrollViewer.SetCanContentScroll(grid, true);
        VirtualizingPanel.SetIsVirtualizing(grid, true);
        VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(grid, new VirtualizationCacheLength(0));
        foreach (var column in grid.Columns.OfType<DataGridTextColumn>())
            if (!ReferenceEquals(column.ElementStyle, text)) column.ElementStyle = text;
    }
}
