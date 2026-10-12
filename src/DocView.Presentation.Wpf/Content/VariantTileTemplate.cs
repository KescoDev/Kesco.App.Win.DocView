using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal static class VariantTileTemplate
{
    internal static DataTemplate Create()
    {
        var panel = new FrameworkElementFactory(typeof(DockPanel));
        panel.SetValue(FrameworkElement.WidthProperty, 175d); panel.SetValue(FrameworkElement.HeightProperty, 36d);
        var image = new FrameworkElementFactory(typeof(Image));
        image.SetValue(FrameworkElement.WidthProperty, 16d); image.SetValue(FrameworkElement.HeightProperty, 16d);
        image.SetValue(FrameworkElement.MarginProperty, new Thickness(3, 0, 6, 0));
        image.SetBinding(Image.SourceProperty, new Binding(".") { Converter = new Icon() }); panel.AppendChild(image);
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(DocumentVariantChoice.Caption)));
        text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(DocumentVariantChoice.Caption)));
        text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); panel.AppendChild(text);
        return new DataTemplate { VisualTree = panel };
    }
    private sealed class Icon : IValueConverter
    {
        private static readonly Dictionary<int, BitmapImage> sources = [];
        public object Convert(object value, Type target, object parameter, CultureInfo culture)
        {
            if (value is not DocumentVariantChoice choice) return Binding.DoNothing;
            var variant = choice.Variant;
            int index = variant.Image is not { } image ? 8 : (variant.IsMain ? 1 : 0) +
                (image.HasOriginal ? 2 : 0) + (image.IsPrinted ? 4 : 0);
            if (!sources.TryGetValue(index, out var source))
            {
                source = new BitmapImage(new Uri($"pack://application:,,,/DocView.Presentation.Wpf;component/Assets/Icons/variant-{index:00}.png"));
                source.Freeze(); sources.Add(index, source);
            }
            return source;
        }
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
