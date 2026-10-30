using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

internal static partial class Program
{
    private static async Task ObserveSearchConditionsRequestsAsync(Window window, string output, string state, CancellationToken token)
    {
        for (int sample = 1; sample <= 3; sample++)
        {
            string request = Path.Combine(output, $"observe-search-layout-{sample}.request.json");
            string receipt = Path.Combine(output, $"observe-search-layout-{sample}.json");
            if (!File.Exists(request) || File.Exists(receipt)) continue;
            token.ThrowIfCancellationRequested();
            using var process = Process.GetCurrentProcess();
            long hwnd = new WindowInteropHelper(window).Handle.ToInt64(); // Existing handle getter only.
            if (!Path.GetFullPath(output).StartsWith(@"C:\Dev\StandRecovery-", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(output) != "view" ||
                window.GetType().FullName != "DocView.Presentation.Wpf.SourceSearchWindow" || AutomationProperties.GetAutomationId(window) != "Found.Window" ||
                !window.IsVisible || hwnd == 0 || state is not ("Empty" or "Filled" or "LongTitle") || new FileInfo(request).Length > 16384)
                throw new InvalidOperationException("Only the exact existing owned Search view admits bounded getter observation.");
            using var document = JsonDocument.Parse(File.ReadAllText(request)); var r = document.RootElement;
            string[] keys = ["SchemaVersion", "Purpose", "RootCreatedProcess", "Pid", "WindowHandle", "ProcessStartedUtc", "ExpectedRootAutomationId", "FixtureMode", "State", "Sample", "CreatedUtc"];
            if (r.EnumerateObject().Count() != keys.Length || r.EnumerateObject().Any(property => !keys.Contains(property.Name)) ||
                r.GetProperty("SchemaVersion").GetInt32() != 1 || r.GetProperty("Purpose").GetString() != "A66_OWNED_SEARCH_PUBLIC_LAYOUT_OBSERVATION" ||
                !r.GetProperty("RootCreatedProcess").GetBoolean() || r.GetProperty("Pid").GetInt32() != process.Id || r.GetProperty("WindowHandle").GetInt64() != hwnd ||
                r.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != process.StartTime.ToUniversalTime() ||
                r.GetProperty("ExpectedRootAutomationId").GetString() != "Found.Window" || r.GetProperty("FixtureMode").GetString() != "SearchInitial" ||
                r.GetProperty("State").GetString() != state || r.GetProperty("Sample").GetInt32() != sample)
                throw new InvalidOperationException("Fixed getter request ownership/PID/start/HWND/state mismatch; no arbitrary selector or action.");
            var age = DateTime.UtcNow - r.GetProperty("CreatedUtc").GetDateTime().ToUniversalTime();
            if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60)) throw new InvalidOperationException("Fresh60s getter request required.");
            string jobFile = Path.Combine(Path.GetDirectoryName(output)!, "supervisor", "owner.json");
            if (new FileInfo(jobFile).Length > 65536) throw new InvalidOperationException("Owned job receipt exceeded bound.");
            using var jobDocument = JsonDocument.Parse(File.ReadAllText(jobFile)); var job = jobDocument.RootElement;
            if (job.GetProperty("Purpose").GetString() != "A66_ROOT_OWNED_FIXTURE_TREE" || !job.GetProperty("RootCreatedProcess").GetBoolean() ||
                !job.GetProperty("JobAssignedBeforeResume").GetBoolean() || !job.GetProperty("JobMembershipConfirmedBeforeResume").GetBoolean() ||
                !job.GetProperty("KillOnJobClose").GetBoolean() || job.GetProperty("BreakawayAllowed").GetBoolean() || job.GetProperty("Pid").GetInt32() != process.Id ||
                job.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != process.StartTime.ToUniversalTime() ||
                !Path.GetFullPath(job.GetProperty("Executable").GetString()!).Equals(process.MainModule!.FileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Actual created fixture job identity required for public observation.");
            var timer = Stopwatch.StartNew(); SearchConditionsSample? latest = null; string? previous = null; int stable = 0, observations = 0;
            while (timer.ElapsedMilliseconds < 2000)
            {
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle, token).Task
                    .WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1, 2000 - timer.ElapsedMilliseconds)), token);
                token.ThrowIfCancellationRequested();
                latest = ReadSearchConditions(window); observations++;
                stable = latest.LayoutValid && latest.Signature == previous ? stable + 1 : latest.LayoutValid ? 1 : 0;
                previous = latest.Signature;
                if (stable >= 3) break;
                await Task.Delay(60, token);
            }
            if (latest is null || !latest.LayoutValid || stable < 3 || new WindowInteropHelper(window).Handle.ToInt64() != hwnd || !window.IsVisible)
                throw new InvalidOperationException("No fresh stable valid public Search layout within2seconds; no stale receipt.");
            byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(new { Status = "PUBLIC_SEARCH_LAYOUT_STABLE_OBSERVATION_NOT_ACCEPTANCE", Pid = process.Id,
                ProcessStartedUtc = process.StartTime.ToUniversalTime(), WindowHandle = hwnd, ObservedUtc = DateTime.UtcNow, State = state, Sample = sample,
                Request = request, JobOwnerFile = jobFile, StableSamples = stable, Observations = observations, DeadlineMs = 2000,
                ElapsedMs = timer.ElapsedMilliseconds, PublicGettersOnly = true, NoCommandsMeasureArrangeOrSetters = true, NoPrivateReflection = true,
                DependencyProperties = "Public header property sources plus existing native chrome local values/binding-expression getters",
                IndependentPhysicalDpiProofNotClaimed = true, VisualAcceptance = false, BehaviorAcceptance = false, Facts = latest.Facts },
                new JsonSerializerOptions { WriteIndented = true });
            if (receiptBytes.Length > 262144) throw new InvalidOperationException("Public layout receipt exceeds the driver's256KiB bound.");
            using var stream = new FileStream(receipt, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(receiptBytes);
        }
    }

    private sealed record SearchConditionsSample(bool LayoutValid, string Signature, object Facts);
    private static SearchConditionsSample ReadSearchConditions(Window window)
    {
        var lists = Descendants(window).OfType<ListBox>().Where(list => AutomationProperties.GetAutomationId(list) == "Found.Options").Take(2).ToArray();
        if (lists.Length != 1) throw new InvalidOperationException("Unique actual Found.Options ListBox required.");
        var list = lists[0]; var tree = Descendants(list).OfType<FrameworkElement>().Take(513).ToArray();
        if (tree.Length > 512) throw new InvalidOperationException("Search public visual budget exceeded.");
        var viewers = tree.OfType<ScrollViewer>().Take(2).ToArray(); var panels = tree.OfType<VirtualizingStackPanel>().Where(panel => panel.IsItemsHost).Take(2).ToArray();
        if (viewers.Length != 1 || panels.Length != 1) throw new InvalidOperationException("Unique existing ScrollViewer and virtualizing items host required; no template realization.");
        var viewer = viewers[0]; var panel = panels[0];
        var bars = tree.OfType<ScrollBar>().Where(bar => bar.Orientation == Orientation.Horizontal).Take(2).ToArray();
        if (bars.Length != 1) throw new InvalidOperationException("Unique existing horizontal ScrollBar required.");
        var bar = bars[0]; var track = bar.Template?.FindName("PART_Track", bar) as Track;
        var thumb = track?.Thumb; var buttons = Descendants(bar).OfType<RepeatButton>().Where(button => Window.GetWindow(button) == window).Take(9).ToArray();
        if (buttons.Length > 8) throw new InvalidOperationException("Bounded real scrollbar RepeatButton facts exceeded8.");
        object Geometry(FrameworkElement element) => new { Type = element.GetType().FullName, Id = AutomationProperties.GetAutomationId(element), element.Name,
            element.IsLoaded, element.IsVisible, Visibility = element.Visibility.ToString(), element.IsEnabled, element.IsMouseOver, element.IsMouseDirectlyOver,
            element.IsMouseCaptured, element.IsKeyboardFocused, element.IsKeyboardFocusWithin, element.IsHitTestVisible, element.Focusable,
            element.IsMeasureValid, element.IsArrangeValid, Width = GeometryLimit(element.Width), Height = GeometryLimit(element.Height),
            MinWidth = GeometryNumber(element.MinWidth), MaxWidth = GeometryLimit(element.MaxWidth), ActualWidth = GeometryNumber(element.ActualWidth),
            ActualHeight = GeometryNumber(element.ActualHeight), Desired = GeometryRect(new Rect(element.DesiredSize)), Render = GeometryRect(new Rect(element.RenderSize)),
            BoundsWindowDip = GeometryRect(new Rect(element.TranslatePoint(new Point(), window), element.RenderSize)), element.ClipToBounds };
        object[] Adorners(Control control)
        {
            var found = AdornerLayer.GetAdornerLayer(control)?.GetAdorners(control) ?? [];
            if (found.Length > 8) throw new InvalidOperationException("Bounded adorner facts exceeded8.");
            return found.Select(adorner =>
            {
                var flags = new List<object>();
                if (adorner.GetType().FullName == "DocView.Presentation.Wpf.LegacySearchHorizontalScrollbarChrome+NativePart")
                {
                    var values = adorner.GetLocalValueEnumerator(); int count = 0;
                    while (values.MoveNext())
                    {
                        if (++count > 64) throw new InvalidOperationException("Adorner local-value enumeration exceeded64.");
                        var property = values.Current.Property;
                        if (property.OwnerType != adorner.GetType() || property.Name is not ("NativeEnabled" or "NativeHot" or "NativePressed" or "NativeDragging" or "NativeBarHot")) continue;
                        var expression = BindingOperations.GetBindingExpression(adorner, property); var source = expression?.ParentBinding.Source;
                        flags.Add(new { property.Name, Value = adorner.GetValue(property), LocalValueType = values.Current.Value?.GetType().FullName,
                            BindingStatus = expression?.Status.ToString(), BindingHasError = expression?.HasError, Path = expression?.ParentBinding.Path?.Path,
                            SourceType = source?.GetType().FullName, SourceIsAdornedControl = ReferenceEquals(source, control), SourceIsBar = ReferenceEquals(source, bar),
                            SourceIsEnabled = source is UIElement ui ? (bool?)ui.IsEnabled : null, SourceIsMouseOver = source is UIElement mouse ? (bool?)mouse.IsMouseOver : null });
                    }
                }
                return (object)new { Geometry = Geometry(adorner), AdornedMatchesControl = ReferenceEquals(adorner.AdornedElement, control), Flags = flags };
            }).ToArray();
        }
        var rows = tree.OfType<ListBoxItem>().Take(17).ToArray();
        if (rows.Length > 16) throw new InvalidOperationException("Bounded actual conditions row facts exceeded16.");
        var mouse = Mouse.GetPosition(window); var directlyOver = Mouse.DirectlyOver as DependencyObject;
        var facts = new { Window = Geometry(window), window.IsActive, Headers = ReadSearchHeaderGeometry(window), List = Geometry(list), Panel = Geometry(panel), Rows = rows.Select(Geometry).ToArray(),
            MouseWindowDip = new { X = GeometryNumber(mouse.X), Y = GeometryNumber(mouse.Y) }, MouseDirectlyOverObservedWindow = directlyOver is not null && Window.GetWindow(directlyOver) == window,
            MouseDirectlyOverType = directlyOver is not null && Window.GetWindow(directlyOver) == window ? directlyOver.GetType().FullName : null,
            ScrollViewer = new { Geometry = Geometry(viewer), viewer.CanContentScroll, HorizontalVisibility = viewer.HorizontalScrollBarVisibility.ToString(),
                ComputedHorizontalVisibility = viewer.ComputedHorizontalScrollBarVisibility.ToString(), ComputedVerticalVisibility = viewer.ComputedVerticalScrollBarVisibility.ToString(),
                viewer.ViewportWidth, viewer.ExtentWidth, viewer.ScrollableWidth, viewer.HorizontalOffset, viewer.ViewportHeight, viewer.ExtentHeight, viewer.ScrollableHeight, viewer.VerticalOffset },
            Bar = new { Geometry = Geometry(bar), bar.Minimum, bar.Maximum, bar.Value, bar.ViewportSize, Orientation = bar.Orientation.ToString() },
            Track = track is null ? null : new { Geometry = Geometry(track), track.Minimum, track.Maximum, track.Value, track.ViewportSize, track.IsDirectionReversed },
            Thumb = thumb is null ? null : new { Geometry = Geometry(thumb), thumb.IsDragging, Adorners = Adorners(thumb) },
            Buttons = buttons.Select(button => new { Geometry = Geometry(button), button.IsPressed, Command = (button.Command as RoutedCommand)?.Name,
                Adorners = Adorners(button) }).ToArray() };
        bool valid = window.IsVisible && window.IsMeasureValid && window.IsArrangeValid && list.IsMeasureValid && list.IsArrangeValid &&
            viewer.IsMeasureValid && viewer.IsArrangeValid && panel.IsMeasureValid && panel.IsArrangeValid &&
            double.IsFinite(viewer.ViewportWidth) && viewer.ViewportWidth > 0 && double.IsFinite(viewer.ExtentWidth) && viewer.ExtentWidth >= 0 &&
            (viewer.ComputedHorizontalScrollBarVisibility != Visibility.Visible || bar.IsVisible && track is not null && thumb is { IsMeasureValid: true, IsArrangeValid: true });
        return new(valid, JsonSerializer.Serialize(facts), facts);
    }

    private static object[] ReadSearchHeaderGeometry(Window window)
    {
        var tabs = Descendants(window).OfType<TabItem>().Where(tab => AutomationProperties.GetAutomationId(tab).StartsWith("Found.Category.", StringComparison.Ordinal)).Take(9).ToArray();
        if (tabs.Length != 8 || tabs.Select(tab => AutomationProperties.GetAutomationId(tab)).Distinct().Count() != 8)
            throw new InvalidOperationException("Exactly eight actual category headers required.");
        object? SimpleValue(object? value) => ReferenceEquals(value, DependencyProperty.UnsetValue) ? "UNSET" : value switch
        {
            null => null,
            Thickness thickness => GeometryThickness(thickness), double number => GeometryLimit(number),
            bool boolean => boolean, Enum enumeration => enumeration.ToString(), FontFamily family => family.Source,
            string text when text.Length <= 256 => text, _ => value.GetType().FullName
        };
        object ValueSource(DependencyObject element, DependencyProperty property)
        {
            var source = DependencyPropertyHelper.GetValueSource(element, property); var local = element.ReadLocalValue(property);
            return new { Property = property.Name, Effective = SimpleValue(element.GetValue(property)), Local = SimpleValue(local),
                Base = source.BaseValueSource.ToString(), source.IsExpression, source.IsAnimated, source.IsCoerced };
        }
        return tabs.OrderBy(tab => AutomationProperties.GetAutomationId(tab), StringComparer.Ordinal).Select(tab =>
        {
            var owner = ItemsControl.ItemsControlFromItemContainer(tab) as TabControl;
            var descendants = Descendants(tab).OfType<FrameworkElement>().Take(33).ToArray();
            if (descendants.Length > 32) throw new InvalidOperationException("Header scan exceeded32 existing visual nodes.");
            var retained = new HashSet<FrameworkElement> { tab };
            foreach (var known in descendants.Where(node => node is ContentPresenter or Border or TextBlock))
            {
                DependencyObject? current = known;
                for (int depth = 0; current is not null && depth < 8; depth++, current = VisualTreeHelper.GetParent(current))
                {
                    if (current is FrameworkElement ancestor) retained.Add(ancestor);
                    if (ReferenceEquals(current, tab)) break;
                }
            }
            var nodes = new[] { tab }.Concat(descendants.Where(retained.Contains)).Distinct().ToArray();
            if (nodes.Length > 8) throw new InvalidOperationException("Header public geometry exceeded8 retained nodes; no whole-tree dump.");
            return (object)new { Id = AutomationProperties.GetAutomationId(tab), Header = tab.Header as string, tab.IsSelected,
                Padding = GeometryThickness(tab.Padding), PaddingSource = ValueSource(tab, Control.PaddingProperty),
                SelectionSource = ValueSource(tab, TabItem.IsSelectedProperty), StyleSource = ValueSource(tab, FrameworkElement.StyleProperty),
                TemplateSource = ValueSource(tab, Control.TemplateProperty), TemplateType = tab.Template?.GetType().FullName,
                TemplateIdentity = tab.Template is null ? (int?)null : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(tab.Template),
                OwnerAlignment = owner is null ? null : new { Id = AutomationProperties.GetAutomationId(owner),
                    Horizontal = owner.HorizontalContentAlignment.ToString(), Vertical = owner.VerticalContentAlignment.ToString(),
                    HorizontalSource = ValueSource(owner, Control.HorizontalContentAlignmentProperty), VerticalSource = ValueSource(owner, Control.VerticalContentAlignmentProperty) },
                TemplateProvenance = "Actual generated visuals and public property sources; no Aero2/theme-name assumption or template realization",
                Nodes = nodes.Select((node, index) => new
                {
                    Index = index, ParentIndex = Array.FindIndex(nodes, candidate => ReferenceEquals(candidate, VisualTreeHelper.GetParent(node))),
                    Type = node.GetType().FullName, node.Name, node.IsLoaded, node.IsVisible, node.IsMeasureValid, node.IsArrangeValid,
                    TemplatedParentType = node.TemplatedParent?.GetType().FullName, TemplatedParentIsHeader = ReferenceEquals(node.TemplatedParent, tab),
                    Margin = GeometryThickness(node.Margin), MarginSource = ValueSource(node, FrameworkElement.MarginProperty),
                    Padding = node is Control control ? GeometryThickness(control.Padding) : node is Border border ? GeometryThickness(border.Padding) : null,
                    PaddingSource = node is Control ? ValueSource(node, Control.PaddingProperty) : node is Border ? ValueSource(node, Border.PaddingProperty) : null,
                    HorizontalAlignment = node.HorizontalAlignment.ToString(), VerticalAlignment = node.VerticalAlignment.ToString(),
                    HorizontalSource = ValueSource(node, FrameworkElement.HorizontalAlignmentProperty), VerticalSource = ValueSource(node, FrameworkElement.VerticalAlignmentProperty),
                    HorizontalContentAlignment = node is Control horizontal ? horizontal.HorizontalContentAlignment.ToString() : null,
                    VerticalContentAlignment = node is Control vertical ? vertical.VerticalContentAlignment.ToString() : null,
                    Desired = GeometryRect(new Rect(node.DesiredSize)), Actual = new { Width = GeometryNumber(node.ActualWidth), Height = GeometryNumber(node.ActualHeight) },
                    Render = GeometryRect(new Rect(node.RenderSize)), LayoutSlot = GeometryRect(LayoutInformation.GetLayoutSlot(node)),
                    BoundsWindowDip = GeometryRect(new Rect(node.TranslatePoint(new Point(), window), node.RenderSize)),
                    Width = GeometryLimit(node.Width), Height = GeometryLimit(node.Height), node.UseLayoutRounding, node.SnapsToDevicePixels,
                    DpiX = GeometryNumber(VisualTreeHelper.GetDpi(node).DpiScaleX), DpiY = GeometryNumber(VisualTreeHelper.GetDpi(node).DpiScaleY),
                    FontFamily = TextElement.GetFontFamily(node).Source, FontSize = GeometryNumber(TextElement.GetFontSize(node)),
                    FontStyle = TextElement.GetFontStyle(node).ToString(), FontWeight = TextElement.GetFontWeight(node).ToString(),
                    FontSizeSource = ValueSource(node, TextElement.FontSizeProperty), TextFormattingMode = TextOptions.GetTextFormattingMode(node).ToString(),
                    TextRenderingMode = TextOptions.GetTextRenderingMode(node).ToString(), Text = node is TextBlock block ? block.Text : null,
                    BaselineOffset = node is TextBlock baseline ? GeometryNumber(baseline.BaselineOffset) : null
                }).ToArray() };
        }).ToArray();
    }
}
