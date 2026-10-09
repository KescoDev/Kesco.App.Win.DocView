using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Finite real WPF surfaces driven only through public preview commands and synthetic read ports.</summary>
internal static class ThumbnailContextProbe
{
    private static readonly List<object> evidence = [];
    private static string directory = "";
    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0]; int code = 1;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var first = new Window { Width = 700, Height = 500, Title = "B thumbnail context fixture" };
        first.Loaded += async (_, _) =>
        {
            try { await Run(first); code = 0; }
            catch (Exception error) { evidence.Add(new { Failure = error.GetType().Name, Detail = error.Message }); }
            finally
            {
                File.WriteAllText(Path.Combine(directory, "probe-result.json"), JsonSerializer.Serialize(new { Success = code == 0, Phases = evidence }));
                first.Close(); app.Shutdown(code);
            }
        };
        app.Run(first); return code;
    }
    private static async Task Run(Window first)
    {
        var store = new SimulatedDocumentContent((_, _, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        var at = new DateTime(2026, 10, 1);
        var image = new DocumentImageMetadata(10, 1, at, 1, at, 1, 1, at, 1, "PDF", 3, 1000, null, "");
        store.Set(new(1, 10, true, [image])); store.Set(new(2, null, true, []));
        await using var renderer = new SimulatedContentRenderer();
        var catalog = new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var a = new PreviewViewModel(catalog);
        await using var b = new PreviewViewModel(catalog);
        var surfaceA = Surface(a); var surfaceB = Surface(b);
        var second = new Window { Width = 650, Height = 450, Content = surfaceB, Title = "B independent thumbnail fixture" };
        first.Content = surfaceA; second.Show();
        DocumentDetails Details(int id) => new(id, "Synthetic", "Type", "1", null, "", 0, id == 1 ? 10 : null, default, default);
        var scope = new WorkDocumentContext(new(1));
        try
        {
            await Check(surfaceA, "startup-empty", false);
            await a.SelectContextAsync(scope, Details(1)); await b.SelectContextAsync(scope, Details(1));
            await Check(surfaceA, "image", true); await Check(surfaceB, "second-image", true);
            // The same public dependency property a GridSplitter changes; no model or private state is changed.
            Area(surfaceA).ColumnDefinitions[0].Width = new(183);
            await a.GoToPageAsync("2"); await Check(surfaceA, "resized-refresh", true, 183);
            a.Clear(); await Check(surfaceA, "image-clear", false);
            await a.SelectContextAsync(scope, Details(2)); await Check(surfaceA, "data-only", false);
            await a.SelectContextAsync(scope, Details(1)); await Check(surfaceA, "image-restored-width", true, 183);
            await a.ToggleThumbnailsCommand.ExecuteAsync(); await Check(surfaceA, "toggle-off", false);
            await a.SelectContextAsync(scope, Details(2)); await Check(surfaceA, "off-data-only", false);
            await a.SelectContextAsync(scope, Details(1)); await Check(surfaceA, "off-image", false);
            if (a.ThumbnailsVisible || !b.ThumbnailsVisible) throw new InvalidOperationException("Independent toggle changed");
            await Check(surfaceB, "second-unaffected", true, 124);
            await a.ToggleThumbnailsCommand.ExecuteAsync(); await Check(surfaceA, "toggle-restored-width", true, 183);
            await a.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1)); await Check(surfaceA, "image-to-electronic", false);
            await a.SelectVariantAsync(image.Key); await Check(surfaceA, "electronic-to-image", true, 183);
            await CheckEditor(first);
        }
        finally
        {
            await ((IAsyncDisposable)surfaceB).DisposeAsync(); second.Content = null; second.Close();
            await ((IAsyncDisposable)surfaceA).DisposeAsync(); first.Content = null;
        }
    }
    /// <summary>Reuses existing deterministic test ports; production host/model receive only public commands.</summary>
    private static async Task CheckEditor(Window window)
    {
        var fixtureType = Assembly.Load("DocView.Tests").GetType("DocView.Tests.EditingFixture", true)!;
        var fixture = Activator.CreateInstance(fixtureType, BindingFlags.NonPublic | BindingFlags.Instance, null, [null], null)!;
        object Field(string name) => fixtureType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(fixture)!;
        var factory = (DocumentEditingSessionFactory)Field("Factory");
        await using var registry = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
        var lease = await host.AcquireAsync(new((DocumentReadContext)Field("Origin"), (DocumentImageMetadata)Field("Image")), default);
        await using var model = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance);
        var type = Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.DocumentEditorSurface", true)!;
        var surface = (FrameworkElement)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
            .Invoke([model, NullLoggerFactory.Instance, null, null, null, null, null]);
        var previous = window.Content; window.Content = surface;
        T Read<T>(string name) => (T)type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
        var column = Read<ColumnDefinition>("thumbnailColumn"); var separator = Read<ColumnDefinition>("splitterColumn");
        var toggle = Read<ToggleButton>("showThumbnails"); var lane = Read<FrameworkElement>("thumbnails");
        void AssertState(string phase, bool visible, double width)
        {
            bool passed = column.Width.Value == width && separator.Width.Value == (visible ? 5 : 0) &&
                lane.Visibility == (visible ? Visibility.Visible : Visibility.Collapsed);
            evidence.Add(new { Phase = phase, Passed = passed, Width = column.Width.Value, Pages = model.Pages.Count });
            if (!passed) throw new InvalidOperationException(phase);
        }
        try
        {
            if (model.Pages.Count != 0) throw new InvalidOperationException("Initial projection barrier not observed");
            AssertState("editor-before-projection", false, 0);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!model.CanEdit) await Task.Delay(20, deadline.Token);
            await surface.Dispatcher.InvokeAsync(() => surface.UpdateLayout(), DispatcherPriority.ContextIdle);
            AssertState("editor-metadata-ready", true, 150);
            column.Width = new(191); surface.UpdateLayout();
            await model.NavigateCommand.ExecuteAsync(EditorPageNavigation.Last);
            AssertState("editor-resized-refresh", true, 191);
            toggle.IsChecked = false; AssertState("editor-toggle-off", false, 0);
            await model.NavigateCommand.ExecuteAsync(EditorPageNavigation.First);
            AssertState("editor-refresh-stays-off", false, 0);
            toggle.IsChecked = true; AssertState("editor-toggle-width-restored", true, 191);
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = previous; }
    }
    private sealed class Discard : IEditingDraftInteraction
    {
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    }
    private static FrameworkElement Surface(PreviewViewModel model)
    {
        var type = Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!;
        return (FrameworkElement)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
            .Invoke([model, NullLogger.Instance, null, null, null, false, null, null, null, null, false]);
    }
    private static Grid Area(FrameworkElement surface) =>
        (Grid)surface.GetType().GetField("imageArea", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
    private static async Task Check(FrameworkElement surface, string phase, bool visible, double? width = null)
    {
        await surface.Dispatcher.InvokeAsync(() => surface.UpdateLayout(), DispatcherPriority.ContextIdle);
        var area = Area(surface);
        var lane = (FrameworkElement)surface.GetType().GetField("thumbnails", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
        var splitter = (GridSplitter)surface.GetType().GetField("thumbnailSplitter", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
        var current = area.ColumnDefinitions[0]; var separator = area.ColumnDefinitions[1];
        bool passed = lane.Visibility == (visible ? Visibility.Visible : Visibility.Collapsed) && splitter.Visibility == lane.Visibility &&
            separator.Width.Value == (visible ? 5 : 0) && (visible ? current.Width.Value > 0 : current.Width.Value == 0 && (current.ActualWidth == 0 || area.Visibility == Visibility.Collapsed)) &&
            (width is null || Math.Abs(current.Width.Value - width.Value) < .1);
        evidence.Add(new { Phase = phase, Passed = passed, LaneWidth = current.Width.Value, ActualWidth = current.ActualWidth, AncestorVisibility = area.Visibility.ToString(), SplitterWidth = separator.Width.Value, Visibility = lane.Visibility.ToString() });
        if (!passed) throw new InvalidOperationException("Thumbnail phase failed: " + phase);
        var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(surface); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(directory, phase + ".png")); encoder.Save(file);
    }
}
