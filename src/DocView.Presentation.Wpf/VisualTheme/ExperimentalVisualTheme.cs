using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DocView.Presentation.Wpf;

/// <summary>Opt-in appearance for the local MainWindow/LookupWindow experiment. Owns only window resources.</summary>
/// <remarks>DOCVIEW_VISUAL_THEME=light (default), dark or legacy is read once per window. No application-wide
/// styles, commands, persistence, content effects or timers are installed. Child windows opt in independently.</remarks>
internal static class ExperimentalVisualTheme
{
    internal const string Surface = "DocView.Experiment.Surface", Canvas = "DocView.Experiment.Canvas",
        Text = "DocView.Experiment.Text", Border = "DocView.Experiment.Border", Accent = "DocView.Experiment.Accent",
        Hover = "DocView.Experiment.Hover", Pressed = "DocView.Experiment.Pressed", Error = "DocView.Experiment.Error";
    internal static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(ExperimentalVisualTheme), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    internal static readonly DependencyProperty DarkProperty = DependencyProperty.RegisterAttached(
        "Dark", typeof(bool), typeof(ExperimentalVisualTheme), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    internal static readonly DependencyProperty StableProperty = DependencyProperty.RegisterAttached(
        "Stable", typeof(bool), typeof(ExperimentalVisualTheme), new PropertyMetadata(false));
    internal static bool GetEnabled(DependencyObject value) => (bool)value.GetValue(EnabledProperty);
    internal static bool GetDark(DependencyObject value) => (bool)value.GetValue(DarkProperty);

    /// <summary>Installs a finite, window-local Fluent foundation with compact metrics and custom button states.</summary>
    internal static void Install(Window window)
    {
        string? mode = Environment.GetEnvironmentVariable("DOCVIEW_VISUAL_THEME");
        if (string.Equals(mode, "legacy", StringComparison.OrdinalIgnoreCase) || SystemParameters.HighContrast) return;
        bool dark = string.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase);
        window.SetValue(EnabledProperty, true); window.SetValue(DarkProperty, dark);
#pragma warning disable WPF0001 // Local experiment explicitly targets the installed .NET 10 Fluent implementation.
        window.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        window.FontFamily = new FontFamily("Segoe UI"); window.FontSize = 12;
        window.UseLayoutRounding = true; window.SnapsToDevicePixels = true;
        var resources = window.Resources;
        Brush Color(string light, string night)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze(); return brush;
        }
        resources[Surface] = Color("#FFFFFF", "#25282E");
        resources[Canvas] = Color("#F3F5F8", "#1C1F24");
        resources[Text] = Color("#252B36", "#EDF0F5");
        resources[Border] = Color("#D5DBE4", "#454B56");
        resources[Accent] = Color("#2463A8", "#85BBFA");
        resources[Hover] = Color("#E7EFFA", "#343F50");
        resources[Pressed] = Color("#D6E6FA", "#435775");
        resources[Error] = Color("#AF2537", "#FF9BAB");
        resources[DocumentGridPresentation.BorderResource] = resources[Border];
        // Native WPF templates and popups use these keys too; overrides remain confined to this window.
        foreach (var key in new[] { SystemColors.WindowBrushKey, SystemColors.ControlLightLightBrushKey }) resources[key] = resources[Surface];
        foreach (var key in new[] { SystemColors.ControlBrushKey, SystemColors.MenuBrushKey }) resources[key] = resources[Canvas];
        foreach (var key in new[] { SystemColors.ControlTextBrushKey, SystemColors.WindowTextBrushKey, SystemColors.MenuTextBrushKey }) resources[key] = resources[Text];
        resources[SystemColors.ControlDarkBrushKey] = resources[Border];
        resources[SystemColors.HighlightBrushKey] = resources[Pressed];
        resources[SystemColors.HighlightTextBrushKey] = resources[Text];
        resources[SystemColors.InactiveSelectionHighlightBrushKey] = resources[Hover];
        resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = resources[Text];
        window.SetResourceReference(Control.BackgroundProperty, Canvas);
        window.SetResourceReference(Control.ForegroundProperty, Text);
        InstallStyles(window);
    }

    /// <summary>Creates visual settings based on Fluent resources, retaining control behavior and template parts.</summary>
    private static void InstallStyles(Window window)
    {
        Style Style(Type type) => new(type, window.TryFindResource(type) as Style);
        var button = Style(typeof(Button));
        button.Setters.Add(new Setter(Control.TemplateProperty, ButtonTemplate()));
        button.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(Surface)));
        button.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(Text)));
        button.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension(Border)));
        button.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        button.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 3, 8, 3)));
        button.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0d));
        button.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0d));
        window.Resources[typeof(Button)] = button;
        var menu = Style(typeof(Menu));
        menu.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        menu.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
        window.Resources[typeof(Menu)] = menu;
        var menuItem = Style(typeof(MenuItem));
        menuItem.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
        menuItem.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
        window.Resources[typeof(MenuItem)] = menuItem;
        foreach (var type in new[] { typeof(TextBox), typeof(ComboBox), typeof(ListBox), typeof(ListView), typeof(TreeView), typeof(DataGrid) })
        {
            var style = Style(type);
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(Surface)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(Text)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension(Border)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12d));
            style.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
            style.Setters.Add(new Setter(Control.MinWidthProperty, 0d));
            if (type == typeof(TextBox) || type == typeof(ComboBox))
                style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 1, 4, 1)));
            if (type == typeof(DataGrid))
            {
                style.Setters.Add(new Setter(DataGrid.RowHeightProperty, 22d));
                style.Setters.Add(new Setter(DataGrid.ColumnHeaderHeightProperty, 26d));
            }
            window.Resources[type] = style;
        }
        foreach (var type in new[] { typeof(ListBoxItem), typeof(ListViewItem), typeof(TreeViewItem), typeof(DataGridCell), typeof(DataGridColumnHeader) })
        {
            var style = Style(type);
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(3, 1, 3, 1)));
            style.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
            window.Resources[type] = style;
        }
    }

    /// <summary>Uses an independent decorative overlay for hover fades; never animates shared or frozen brushes.</summary>
    internal static ControlTemplate ButtonTemplate()
    {
        var root = new FrameworkElementFactory(typeof(Grid));
        var frame = new FrameworkElementFactory(typeof(Border), "Frame");
        frame.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(4));
        foreach (var property in new[] { System.Windows.Controls.Border.BackgroundProperty, System.Windows.Controls.Border.BorderBrushProperty, System.Windows.Controls.Border.BorderThicknessProperty })
            frame.SetBinding(property, new Binding(property.Name) { RelativeSource = RelativeSource.TemplatedParent });
        root.AppendChild(frame);
        var hover = new FrameworkElementFactory(typeof(Border), "Hover");
        hover.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(4));
        hover.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, Hover);
        hover.SetValue(UIElement.OpacityProperty, 0d); hover.SetValue(UIElement.IsHitTestVisibleProperty, false); root.AppendChild(hover);
        var content = new FrameworkElementFactory(typeof(ContentPresenter), "Caption");
        content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        content.SetBinding(FrameworkElement.MarginProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); root.AppendChild(content);
        var focus = new FrameworkElementFactory(typeof(Border), "Focus");
        focus.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(4));
        focus.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(1));
        focus.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, Accent);
        focus.SetValue(UIElement.IsHitTestVisibleProperty, false); focus.SetValue(UIElement.VisibilityProperty, Visibility.Hidden); root.AppendChild(focus);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
        var over = new MultiTrigger(); over.Conditions.Add(new Condition(UIElement.IsEnabledProperty, true)); over.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
        if (SystemParameters.ClientAreaAnimation)
        {
            over.EnterActions.Add(Fade(1)); over.ExitActions.Add(Fade(0));
        }
        else over.Setters.Add(new Setter(UIElement.OpacityProperty, 1d, "Hover"));
        template.Triggers.Add(over);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(System.Windows.Controls.Border.BackgroundProperty, new DynamicResourceExtension(Pressed), "Hover")); template.Triggers.Add(pressed);
        foreach (var property in new[] { UIElement.IsKeyboardFocusedProperty, Button.IsDefaultedProperty })
        {
            var state = new Trigger { Property = property, Value = true };
            state.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Focus")); template.Triggers.Add(state);
        }
        var disabled = new MultiTrigger(); disabled.Conditions.Add(new Condition(UIElement.IsEnabledProperty, false)); disabled.Conditions.Add(new Condition(StableProperty, false));
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45, "Caption")); template.Triggers.Add(disabled);
        return template;
    }

    private static BeginStoryboard Fade(double target)
    {
        var animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(110));
        Storyboard.SetTargetName(animation, "Hover"); Storyboard.SetTargetProperty(animation, new PropertyPath(UIElement.OpacityProperty));
        var storyboard = new Storyboard(); storyboard.Children.Add(animation);
        return new BeginStoryboard { Storyboard = storyboard, HandoffBehavior = HandoffBehavior.SnapshotAndReplace };
    }

    /// <summary>Explicitly replaces only an identified decorative value in an opted-in surface.</summary>
    internal static void Paint(FrameworkElement element, DependencyProperty property, string key) => element.SetResourceReference(property, key);

    /// <summary>Called from the opted-in main window after its visual composition; keeps shared standalone viewers unchanged.</summary>
    internal static void StyleSurface(Control control)
    {
        Paint(control, System.Windows.Controls.Control.BackgroundProperty, Surface);
        Paint(control, System.Windows.Controls.Control.ForegroundProperty, Text);
        Paint(control, System.Windows.Controls.Control.BorderBrushProperty, Border);
    }
}
