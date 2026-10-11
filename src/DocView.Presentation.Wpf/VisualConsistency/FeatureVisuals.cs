using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Globalization;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit visual layout for the feature dialogs, without model, command or lifetime changes.</summary>
internal static class FeatureVisuals
{
    /// <summary>Retains the existing feature action handler while applying the source dialog action size.</summary>
    internal static Button Button(string caption, string id, Func<Task> action)
    {
        var button = FeatureUi.Button(caption, id, action);
        button.Content = CommandIcons.Content(id, caption);
        AutomationProperties.SetName(button, caption);
        DesktopLanguagePresentation.Mark(button, AutomationProperties.NameProperty);
        LegacyParityVisuals.ActionButton(button);
        if (id is "B15.Format.b" or "B15.Format.i" or "B15.Format.u") CommandIcons.Toolbar(button, id, caption);
        return button;
    }
    /// <summary>Explicit source-caption grid; provider-generated headings must use the original factory.</summary>
    internal static DataGrid SourceGrid(string id, params (string Caption, string Property)[] columns)
    {
        var grid = FeatureUi.Grid(id, columns);
        foreach (var column in grid.Columns) DesktopLanguagePresentation.Mark(column, DataGridColumn.HeaderProperty);
        return grid;
    }
    /// <summary>Associates the existing visible field caption with its input for UI Automation without changing layout or bindings.</summary>
    internal static FrameworkElement AccessibleRow(string label, FrameworkElement input)
    {
        var row = (DockPanel)FeatureUi.Row(label, input);
        AutomationProperties.SetLabeledBy(input, (TextBlock)row.Children[0]);
        AutomationProperties.SetName(input, label.TrimEnd(':'));
        DesktopLanguagePresentation.Mark((TextBlock)row.Children[0], TextBlock.TextProperty);
        DesktopLanguagePresentation.Mark(input, AutomationProperties.NameProperty);
        return row;
    }
    /// <summary>Keeps long explanatory text bounded and reachable by keyboard instead of relying on a tooltip.</summary>
    internal static ScrollViewer ReadableMessage(TextBlock text)
    {
        var scroll = new ScrollViewer
        {
            Content = text,
            MaxHeight = 64,
            Focusable = true,
            IsTabStop = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        AutomationProperties.SetName(scroll, text.Text);
        return scroll;
    }
    /// <summary>Shows the original Russian print choices while retaining the existing typed selection binding.</summary>
    internal static ComboBox PrintChoice(ComboBox choice)
    {
        var caption = new FrameworkElementFactory(typeof(TextBlock));
        caption.SetBinding(TextBlock.TextProperty, new Binding(".") { Converter = new PrintCaption() });
        caption.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        choice.ItemTemplate = new DataTemplate { VisualTree = caption };
        return choice;
    }

    private sealed class PrintCaption : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            object caption = value switch
        {
            PrintOrientation.Auto => "Автоматическая",
            PrintOrientation.Portrait => "Книжная",
            PrintOrientation.Landscape => "Альбомная",
            PrintScale.Original => "Исходный размер",
            PrintScale.Fit => "Вписать в страницу",
            _ => DependencyProperty.UnsetValue
            };
            return caption is string source ? UiTextCatalog.Translate(source, culture.TwoLetterISOLanguageName) : caption;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>Keeps a settings pane reachable when the owner shrinks; content retains its bindings and enabled state.</summary>
    internal static ScrollViewer Settings(FrameworkElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        Focusable = false
    };

    /// <summary>Prevents long column headings from being silently cut off in narrow feature lists.</summary>
    /// <remarks>Only header presentation and a scrollable minimum width change; row virtualization is retained.</remarks>
    internal static void Headers(DataGrid grid)
    {
        grid.ColumnHeaderStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), grid.ColumnHeaderStyle)
        {
            Setters =
            {
                new Setter(ContentControl.ContentTemplateProperty, LegacyParityVisuals.WrappedCaption()),
                new Setter(Control.PaddingProperty, new Thickness(4)),
                new Setter(FrameworkElement.MinWidthProperty, 72d)
            }
        };
        grid.MinColumnWidth = 80;
    }
}
