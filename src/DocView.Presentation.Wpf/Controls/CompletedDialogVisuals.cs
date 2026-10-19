using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Globalization;

namespace DocView.Presentation.Wpf;

/// <summary>Явные средства компоновки диалогов каталога, папок и поиска.</summary>
/// <remarks>No implicit styles, handlers, model writes or lifetime work. Heights are device-independent;
/// WPF owns native DPI scaling. Full text is taken only from an already displayed authorized caption.</remarks>
internal static class CompletedDialogVisuals
{
    private static readonly IValueConverter CaptionTooltip = new CaptionTooltipConverter();
    private static readonly DataTemplate TooltipContent = TooltipTemplate();

    /// <summary>Строит повторно используемый шаблон переноса с ограниченной прокручиваемой текстовой областью.</summary>
    /// <remarks>The default string tooltip clips a long caption into one monitor-wide line. This template
    /// retains the authorized text without changing the ordinary hover delay/duration or command focus.</remarks>
    private static DataTemplate TooltipTemplate()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        text.SetValue(FrameworkElement.MaxWidthProperty, 560d);
        text.SetBinding(TextBlock.TextProperty, new Binding());
        var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
        scroll.SetValue(FrameworkElement.MaxHeightProperty, 400d);
        scroll.SetValue(UIElement.FocusableProperty, false);
        scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        scroll.AppendChild(text);
        return new DataTemplate { VisualTree = scroll };
    }
    /// <summary>Ограничивает существующее сообщение, чтобы оно не занимало список и нижнюю панель; полный текст сохраняется во всплывающей подсказке.</summary>
    internal static void BoundedText(TextBlock text, double maximumHeight = 42)
    {
        text.MaxHeight = maximumHeight;
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self, Converter = CaptionTooltip });
    }

    /// <summary>Оставляет длинное подтверждение полностью читаемым без смещения кнопок ответа.</summary>
    internal static ScrollViewer Prompt(TextBlock text, double maximumHeight = 260) => new()
    {
        Content = text,
        MaxHeight = maximumHeight,
        Focusable = false,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    /// <summary>Сохраняет полное название строки независимо от горизонтальной прокрутки и ограниченного отрывка ячейки.</summary>
    internal static void FullCaption(Style containerStyle, string captionPath) =>
        containerStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(captionPath) { Converter = CaptionTooltip }));

    /// <summary>Добавляет подсказки названий без изменения существующих шаблона элемента, источника и виртуализации.</summary>
    internal static void RowCaptions(ListBox list, string captionPath)
    {
        var style = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
        FullCaption(style, captionPath);
        list.ItemContainerStyle = style;
    }

    /// <summary>Ограничивает шаблоны элементов с переносом видимой областью, сохраняя виртуализированную вертикальную прокрутку.</summary>
    internal static void WrapRows(ListBox list)
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        // Одна строка с переносами может быть выше области просмотра. Пиксельная прокрутка открывает её
        // последнюю строку, тогда как поэлементная может считать всю строку уже видимой.
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        var style = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        list.ItemContainerStyle = style;
    }

    /// <summary>Ограниченный перенос названия таблицы только для чтения без замены существующей текстовой привязки столбца.</summary>
    internal static Style CaptionCell(string captionPath)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 42d));
        FullCaption(style, captionPath);
        return style;
    }

    /// <summary>Создаёт всплывающий элемент для каждого созданного названия; состояние размещения между виртуализированными строками не разделяет.</summary>
    private sealed class CaptionTooltipConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is string { Length: > 0 } caption ?
            new ToolTip { Content = caption, MaxWidth = 600, ContentTemplate = TooltipContent } : DependencyProperty.UnsetValue;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
