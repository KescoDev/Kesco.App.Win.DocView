using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocView.Presentation.Wpf;

/// <summary>Shared Work/Found/SavedQuery text presentation, without replacing profiles or granting row capabilities.</summary>
internal static class DocumentGridPresentation
{
    private static readonly Style text = Create();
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
        foreach (var column in grid.Columns.OfType<DataGridTextColumn>())
            if (!ReferenceEquals(column.ElementStyle, text)) column.ElementStyle = text;
    }
}
