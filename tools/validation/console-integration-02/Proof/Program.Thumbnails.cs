using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static int ThumbnailGui(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Width = 190, Height = 1050, Title = "Owned thumbnail grid regression" };
        int code = 1; var checks = new List<string>(); string? failure = null;
        window.Loaded += async (_, _) =>
        {
            try { await ThumbnailChecks(window, checks, root); code = 0; }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                File.WriteAllText(Path.Combine(root, "thumbnail-grid.json"), JsonSerializer.Serialize(new { Success = code == 0, Failure = failure, Checks = checks,
                    SyntheticPages = 1000, ActualWpf = true, ActualDocument119 = false, Sql = false, ExternalEffects = false }));
                window.Close(); app.Shutdown(code);
            }
        };
        app.Run(window); return code;
    }
    private static async Task ThumbnailChecks(Window window, List<string> checks, string root)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(65)); var token = deadline.Token;
        var store = new SimulatedDocumentContent((_, _, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        var at = new DateTime(2026, 10, 1);
        var image = new DocumentImageMetadata(10, 119, at, 1, at, 1, 1, at, 1, "PDF", 1000, 1000, null, "");
        store.Set(new(119, 10, false, [image]));
        await using var renderer = new SimulatedContentRenderer();
        var catalog = new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(new WorkDocumentContext(new(119)), new(119, "Synthetic", "Type", "1", null, "", 0, 10, default, default));
        var laneType = typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf.ThumbnailLane", true)!;
        var lane = (FrameworkElement)Activator.CreateInstance(laneType, BindingFlags.NonPublic | BindingFlags.Instance, null, [preview, NullLogger.Instance], null)!;
        window.Content = lane; laneType.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(lane, null);
        try
        {
            await Ready(() => preview.Thumbnails?.Visible.Count > 0 && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            checks.Add("ActualPreviewInitialVisibleTilesLoaded");
            var scroller = Find<ScrollViewer>(lane)!;
            scroller.ScrollToVerticalOffset(140 * 20);
            await Layout();
            File.WriteAllText(Path.Combine(root, "scroll-geometry.json"), JsonSerializer.Serialize(new { scroller.VerticalOffset, scroller.ExtentHeight, scroller.ViewportHeight, Containers = Descendants<ListBoxItem>(lane).Select(c => new { Index = ((ListBox)ItemsControl.ItemsControlFromItemContainer(c)).ItemContainerGenerator.IndexFromContainer(c), Y = c.TranslatePoint(new Point(), lane).Y, c.ActualHeight, c.IsVisible }).ToArray(), Visible = preview.Thumbnails!.Visible.Select(row => row.PageIndex).ToArray(), Panels = Descendants<FrameworkElement>(lane).OfType<System.Windows.Controls.Primitives.IScrollInfo>().Select(p => new { p.VerticalOffset, p.ExtentHeight, p.ViewportHeight }).ToArray() }));
            await Ready(() => preview.Thumbnails!.Visible.Count > 0 && preview.Thumbnails.Visible.Min(row => row.PageIndex) >= 19 && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            checks.Add("ActualPreviewScrollBeyondEightLoadsNewThumbnails");
            window.Width = 570; await Layout();
            await Ready(() => preview.Thumbnails!.Visible.Count > 8 && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            var list = Find<ListBox>(lane)!;
            var containers = preview.Thumbnails!.Visible.Select(row => list.ItemContainerGenerator.ContainerFromIndex(row.PageIndex)).OfType<FrameworkElement>().ToArray();
            if (!containers.GroupBy(row => Math.Round(row.TranslatePoint(new Point(), list).Y)).Any(group => group.Count() > 1)) throw new InvalidOperationException("PreviewNotAGrid");
            checks.Add("ActualPreviewWidthChangeFormsMultipleColumns");
            for (int i = 0; i < 20; i++) scroller.ScrollToVerticalOffset(i % 2 == 0 ? 140 * 100 : 140 * 200);
            scroller.ScrollToEnd();
            await Ready(() => preview.Thumbnails!.Visible.Any(row => row.PageIndex == 999) && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            if (preview.Thumbnails!.Visible.Count > 128 || preview.Thumbnails.CachedBytes > 16 * 1024 * 1024) throw new InvalidOperationException("ViewportBudgetExceeded");
            checks.Add("ActualPreviewRapidScrollAndLastPageLoadsWithinBounds");
            window.Width = 190; await Layout(); scroller.ScrollToTop();
            await Ready(() => preview.Thumbnails!.Visible.Any(row => row.PageIndex == 0) && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            await preview.GoToPageAsync("119"); laneType.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(lane, null);
            await Ready(() => preview.Thumbnails!.Visible.Any(row => row.PageIndex == 118 && row.Frame is not null));
            checks.Add("ActualPreviewShrinkAndExplicitPageNavigationKeepLazyViewport");
        }
        finally { await ((IAsyncDisposable)lane).DisposeAsync(); window.Content = null; }

        var fixtureType = typeof(DocView.Tests.DocumentEditorViewModelTests).Assembly.GetType("DocView.Tests.EditingFixture", true)!;
        var fixture = Activator.CreateInstance(fixtureType, BindingFlags.NonPublic | BindingFlags.Instance, null, [null], null)!;
        object Field(string name) => fixtureType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(fixture)!;
        await using var registry = new DocumentEditingOwnerRegistry((DocumentEditingSessionFactory)Field("Factory"), NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host = new DocumentEditingHostService(registry, new GridDiscard(), NullLogger<DocumentEditingHostService>.Instance);
        var lease = await host.AcquireAsync(new((DocumentReadContext)Field("Origin"), (DocumentImageMetadata)Field("Image")), default);
        await using var editor = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance);
        var editorType = laneType.Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorSurface", true)!;
        var surface = (FrameworkElement)editorType.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
            .Invoke([editor, NullLoggerFactory.Instance, null, null, null, null, null, null, null, null, null]);
        window.Width = 900; window.Content = surface;
        try
        {
            await Ready(() => editor.CanEdit && editor.VisibleThumbnails.Count == 2 && editor.VisibleThumbnails.All(row => row.Frame is not null));
            var column = (ColumnDefinition)editorType.GetField("thumbnailColumn", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
            column.Width = new(330); await Layout();
            var list = Find<ListBox>(surface)!;
            var a = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(0); var b = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(1);
            if (Math.Abs(a.TranslatePoint(new Point(), list).Y - b.TranslatePoint(new Point(), list).Y) > 1) throw new InvalidOperationException("EditorNotAGrid");
            checks.Add("ActualEditorWidthChangeFormsMultipleColumns");
            var first = editor.VisibleThumbnails[0].Frame;
            list.SelectedItem = list.Items[1];
            await Ready(() => editor.ActivePage?.Id == editor.Pages[1].Id && editor.VisibleThumbnails.All(row => row.Frame is not null));
            if (!ReferenceEquals(first, editor.VisibleThumbnails[0].Frame)) throw new InvalidOperationException("UnchangedEditorThumbnailWasReplaced");
            if (Descendants<TextBlock>(list).Any(text => text.Text == "Страница")) throw new InvalidOperationException("EditorLostNumericCaptions");
            checks.Add("ActualEditorSelectionPreservesOtherThumbnailAndNumericCaptions");
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
        async Task Ready(Func<bool> ready) { while (!ready()) { token.ThrowIfCancellationRequested(); await Task.Delay(50, token); } await Layout(); }
        async Task Layout() { await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Loaded); await Task.Delay(100, token); }
    }
    private static T? Find<T>(DependencyObject root) where T : DependencyObject => Descendants<T>(root).FirstOrDefault();
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T own) yield return own;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private sealed class GridDiscard : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard); }
}
