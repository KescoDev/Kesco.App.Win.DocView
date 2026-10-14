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
        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(FrameworkElement.WidthProperty, 76d); panel.SetValue(FrameworkElement.HeightProperty, 38d);
        panel.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(DocumentVariantChoice.Caption)));
        var image = new FrameworkElementFactory(typeof(Image));
        image.SetValue(FrameworkElement.WidthProperty, 16d); image.SetValue(FrameworkElement.HeightProperty, 16d);
        image.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 2));
        var icon = new MultiBinding { Converter = new Icon() };
        icon.Bindings.Add(new Binding("."));
        icon.Bindings.Add(new Binding { Path = new PropertyPath(ExperimentalVisualTheme.EnabledProperty), RelativeSource = RelativeSource.Self });
        icon.Bindings.Add(new Binding { Path = new PropertyPath(ExperimentalVisualTheme.DarkProperty), RelativeSource = RelativeSource.Self });
        image.SetBinding(Image.SourceProperty, icon); panel.AppendChild(image);
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(".") { Converter = new Caption() });
        text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(DocumentVariantChoice.Caption)));
        text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.NoWrap);
        text.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
        text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); panel.AppendChild(text);
        return new DataTemplate { VisualTree = panel };
    }
    private sealed class Icon : IMultiValueConverter
    {
        private static readonly Dictionary<int, BitmapImage> sources = [];
        public object Convert(object[] values, Type target, object parameter, CultureInfo culture)
        {
            if (values[0] is not DocumentVariantChoice choice) return Binding.DoNothing;
            int index = VariantPresentation57.Icon(choice);
            if (values[1] is true) return ExperimentalIcons.Variant(index, values[2] is true);
            if (!sources.TryGetValue(index, out var source))
            {
                source = new BitmapImage(new Uri($"pack://application:,,,/DocView.Presentation.Wpf;component/Assets/Icons/variant-{index:00}.png"));
                source.Freeze(); sources.Add(index, source);
            }
            return source;
        }
        public object[] ConvertBack(object value, Type[] target, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    private sealed class Caption : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) => value is DocumentVariantChoice choice ? VariantPresentation57.Caption(choice) : "";
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
