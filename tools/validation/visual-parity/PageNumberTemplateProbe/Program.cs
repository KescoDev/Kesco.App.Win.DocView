using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DocView.Presentation.Wpf;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        try { return Run(); }
        catch (Exception error) { Console.Error.WriteLine(error.GetType().Name + ": " + error.Message); return 1; }
    }
    private static int Run()
    {
        const string qa = @"C:\Dev\StandRecovery-2026-10-27\a66-final-92952bb863044a559c55d2c8a9d93e3e";
        string output = Path.Combine(qa, "page-number-headless-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var assembly = typeof(ImageOutputWindow).Assembly;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        string settings = Path.Combine(output, "theme.json"); File.WriteAllText(settings, "{\"UserInterface\":{\"Variant\":\"Legacy\"}}");
        assembly.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme", true)!.GetMethod("Initialize", flags)!.Invoke(null, [settings]);
        var chromeType = assembly.GetType("DocView.Presentation.Wpf.OutputEditorChrome", true)!;
        var cases = new List<object>();
        foreach (double simulatedDpi in new[] { 1d })
        foreach (int count in new[] { 0, 1, 119, 1000 })
        {
            var chrome = Activator.CreateInstance(chromeType, flags, null, new object?[] { null }, null)!;
            var toolbar = (ToolBar)chromeType.GetProperty("View", flags)!.GetValue(chrome)!;
            var combo = (ComboBox)chromeType.GetMethod("Control", flags)!.MakeGenericMethod(typeof(ComboBox)).Invoke(chrome, ["Editor.PageNumber"])!;
            var root = new Grid { Width = 800, Height = 100, UseLayoutRounding = true };
            VisualTreeHelper.SetRootDpi(root, new DpiScale(simulatedDpi, simulatedDpi));
            root.SetValue(Control.FontFamilyProperty, new FontFamily("Microsoft Sans Serif")); root.SetValue(Control.FontSizeProperty, 11d);
            root.Children.Add(toolbar); combo.ItemsSource = Enumerable.Range(1, count).ToArray(); combo.SelectedIndex = count - 1;
            combo.Text = count == 0 ? "" : count.ToString(CultureInfo.InvariantCulture); combo.Width = 22;
            Layout(root);
            cases.Add(new { Count = count, SimulatedRootDpi = simulatedDpi, Stage = "Compressed22", Parts = Facts(combo) });
            combo.Width = double.NaN; Layout(root);
            double intrinsicWidth = combo.ActualWidth;
            cases.Add(new { Count = count, SimulatedRootDpi = simulatedDpi, Stage = "IntrinsicAuto", Parts = Facts(combo) });
            combo.Width = 22; Layout(root);
            string originalText = combo.Text; int originalSelection = combo.SelectedIndex;
            var measured = OutputPageNumberWidth.Measure(combo, count);
            if (combo.Text != originalText || combo.SelectedIndex != originalSelection || combo.Width != 22) throw new InvalidOperationException("Measurement mutated the real selector.");
            combo.Width = measured.RequiredWidth; Layout(root);
            var input = (TextBox)combo.Template.FindName("PART_EditableTextBox", combo);
            var host = (ScrollViewer)input.Template.FindName("PART_ContentHost", input);
            var actualViewport = (FrameworkElement)host.Content;
            double textWidth = new FormattedText(combo.Text, CultureInfo.GetCultureInfo(combo.Language.IetfLanguageTag), input.FlowDirection,
                new Typeface(input.FontFamily, input.FontStyle, input.FontWeight, input.FontStretch), input.FontSize,
                input.Foreground, VisualTreeHelper.GetDpi(input).PixelsPerDip).WidthIncludingTrailingWhitespace;
            if (count == 0 && combo.Width != 20 || count > 0 && (measured.UsedSourceMinimumFallback || actualViewport.ActualWidth + .01 < textWidth))
                throw new InvalidOperationException("Actual text viewport clips the ordinal " + count);
            var repeated = OutputPageNumberWidth.Measure(combo, count);
            if (Math.Abs(repeated.RequiredWidth - measured.RequiredWidth) > .01) throw new InvalidOperationException("Sizing did not converge after one actual layout.");
            if (Math.Abs(VisualTreeHelper.GetDpi(input).DpiScaleX - simulatedDpi) > .01) throw new InvalidOperationException("Simulated root DPI did not reach actual template.");
            cases.Add(new { Count = count, SimulatedRootDpi = simulatedDpi, Stage = "CorrectedMeasured", Measurement = measured, TextWidth = textWidth,
                ActualViewport = actualViewport.ActualWidth, HorizontalOffset = host.HorizontalOffset, Parts = Facts(combo) });
            root.Width = 100; Layout(root);
            if (!ToolBar.GetIsOverflowItem(combo)) throw new InvalidOperationException("Page selector no longer participates in narrow toolbar overflow.");
            cases.Add(new { Count = count, SimulatedRootDpi = simulatedDpi, Stage = "NarrowOverflow", Overflow = ToolBar.GetIsOverflowItem(combo), Parts = Facts(combo) });
            if (count > 0)
            {
                root.Width = 800; Layout(root);
                input.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = new FrameworkElementFactory(typeof(Border)) };
                input.ApplyTemplate(); Layout(root);
                double widthBeforeFallback = combo.Width;
                var fallback = OutputPageNumberWidth.Measure(combo, count);
                if (!fallback.UsedSourceMinimumFallback || !double.IsFinite(fallback.RequiredWidth) || fallback.RequiredWidth < intrinsicWidth || fallback.RequiredWidth < widthBeforeFallback ||
                    combo.Width != widthBeforeFallback || combo.Text != originalText || combo.SelectedIndex != originalSelection)
                    throw new InvalidOperationException("Missing-content fallback was not finite, source-based and passive.");
                cases.Add(new { Count = count, SimulatedRootDpi = simulatedDpi, Stage = "MissingContentPartFallback", Measurement = fallback });
            }
        }
        File.WriteAllText(Path.Combine(output, "template-facts.json"), JsonSerializer.Serialize(new
        { Headless = true, PhysicalDpiAcceptance = false, AssertionsPassed = true, ProductAssembly = assembly.Location, Cases = cases }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(output); return 0;
    }
    private static void Layout(FrameworkElement root)
    { root.Measure(new Size(root.Width, 100)); root.Arrange(new Rect(0, 0, root.Width, 100)); root.UpdateLayout(); }
    private static object[] Facts(DependencyObject root) => Descendants(root).OfType<FrameworkElement>().Select(element => (object)new
    {
        Type = element.GetType().Name, element.Name, element.ActualWidth, element.ActualHeight,
        Width = element.Width.ToString(CultureInfo.InvariantCulture), element.MinWidth, MaxWidth = element.MaxWidth.ToString(CultureInfo.InvariantCulture), element.DesiredSize, element.Margin,
        Clip = element.Clip?.Bounds.ToString(), LayoutClip = LayoutInformation.GetLayoutClip(element)?.Bounds.ToString(),
        Text = (element as TextBox)?.Text, Padding = (element as Control)?.Padding.ToString(),
        HorizontalAlignment = element.HorizontalAlignment.ToString(),
        Columns = element is Grid grid ? grid.ColumnDefinitions.Select(col => new { Width = col.Width.ToString(), col.ActualWidth, col.MinWidth }).ToArray() : null
    }).ToArray();
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { yield return root; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child; }
}
