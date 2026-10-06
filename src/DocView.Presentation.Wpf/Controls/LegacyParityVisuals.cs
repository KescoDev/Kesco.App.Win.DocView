using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Local visual primitives for the assigned Catalog/Folders/Search and main-shell visual batches.</summary>
/// <remarks>Explicit calls affect only the supplied view/control. There are no implicit styles, resource changes,
/// input handlers or controller side effects. The source 8.25-point dialog font is 11 WPF device-independent units;
/// OS DPI scaling remains WPF-owned. These helpers never change commands, focus, binding or lifetime ownership.</remarks>
internal static class LegacyParityVisuals
{
    /// <summary>Applies the source dialog typography and system control background to one assigned window.</summary>
    internal static void Dialog(Window window)
    {
        window.FontFamily = new FontFamily("Microsoft Sans Serif");
        window.FontSize = 11;
        window.Background = SystemColors.ControlBrush;
    }

    /// <summary>Keeps existing caption bindings while allowing long captions to occupy multiple visible lines.</summary>
    internal static DataTemplate WrappedCaption()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding("."));
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        return new DataTemplate { VisualTree = text };
    }
}
