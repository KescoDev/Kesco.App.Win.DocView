using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Application;

internal static partial class Program
{
    private static bool toolbarProbe;
    private static TaskCompletionSource? heldToolbarFrame;
    private static SimulatedDocumentContent? toolbarContent;
    private static async Task CheckStableToolbar(Window main, string evidence)
    {
        var grid = (DataGrid)Field(main, "documents");
        var workspace = (ArchiveWorkspaceViewModel)Field(main, "workspace");
        var preview = ((ArchiveViewModel)Field(main, "model")).Preview!;
        var surface = Field(main, "contentSurface");
        var band = (ToolBar)surface.GetType().GetProperty("HostCommandBand", Instance)!.GetValue(surface)!;
        var tools = Visuals(main).OfType<ToolBar>().Single(x => AutomationProperties.GetAutomationId(x) == "Archive.MainToolbar");
        var body = (FrameworkElement)Field(main, "legacyBody");
        var row = (FrameworkElement)band.Parent;
        var widthObservations = new List<object>();
        bool scaled = ((FrameworkElement)main.Content).LayoutTransform.Value.M11 > 1.01;
        double NaturalWidth() => ((System.Collections.IDictionary)Field(row, "natural")).Values.Cast<double>().Sum();
        void ObserveWidth(string phase)
        {
            var natural = (System.Collections.IDictionary)Field(row, "natural");
            widthObservations.Add(new
            {
                Phase = phase,
                WindowWidth = main.ActualWidth,
                ContentWidth = ((FrameworkElement)main.Content).ActualWidth,
                LogicalRowWidth = row.ActualWidth,
                LayoutScale = ((FrameworkElement)main.Content).LayoutTransform.Value.M11,
                RuntimeDpi = VisualTreeHelper.GetDpi(main).DpiScaleX,
                MainNatural = (double)natural[tools]!,
                PreviewNatural = (double)natural[band]!,
                MainAllocated = tools.ActualWidth,
                PreviewAllocated = band.ActualWidth,
                MainOverflow = tools.HasOverflowItems,
                PreviewOverflow = band.HasOverflowItems
            });
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidence, "toolbar-width-observations.json"), System.Text.Json.JsonSerializer.Serialize(widthObservations));
        }
        await Wait(() => grid.Items.Count > 2 && grid.IsEnabled && !workspace.IsBusy);
        var first = grid.Items[0]; var second = grid.Items[1];
        void Select(object? item) { grid.SelectedItems.Clear(); grid.SelectedItem = item; }
        async Task Settle() { await Task.Delay(100); main.UpdateLayout(); }
        async Task Ready() => await Wait(() => preview.IsImageReady && band.IsEnabled);
        foreach (int width in new[] { 720, 1032, 1280, 1600, 1920 })
        {
            main.WindowState = WindowState.Normal; main.Width = width; main.Height = 700;
            Select(first); await Ready(); await Settle();
            double top = body.TranslatePoint(new Point(), main).Y;
            double rowHeight = row.ActualHeight;
            void Geometry(string state)
            {
                main.UpdateLayout();
                Check(band.Visibility == Visibility.Visible && band.IsVisible, $"{width}:{state}:BandVisible");
                Check(Math.Abs(body.TranslatePoint(new Point(), main).Y - top) < .1 && Math.Abs(row.ActualHeight - rowHeight) < .1, $"{width}:{state}:BodyTop={top}:RowHeight={rowHeight}");
                Check(Math.Abs(tools.TranslatePoint(new Point(), main).Y - band.TranslatePoint(new Point(), main).Y) < .1, $"{width}:{state}:SameRow");
                double groupGap = band.TranslatePoint(new Point(), main).X - tools.TranslatePoint(new Point(tools.ActualWidth, 0), main).X;
                Check(Math.Abs(groupGap) < 1, $"{width}:{state}:AdjacentGroups:Gap={groupGap}");
                var lastMain = tools.Items.OfType<FrameworkElement>().Last(x => !ToolBar.GetIsOverflowItem(x));
                double contentGap = band.TranslatePoint(new Point(), main).X - lastMain.TranslatePoint(new Point(lastMain.ActualWidth, 0), main).X;
                Check(contentGap >= -1 && contentGap <= (tools.HasOverflowItems ? 80 : 30), $"{width}:{state}:ContentGap={contentGap}");
                Check(band.TranslatePoint(new Point(band.ActualWidth, 0), row).X <= row.ActualWidth + 1, $"{width}:{state}:BothGroupsInsideRow");
                Check(Visuals(row).OfType<ScrollBar>().All(x => !x.IsVisible), $"{width}:{state}:NoScrollBar");
            }
            Geometry("image");
            if (width == 720)
            {
                Check(tools.HasOverflowItems && band.HasOverflowItems, "MinimumWidth:BothOverflowMenusAvailable");
                band.IsOverflowOpen = true; await Settle();
                var zoom = band.Items.OfType<ComboBox>().Single(x => AutomationProperties.GetAutomationId(x) != "Preview.PageNumber");
                Check(ToolBar.GetIsOverflowItem(zoom) && zoom.IsVisible, "MinimumWidth:OverflowZoomAccessible");
                zoom.IsDropDownOpen = true; await Settle();
                zoom.SelectedItem = zoom.Items.OfType<ComboBoxItem>().Single(x => x.Tag is double scale && scale == .5);
                zoom.IsDropDownOpen = false; await Settle();
                Check(preview.DisplayMode == EditorDisplayMode.PixelPercent && Math.Abs(preview.DisplayScale - .5) < .001, "MinimumWidth:OverflowZoomSelectionUpdatesPreview");
                await Ready(); Geometry("overflow-zoom");
                Select(null); await Settle();
                Check(!band.IsEnabled && band.Items.OfType<Control>().All(x => !x.IsEnabled), "MinimumWidth:OpenOverflowDisabledOnClear");
                band.IsOverflowOpen = false; Geometry("open-overflow-clear");
            }
            Select(null); await Settle(); Geometry("none"); Check(!band.IsEnabled, $"{width}:NoneDisabled");
            grid.SelectedItems.Add(first); grid.SelectedItems.Add(second); await Settle(); Geometry("multi"); Check(!band.IsEnabled, $"{width}:MultiDisabled");
            Select(first); await Ready();
            await preview.SelectVariantAsync(preview.Variants.Single(x => x.Key.Kind == ContentVariantKind.ElectronicData).Key);
            await Settle(); Geometry("electronic"); Check(!band.IsEnabled, $"{width}:ElectronicDisabled");
            heldToolbarFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Select(second);
            await Wait(() => preview.HasImageContext && preview.IsBusy);
            await Settle(); Geometry("metadata-before-frame");
            Check(!band.IsEnabled && preview.Frame is null, $"{width}:MetadataIsNotReady");
            heldToolbarFrame.SetResult(); heldToolbarFrame = null;
            await Ready(); await Settle(); Geometry("other-image");
            Check(preview.Frame!.PageCount == 1000, $"{width}:FourDigitPageCountDisplayed");
            if (width == 1920)
            {
                ObserveWidth("uncompensated-wide");
                if (!scaled) Check(!tools.HasOverflowItems && !band.HasOverflowItems, "Wide:FullContentIncludingFourDigitCountFitsWithoutUnnecessaryOverflow");
                else
                {
                    bool fits = NaturalWidth() <= row.ActualWidth + .5;
                    Check(fits ? !tools.HasOverflowItems && !band.HasOverflowItems : tools.HasOverflowItems || band.HasOverflowItems, "ScaledWide:OverflowMatchesActualAvailableLogicalWidth");
                    if (!fits)
                    {
                        var overflow = band.HasOverflowItems ? band : tools;
                        overflow.IsOverflowOpen = true; await Settle();
                        Check(overflow.Items.OfType<FrameworkElement>().Any(x => ToolBar.GetIsOverflowItem(x) && x.IsVisible), "ScaledWide:ConstrainedOverflowContentsAccessible");
                        overflow.IsOverflowOpen = false; await Settle();
                    }
                }
            }
            Capture(main, System.IO.Path.Combine(evidence, $"toolbar-{width}.png"));
        }
        double originalMainFont = tools.FontSize, originalPreviewFont = band.FontSize;
        tools.FontSize = band.FontSize = 16; main.Width = 1920; main.UpdateLayout(); await Settle();
        ObserveWidth("font16-before-compensation");
        if (scaled)
        {
            for (int attempt = 0; attempt < 3 && row.ActualWidth < 1919.5; attempt++)
            { main.Width += (1920 - row.ActualWidth) * ((FrameworkElement)main.Content).LayoutTransform.Value.M11 + 16; main.UpdateLayout(); await Settle(); }
            ObserveWidth("font16-compensated-wide");
            Check(row.ActualWidth >= 1919.5, "ScaledWide:CompensatedLogicalWidthActuallyReached1920");
        }
        Check(!tools.HasOverflowItems && !band.HasOverflowItems, "Wide:ChangedFontMetricsMeasuredWithFreeSpaceAfterGroups");
        Check(Math.Abs(band.TranslatePoint(new Point(), main).X - tools.TranslatePoint(new Point(tools.ActualWidth, 0), main).X) < 1, "Wide:ChangedFontGroupsStillAdjacent");
        tools.FontSize = originalMainFont; band.FontSize = originalPreviewFont; await Settle();
        Select(first); await Ready(); await Settle();
        await preview.SelectVariantAsync(preview.Variants.First(x => x.Image?.Format == "PDF").Key);
        await Ready(); await Settle();
        var pane = (DocumentEditorPaneViewModel)surface.GetType().GetProperty("InlineEditor", Instance)!.GetValue(surface)!;
        var acquireField = pane.GetType().GetField("acquire", Instance)!;
        object acquireOriginal = acquireField.GetValue(pane)!;
        await using (var fixture = new CopySourceProof(preview.ContentContext!, preview.SelectedImage!, toolbarContent!))
        {
            await fixture.OpenAsync();
            acquireField.SetValue(pane, (Func<DocumentEditingOwnerKey, CancellationToken, Task<DocumentEditorViewModel>>)((_, _) => Task.FromResult(fixture.Editor!)));
            double before = body.TranslatePoint(new Point(), main).Y;
            await pane.OpenAsync(new(preview.ContentContext!, preview.SelectedImage!), default);
            await Settle();
            Check(pane.Editor is not null && Visuals(main).OfType<Button>().Any(x => AutomationProperties.GetAutomationId(x) == "Editor.ReturnToPreview"), "EmbeddedEditor:ActualSurfaceRendered");
            Check(band.IsVisible && !band.IsEnabled && Math.Abs(body.TranslatePoint(new Point(), main).Y - before) < .1, "EmbeddedEditor:BandRetainedDisabledAndBodyTopStable");
            await pane.CloseCommand.ExecuteAsync(); await Ready(); await Settle();
            Check(pane.Editor is null && Math.Abs(body.TranslatePoint(new Point(), main).Y - before) < .1, "EmbeddedEditor:ReturnToPreviewSameBodyTop");
            acquireField.SetValue(pane, acquireOriginal);
        }
        main.WindowState = WindowState.Maximized; await Settle();
        Check(Math.Abs(tools.TranslatePoint(new Point(), main).Y - band.TranslatePoint(new Point(), main).Y) < .1, "Maximized:SameRow");
        Capture(main, System.IO.Path.Combine(evidence, "toolbar-maximized.png"));
        // The Ctrl+W surface retains its original WrapPanel, including late-added web preference.
        var ctor = surface.GetType().GetConstructors(Instance).Single();
        var ps = ctor.GetParameters(); var vs = ps.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        vs[Array.FindIndex(ps, p => p.Name == "preview")] = preview;
        vs[Array.FindIndex(ps, p => p.Name == "logger")] = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        vs[Array.FindIndex(ps, p => p.Name == "hostCommands")] = true;
        var standalone = ctor.Invoke(vs);
        var standaloneBand = (FrameworkElement)standalone.GetType().GetProperty("HostCommandBand", Instance)!.GetValue(standalone)!;
        Check(standaloneBand is WrapPanel && standaloneBand.IsEnabled, "Standalone:OriginalBandEnabled");
        var originalBand = (WrapPanel)standaloneBand;
        Invoke(standalone, "AttachLoadPreferences", (WorkspaceDisplayViewModel)Field(main, "display"), false);
        Check(originalBand.Children.OfType<Button>().Any(x => AutomationProperties.GetAutomationId(x) == "Preview.ShowWeb"), "Standalone:LateWebPreferenceAttached");
        var standaloneRoot = new DockPanel();
        DockPanel.SetDock(originalBand, Dock.Top); standaloneRoot.Children.Add(originalBand); standaloneRoot.Children.Add((UIElement)standalone);
        var separate = new Window { Owner = main, Width = 900, Height = 550, Content = standaloneRoot, Title = "Synthetic standalone preview" };
        separate.Show(); await Settle();
        Check(originalBand.Children.OfType<Button>().Single(x => AutomationProperties.GetAutomationId(x) == "Preview.Next").IsEnabled, "Standalone:NextCommandEnabledForFrame");
        var selector = originalBand.Children.OfType<ComboBox>().Single(x => AutomationProperties.GetAutomationId(x) == "Preview.PageNumber");
        Check(selector.IsEnabled, "Standalone:PageNumberEnabledForFrame");
        await preview.NextCommand.ExecuteAsync(); await Settle();
        Check(preview.PageIndex == 1 && selector.SelectedIndex == 1, "Standalone:NavigationAndSelectorBinding");
        preview.Clear(); await Settle();
        Check(originalBand.Visibility == Visibility.Collapsed && !selector.IsEnabled, "Standalone:ClearRetainsOriginalVisibilityAndReadiness");
        separate.Close(); await ((IAsyncDisposable)standalone).DisposeAsync();
    }
}
