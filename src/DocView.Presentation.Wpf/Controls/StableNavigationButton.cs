using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Навигация остаётся визуально стабильной, пока ICommand запрещает ввод во время чтения страницы.</summary>
internal static class StableNavigationButton
{
    internal static void Apply(Button button)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        foreach (var property in new[] { Border.BackgroundProperty, Border.BorderBrushProperty, Border.BorderThicknessProperty, Border.PaddingProperty })
            border.SetBinding(property, new Binding(property.Name) { RelativeSource = RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.ContentSourceProperty, "Content"); content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); border.AppendChild(content);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new MultiTrigger(); hover.Conditions.Add(new Condition(UIElement.IsEnabledProperty, true)); hover.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
        hover.Setters.Add(new Setter(Control.BackgroundProperty, InterfaceBrushes.ControlLight)); template.Triggers.Add(hover);
        var press = new Trigger { Property = Button.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(Control.BackgroundProperty, InterfaceBrushes.ControlDark)); template.Triggers.Add(press);
        button.SetValue(ExperimentalVisualTheme.StableProperty, true);
        button.SetBinding(Control.TemplateProperty, new Binding { Path = new PropertyPath(ExperimentalVisualTheme.EnabledProperty),
            RelativeSource = RelativeSource.Self, Converter = new Appearance(template) });
        button.Foreground = InterfaceBrushes.ControlText; button.Opacity = 1;
    }
    private sealed class Appearance(ControlTemplate legacy) : IValueConverter
    {
        private ControlTemplate? modern;
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is true ? modern ??= ExperimentalVisualTheme.ButtonTemplate() : legacy;
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}
