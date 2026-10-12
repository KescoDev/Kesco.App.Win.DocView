using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Navigation remains visually stable while ICommand disables input during a page read.</summary>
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
        hover.Setters.Add(new Setter(Control.BackgroundProperty, SystemColors.ControlLightBrush)); template.Triggers.Add(hover);
        var press = new Trigger { Property = Button.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(Control.BackgroundProperty, SystemColors.ControlDarkBrush)); template.Triggers.Add(press);
        button.Template = template; button.Foreground = SystemColors.ControlTextBrush; button.Opacity = 1;
    }
}
