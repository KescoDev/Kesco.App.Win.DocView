using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Ячейка прочтения только для чтения со значком флажка и доступным статусом, а не редактируемым переключателем.</summary>
internal static class ArchiveReadStateColumn
{
    internal static DataGridColumn Create()
    {
        // Состояние только для чтения не использует ToggleButton.IsChecked. WPF синхронно вызывает
        // событие переключения при передаче отсоединённой или повторно используемой привязки,
        // повторно входя в генератор строк до окончания сброса страницы.
        var status = new FrameworkElementFactory(typeof(TextBlock));
        status.SetValue(TextBlock.FontFamilyProperty, new System.Windows.Media.FontFamily("Segoe UI Symbol"));
        status.SetValue(TextBlock.FontSizeProperty, 16d);
        status.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        status.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(ArchiveDocumentRow.IsRead)) { Converter = new ReadStateConverter(false) });
        status.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(ArchiveDocumentRow.IsRead)) { Converter = new ReadStateConverter(true) });
        status.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(ArchiveDocumentRow.IsRead)) { Converter = new ReadStateConverter(true) });
        return new DataGridTemplateColumn { Header = "Прочитан", SortMemberPath = nameof(DocView.Domain.DocumentSortField.IsRead),
            Width = 65, CellTemplate = new DataTemplate { VisualTree = status }, IsReadOnly = true };
    }

    private sealed class ReadStateConverter(bool caption) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool read ? caption ? read ? "Прочитан" : "Не прочитан" : read ? "☑" : "☐" : "";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
