using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

internal static partial class Program
{
    // Exact shown product visual tree only. No private fields, UIA input, measurement,
    // layout forcing, handle creation, metadata demand or editor command is performed.
    private static void WritePublicVisualGeometry(Window window, string path, object modelFacts, bool beforeReadiness = true)
    {
        var wanted = new HashSet<string>(StringComparer.Ordinal)
        {
            "Output.Images", "Output.Tabs", "Editor.Surface", "Editor.OutputToolbar", "Editor.ViewToolbar",
            "Editor.PageScroll", "Editor.Page", "Editor.ThumbnailSplitter", "Editor.ShowThumbnails", "Editor.PageNumber", "Editor.Status",
            "Editor.OutputName", "Editor.Format", "Editor.Color", "Editor.AnnotationOutput", "Editor.StampOutput", "Editor.Apply", "Editor.ZoomMode"
        };
        var tree = Descendants(window).OfType<FrameworkElement>().Take(4097).ToArray();
        if (tree.Length > 4096) throw new InvalidOperationException("Read-only diagnostic visual-tree budget exceeded.");
        var selected = tree.Where(element => wanted.Contains(AutomationProperties.GetAutomationId(element)) || element is TabPanel or TabItem
            || element.GetType().Name == "OutputEditorLayout"
            || element is Grid grid && grid.ColumnDefinitions.Count == 3
            || VisualTreeHelper.GetParent(element) is Grid parentGrid && parentGrid.ColumnDefinitions.Count == 3).ToArray();
        var retained = new HashSet<FrameworkElement> { window };
        foreach (var selectedElement in selected)
        {
            DependencyObject? current = selectedElement;
            for (int depth = 0; current is not null && depth < 32; depth++, current = VisualTreeHelper.GetParent(current))
            {
                if (current is FrameworkElement element) retained.Add(element);
                if (ReferenceEquals(current, window)) break;
            }
        }
        if (retained.Count > 256) throw new InvalidOperationException("Read-only diagnostic ancestor budget exceeded.");
        var ordered = tree.Where(retained.Contains).ToArray();
        var indices = ordered.Select((element, index) => (element, index)).ToDictionary(pair => pair.element, pair => pair.index);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, new
        {
            Status = "NOT_READY_PUBLIC_LAYOUT_OBSERVATION", ReadyChecksPassed = false, BehaviorAcceptance = false, VisualAcceptance = false,
            Pid = Environment.ProcessId, WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(), ObservedUtc = DateTimeOffset.UtcNow,
            RootAutomationId = AutomationProperties.GetAutomationId(window), NormalApplicationComposition = false, LegacyBaseline = false,
            ActualProductVisualTree = true, PublicGettersOnly = true, BeforeExistingStrongReadinessAwait = beforeReadiness,
            Focus = System.Windows.Input.Keyboard.FocusedElement is DependencyObject focused ? new
            {
                ElementType = focused.GetType().FullName, AutomationId = AutomationProperties.GetAutomationId(focused),
                IsInsideObservedWindow = Window.GetWindow(focused) == window,
                IsVisible = focused is UIElement focusedUi && focusedUi.IsVisible
            } : null,
            Scope = beforeReadiness
                ? "One admitted PageCount1000 scene before strong readiness. No ready/deadline changes; geometry is evidence, not PASS."
                : "Fixed diagnostic resize after initial strong readiness and dispatcher idle; current geometry/model getters only. No fresh readiness or behavioral/visual acceptance claim.",
            Model = modelFacts,
            MatchedIds = selected.Select(element => AutomationProperties.GetAutomationId(element)).ToArray(),
            Nodes = ordered.Select(element => new
            {
                Index = indices[element], VisualType = element.GetType().FullName, AutomationId = AutomationProperties.GetAutomationId(element),
                element.IsKeyboardFocused, element.IsKeyboardFocusWithin,
                ParentIndex = GeometryParentIndex(element, indices), element.IsLoaded, element.IsVisible, Visibility = element.Visibility.ToString(),
                element.IsMeasureValid, element.IsArrangeValid, element.ClipToBounds,
                ActualWidth = GeometryNumber(element.ActualWidth), ActualHeight = GeometryNumber(element.ActualHeight),
                DesiredWidth = GeometryNumber(element.DesiredSize.Width), DesiredHeight = GeometryNumber(element.DesiredSize.Height),
                RenderWidth = GeometryNumber(element.RenderSize.Width), RenderHeight = GeometryNumber(element.RenderSize.Height),
                Width = GeometryLimit(element.Width), Height = GeometryLimit(element.Height),
                MinWidth = GeometryNumber(element.MinWidth), MinHeight = GeometryNumber(element.MinHeight),
                MaxWidth = GeometryLimit(element.MaxWidth), MaxHeight = GeometryLimit(element.MaxHeight),
                Margin = GeometryThickness(element.Margin),
                Padding = element is Control control ? GeometryThickness(control.Padding) : element is Border borderPadding ? GeometryThickness(borderPadding.Padding) : null,
                BorderThickness = element is Control borderControl ? GeometryThickness(borderControl.BorderThickness) : element is Border border ? GeometryThickness(border.BorderThickness) : null,
                LayoutSlot = GeometryRect(LayoutInformation.GetLayoutSlot(element)),
                Columns = element is Grid grid ? grid.ColumnDefinitions.Select(column => new
                {
                    WidthValue = GeometryNumber(column.Width.Value), WidthUnit = column.Width.GridUnitType.ToString(),
                    MinWidth = GeometryNumber(column.MinWidth), MaxWidth = GeometryLimit(column.MaxWidth), ActualWidth = GeometryNumber(column.ActualWidth)
                }).ToArray() : null,
                Rows = element is Grid rowGrid ? rowGrid.RowDefinitions.Select(row => new
                {
                    HeightValue = GeometryNumber(row.Height.Value), HeightUnit = row.Height.GridUnitType.ToString(),
                    MinHeight = GeometryNumber(row.MinHeight), MaxHeight = GeometryLimit(row.MaxHeight), ActualHeight = GeometryNumber(row.ActualHeight)
                }).ToArray() : null,
                Scroll = element is ScrollViewer scroll ? new
                {
                    ViewportWidth = GeometryNumber(scroll.ViewportWidth), ViewportHeight = GeometryNumber(scroll.ViewportHeight),
                    ExtentWidth = GeometryNumber(scroll.ExtentWidth), ExtentHeight = GeometryNumber(scroll.ExtentHeight),
                    ComputedHorizontalScrollBarVisibility = scroll.ComputedHorizontalScrollBarVisibility.ToString(),
                    ComputedVerticalScrollBarVisibility = scroll.ComputedVerticalScrollBarVisibility.ToString()
                } : null
            }).ToArray()
        }, new JsonSerializerOptions { WriteIndented = true });
    }
    private static int? GeometryParentIndex(FrameworkElement element, IReadOnlyDictionary<FrameworkElement, int> indices)
    {
        for (DependencyObject? current = VisualTreeHelper.GetParent(element); current is not null; current = VisualTreeHelper.GetParent(current))
            if (current is FrameworkElement parent && indices.TryGetValue(parent, out int index)) return index;
        return null;
    }
    private static double? GeometryNumber(double value) => double.IsFinite(value) ? value : null;
    private static string GeometryLimit(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
    private static object GeometryThickness(Thickness thickness) => new { Left = GeometryNumber(thickness.Left), Top = GeometryNumber(thickness.Top), Right = GeometryNumber(thickness.Right), Bottom = GeometryNumber(thickness.Bottom) };
    private static object GeometryRect(Rect rectangle) => new { X = GeometryNumber(rectangle.X), Y = GeometryNumber(rectangle.Y), Width = GeometryNumber(rectangle.Width), Height = GeometryNumber(rectangle.Height), rectangle.IsEmpty };
}
