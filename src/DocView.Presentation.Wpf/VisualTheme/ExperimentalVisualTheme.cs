using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DocView.Presentation.Wpf;

/// <summary>Оформление приложения, общее для всех окон WPF; Legacy является значением appsettings по умолчанию.</summary>
/// <remarks>Owns one replaceable resource dictionary, explicit chrome brushes and window typography.
/// Does not rebuild controls, dispatch commands, navigate, decode documents or run polling timers.</remarks>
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
    internal const string FontResource = "DocView.Interface.Font", FontSizeResource = "DocView.Interface.FontSize";

    private static System.Windows.Application? application;
    private static ResourceDictionary? appearanceResources;
    private static readonly Dictionary<Window, WindowAppearance> windows = [];
    private sealed record WindowAppearance(object Font, object Size, object Background, object Foreground);
    internal static DocView.Infrastructure.InterfaceVariant Current { get; private set; }
    internal static DocView.Infrastructure.InterfaceVariant Configured { get; private set; }
    internal static string SettingsPath { get; private set; } = System.IO.Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    /// <summary>Однократно инициализирует до первого окна приложения; локальное значение appsettings по умолчанию Legacy.</summary>
    internal static void Initialize(string? settingsPath = null)
    {
        if (application is not null) return;
        application = System.Windows.Application.Current ?? throw new InvalidOperationException("AppearanceApplicationRequired");
        application.Dispatcher.VerifyAccess();
        if (settingsPath is not null) SettingsPath = System.IO.Path.GetFullPath(settingsPath);
        Current = Configured = DocView.Infrastructure.InterfaceAppearanceSettings.Load(SettingsPath);
        // Сохранено для изолированных визуальных просмотров; обычные запуски используют только локальный файл.
        if (Environment.GetEnvironmentVariable("DOCVIEW_VISUAL_THEME") is { Length: > 0 } preview)
            Current = DocView.Infrastructure.InterfaceAppearanceSettings.Parse(preview);
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(WindowLoaded));
        EventManager.RegisterClassHandler(typeof(ContextMenu), FrameworkElement.LoadedEvent, new RoutedEventHandler(PopupLoaded));
        EventManager.RegisterClassHandler(typeof(ToolTip), FrameworkElement.LoadedEvent, new RoutedEventHandler(PopupLoaded));
        Apply(Current);
    }

    /// <summary>Сохраняет локальное оформление для следующего запуска без изменения текущих документов и окон.</summary>
    /// <remarks>WPF's live Legacy-to-Fluent resource invalidation can throw after a Calendar popup was used.
    /// Never replace the template family on existing controls; apply the persisted choice before creating windows.</remarks>
    internal static async Task SaveAsync(DocView.Infrastructure.InterfaceVariant variant)
    {
        Initialize();
        await Task.Run(() => DocView.Infrastructure.InterfaceAppearanceSettings.Save(SettingsPath, variant));
        Configured = variant;
    }

    private static void WindowLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is not Window window || !ReferenceEquals(sender, args.OriginalSource)) return;
        if (!windows.ContainsKey(window))
        {
            windows.Add(window, new(window.ReadLocalValue(Control.FontFamilyProperty), window.ReadLocalValue(Control.FontSizeProperty),
                window.ReadLocalValue(Control.BackgroundProperty), window.ReadLocalValue(Control.ForegroundProperty)));
            window.Closed += WindowClosed;
        }
        ApplyWindow(window);
        // Позволяем DWM скруглить системную рамку, включая заголовок, без замены оформления WPF
        // и обрезки клиентской области. Малые скругления доступны начиная с Windows 11.
        if (window is not MainWindow && GetEnabled(window) && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            int preference = 3; // DWMWCP_ROUNDSMALL
            if (handle != IntPtr.Zero) _ = DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));
        }
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    private static void WindowClosed(object? sender, EventArgs args)
    {
        if (sender is Window window) { windows.Remove(window); window.Closed -= WindowClosed; }
    }
    private static void PopupLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement element && ReferenceEquals(sender, args.OriginalSource))
        { element.SetValue(EnabledProperty, Current != DocView.Infrastructure.InterfaceVariant.Legacy && !SystemParameters.HighContrast); element.SetValue(DarkProperty, Current == DocView.Infrastructure.InterfaceVariant.Dark); }
    }
    /// <summary>Устанавливает выбранное семейство шаблонов до создания любого окна.</summary>
    private static void Apply(DocView.Infrastructure.InterfaceVariant variant)
    {
        if (application is null) { Initialize(); }
        application!.Dispatcher.VerifyAccess();
        Current = variant;
        if (appearanceResources is not null) application.Resources.MergedDictionaries.Remove(appearanceResources);
        appearanceResources = null;
        var effective = SystemParameters.HighContrast ? DocView.Infrastructure.InterfaceVariant.Legacy : variant;
        InterfaceBrushes.Apply(effective);
        application.Resources[FontResource] = new FontFamily(effective == DocView.Infrastructure.InterfaceVariant.Legacy ? "Microsoft Sans Serif" : "Segoe UI");
        application.Resources[FontSizeResource] = effective == DocView.Infrastructure.InterfaceVariant.Legacy ? 11d : 12d;
#pragma warning disable WPF0001
        application.ThemeMode = effective switch { DocView.Infrastructure.InterfaceVariant.Light => ThemeMode.Light,
            DocView.Infrastructure.InterfaceVariant.Dark => ThemeMode.Dark, _ => ThemeMode.None };
#pragma warning restore WPF0001
        if (effective != DocView.Infrastructure.InterfaceVariant.Legacy)
        {
            var resources = appearanceResources = new ResourceDictionary();
            resources[Surface] = InterfaceBrushes.Window; resources[Canvas] = InterfaceBrushes.Control;
            resources[Text] = InterfaceBrushes.ControlText; resources[Border] = InterfaceBrushes.ControlDark;
            resources[Accent] = InterfaceBrushes.CornflowerBlue; resources[Hover] = InterfaceBrushes.For(SystemColors.ControlLightBrush, "Hover");
            resources[Pressed] = InterfaceBrushes.Highlight; resources[Error] = InterfaceBrushes.DarkRed;
            foreach (var key in new[] { SystemColors.WindowBrushKey, SystemColors.ControlLightLightBrushKey }) resources[key] = resources[Surface];
            foreach (var key in new[] { SystemColors.ControlBrushKey, SystemColors.MenuBrushKey }) resources[key] = resources[Canvas];
            foreach (var key in new[] { SystemColors.ControlTextBrushKey, SystemColors.WindowTextBrushKey, SystemColors.MenuTextBrushKey }) resources[key] = resources[Text];
            resources[SystemColors.ControlDarkBrushKey] = resources[Border];
            resources[SystemColors.HighlightBrushKey] = resources[Pressed]; resources[SystemColors.HighlightTextBrushKey] = resources[Text];
            resources[SystemColors.InactiveSelectionHighlightBrushKey] = resources[Hover]; resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = resources[Text];
            InstallStyles(application, resources);
            application.Resources.MergedDictionaries.Add(resources);
        }
        foreach (var window in windows.Keys.ToArray()) ApplyWindow(window);
    }

    private static void ApplyWindow(Window window)
    {
        bool enabled = Current != DocView.Infrastructure.InterfaceVariant.Legacy && !SystemParameters.HighContrast;
        window.SetValue(EnabledProperty, enabled); window.SetValue(DarkProperty, Current == DocView.Infrastructure.InterfaceVariant.Dark);
        if (enabled)
        {
            window.SetCurrentValue(Control.FontFamilyProperty, new FontFamily("Segoe UI"));
            window.SetCurrentValue(Control.FontSizeProperty, 12d);
            window.SetCurrentValue(Control.BackgroundProperty, InterfaceBrushes.Control);
            window.SetCurrentValue(Control.ForegroundProperty, InterfaceBrushes.ControlText);
        }
        else if (windows.TryGetValue(window, out var original))
        {
            Restore(Control.FontFamilyProperty, original.Font); Restore(Control.FontSizeProperty, original.Size);
            Restore(Control.BackgroundProperty, original.Background); Restore(Control.ForegroundProperty, original.Foreground);
        }
        void Restore(DependencyProperty property, object value)
        {
            if (value == DependencyProperty.UnsetValue) window.ClearValue(property);
            else if (value is FontFamily or double or Brush) window.SetCurrentValue(property, value);
        }
    }
    /// <summary>Создаёт визуальные настройки на основе ресурсов Fluent с сохранением поведения элементов и частей шаблонов.</summary>
    private static void InstallStyles(System.Windows.Application window, ResourceDictionary resources)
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
        resources[typeof(Button)] = button;
        var menu = Style(typeof(Menu));
        menu.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        menu.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
        resources[typeof(Menu)] = menu;
        var menuItem = Style(typeof(MenuItem));
        menuItem.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
        menuItem.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
        resources[typeof(MenuItem)] = menuItem;
        foreach (var type in new[] { typeof(CheckBox), typeof(RadioButton) })
        {
            var style = Style(type);
            style.Setters.Add(new Setter(Control.TemplateProperty, ChoiceTemplate(type)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(Text)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
            style.Setters.Add(new Setter(Control.MinWidthProperty, 0d));
            resources[type] = style;
        }
        foreach (var type in new[] { typeof(DatePicker), typeof(DatePickerTextBox), typeof(ToggleButton) })
        {
            var style = Style(type);
            style.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
            style.Setters.Add(new Setter(Control.MinWidthProperty, 0d));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12d));
            resources[type] = style;
        }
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
            resources[type] = style;
        }
        foreach (var type in new[] { typeof(ListBoxItem), typeof(ListViewItem), typeof(TreeViewItem), typeof(DataGridCell), typeof(DataGridColumnHeader) })
        {
            var style = Style(type);
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(Text)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(3, 1, 3, 1)));
            style.Setters.Add(new Setter(Control.MinHeightProperty, 0d));
            resources[type] = style;
        }
    }

    // Compact source forms have 17–24 DIP rows. Preserve their bounds and ToggleButton semantics.
    private static ControlTemplate ChoiceTemplate(Type type)
    {
        bool radio = type == typeof(RadioButton);
        var root = new FrameworkElementFactory(typeof(DockPanel), "Root");
        root.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var glyph = new FrameworkElementFactory(typeof(Grid));
        glyph.SetValue(FrameworkElement.WidthProperty, 14d); glyph.SetValue(FrameworkElement.HeightProperty, 14d);
        glyph.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        glyph.SetValue(DockPanel.DockProperty, Dock.Left); root.AppendChild(glyph);
        var frame = new FrameworkElementFactory(typeof(Border), "Box");
        frame.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(radio ? 7 : 3));
        frame.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(1));
        frame.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, Border);
        frame.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, Surface); glyph.AppendChild(frame);
        var mark = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "Mark");
        mark.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse(radio ? "M10,7 A3,3 0 1 1 4,7 A3,3 0 1 1 10,7" : "M3,7 L6,10 L11,4"));
        mark.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, Accent);
        mark.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, radio ? 0d : 1.7);
        if (radio) mark.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, Accent);
        mark.SetValue(UIElement.VisibilityProperty, Visibility.Hidden); glyph.AppendChild(mark);
        var mixed = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "Mixed");
        mixed.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M3,7 L11,7"));
        mixed.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, Accent);
        mixed.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 2d);
        mixed.SetValue(UIElement.VisibilityProperty, Visibility.Hidden); glyph.AppendChild(mixed);
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        content.SetValue(FrameworkElement.MarginProperty, new Thickness(5, 0, 0, 0));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); root.AppendChild(content);
        var template = new ControlTemplate(type) { VisualTree = root };
        var selected = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        selected.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Mark"));
        selected.Setters.Add(new Setter(System.Windows.Controls.Border.BorderBrushProperty, new DynamicResourceExtension(Accent), "Box")); template.Triggers.Add(selected);
        var indeterminate = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = null };
        indeterminate.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Mixed")); template.Triggers.Add(indeterminate);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(System.Windows.Controls.Border.BorderBrushProperty, new DynamicResourceExtension(Accent), "Box"));
        focus.Setters.Add(new Setter(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(2), "Box")); template.Triggers.Add(focus);
        var hover = new MultiTrigger(); hover.Conditions.Add(new Condition(UIElement.IsEnabledProperty, true)); hover.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
        hover.Setters.Add(new Setter(System.Windows.Controls.Border.BackgroundProperty, new DynamicResourceExtension(Hover), "Box")); template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .5, "Root")); template.Triggers.Add(disabled);
        return template;
    }

    /// <summary>Использует отдельное декоративное наложение затухания наведения; общие и замороженные кисти не анимирует.</summary>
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

}
