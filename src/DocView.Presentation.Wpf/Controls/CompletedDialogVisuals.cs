using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit layout aids reserved for the completed Catalog/Folder/Search dialog batch.</summary>
/// <remarks>No implicit styles, handlers, model writes or lifetime work. Heights are device-independent;
/// WPF owns native DPI scaling. Full text is taken only from an already displayed authorized caption.</remarks>
internal static class CompletedDialogVisuals
{
    /// <summary>Bounds an existing message so it cannot consume the list or footer; retains its full tooltip text.</summary>
    internal static void BoundedText(TextBlock text, double maximumHeight = 42)
    {
        text.MaxHeight = maximumHeight;
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self });
    }

    /// <summary>Lets a potentially long confirmation remain fully readable without displacing its response buttons.</summary>
    internal static ScrollViewer Prompt(TextBlock text, double maximumHeight = 260) => new()
    {
        Content = text,
        MaxHeight = maximumHeight,
        Focusable = false,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    /// <summary>Retains a full row caption independently of the horizontal scrolling or bounded cell excerpt.</summary>
    internal static void FullCaption(Style containerStyle, string captionPath) =>
        containerStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(captionPath)));

    /// <summary>Adds caption tooltips without changing an existing item template, item source or virtualization.</summary>
    internal static void RowCaptions(ListBox list, string captionPath)
    {
        var style = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
        FullCaption(style, captionPath);
        list.ItemContainerStyle = style;
    }

    /// <summary>Constrains wrapped item templates to the viewport while retaining virtualized vertical scrolling.</summary>
    internal static void WrapRows(ListBox list)
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        // A single wrapped row may exceed the viewport. Pixel scrolling exposes its
        // last line while item scrolling can consider that entire row already visible.
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        var style = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        list.ItemContainerStyle = style;
    }

    /// <summary>Bounded wrapping for a read-only grid caption; does not replace the column's existing text binding.</summary>
    internal static Style CaptionCell(string captionPath)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 42d));
        FullCaption(style, captionPath);
        return style;
    }
}
