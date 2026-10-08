using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.EditorPerf.Measurement;

/// <summary>Measures the compiled baseline WPF surface with synthetic authority ports and actual artifact workers.</summary>
internal static class UiMeasurements
{
    internal static int Run(string root, string worker, TextWriter receipts, bool localExperiment = false, bool lifecycle = false, bool presentation = false, bool navigationFix = false, bool fullPageCache = false)
    {
        int exit = 1;
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Startup += async (_, _) =>
        {
            try
            {
                if (presentation) await UiPresentationExperiment.RunAsync(root, worker);
                else if (lifecycle) await RunLifecycleAsync(root, worker, navigationFix, fullPageCache);
                else await RunAsync(root, worker, localExperiment, fullPageCache);
                exit = 0;
                string mode = presentation ? "ui-presentation" : navigationFix ? "ui-navigation-fix" :
                    lifecycle ? (fullPageCache ? "ui-full-cache-lifecycle" : "ui-lifecycle") : fullPageCache ? "ui-full-cache" : localExperiment ? "ui-cache" : "ui";
                receipts.WriteLine(JsonSerializer.Serialize(new { Success = true, Mode = mode }));
            }
            catch (Exception error) { receipts.WriteLine(JsonSerializer.Serialize(new { Success = false, FailureType = error.GetType().Name })); }
            finally { application.Shutdown(exit); }
        };
        application.Run(); return exit;
    }

    private static async Task RunAsync(string root, string worker, bool localExperiment, bool fullPageCache)
    {
        using var journal = new Journal(root, fullPageCache ? "ui-full-cache" : localExperiment ? "ui-cache" : "ui");
        var items = JsonSerializer.Deserialize<Corpus.Item[]>(await File.ReadAllTextAsync(Path.Combine(root, "corpus.json")))!;
        foreach (string name in new[] { "scan-1000.tif", "vector-1000.pdf", "mega-8.tif" })
        {
            var item = items.Single(i => i.Name == name); string archive = Path.Combine(root, "ui-archive");
            string named = ArchiveImagePath.Resolve(archive, 501, item.Format); Directory.CreateDirectory(Path.GetDirectoryName(named)!);
            File.Copy(Path.Combine(root, "corpus", item.Name), named);
            var ports = new SyntheticPorts(item, archive);
            await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "ui-work"), worker, ports, new ProbeLogger<ProcessEditingArtifactProvider>(journal), 1251);
            var renderer = new CountingRenderer(provider, localExperiment);
            var access = new DocumentEditingAccessService(new(ports, NullLogger<DocumentPropertyService>.Instance), ports, NullLogger<DocumentEditingAccessService>.Instance);
            var factory = new DocumentEditingSessionFactory(access, provider, renderer, provider, ports, NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance,
                fullPageCacheOptions: new DocumentFullPageCacheOptions(Enabled: fullPageCache));
            await using var registry = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            await using var host = new DocumentEditingHostService(registry, new DiscardSynthetic(), NullLogger<DocumentEditingHostService>.Instance);
            DocumentEditorViewModel? model = null; Window? window = null; bool closed = false;
            using var stallsLifetime = new CancellationTokenSource(); var stalls = new ConcurrentQueue<double>();
            var stallProbe = ProbeDispatcherAsync(Dispatcher.CurrentDispatcher, stalls, stallsLifetime.Token);
            try
            {
                await journal.MeasureAsync(name, "wpf-open-first-present", 0, async () =>
                {
                    var lease = await host.AcquireAsync(new(new DocumentNodeContext(1), ports.Image), default);
                    model = new(lease, NullLogger<DocumentEditorViewModel>.Instance);
                    var type = typeof(MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
                    window = (Window)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke([model, NullLoggerFactory.Instance, null, null, null, null]);
                    window.Closed += (_, _) => closed = true; window.Show();
                    await SettleAsync(window, model, thumbnails: false); await NextCompositionAsync(); return model.Frame;
                });
                if (window is null || model is null) throw new InvalidOperationException();
                await SettleAsync(window, model);
                journal.Evidence(new { Corpus = name, Scenario = "full-page-cache-configuration", Enabled = fullPageCache, MaximumEntries = 8, MaximumBytes = 128L * 1024 * 1024, DefaultChanged = false });
                var returnedPixels = new Dictionary<(Guid Page, int Width, int Height), string>();
                for (int repeat = 0; repeat < 2 + (item.Width > 4096 ? 6 : 20); repeat++)
                {
                    int before = renderer.Calls.Count;
                    PageFrame? frame = await journal.MeasureAsync(name, repeat < 2 ? "wpf-page-return-warmup" : "wpf-page-return-first-last-warm", repeat, async () =>
                    {
                        await model.NavigateCommand.ExecuteAsync(repeat % 2 == 0 ? EditorPageNavigation.Last : EditorPageNavigation.First);
                        await SettleAsync(window, model); await NextCompositionAsync(); return model.Frame;
                    });
                    if (frame is null) throw new InvalidOperationException();
                    var pixelKey = (model.ActivePage!.Id, frame.Width, frame.Height);
                    string pixelHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame.Pixels));
                    if (returnedPixels.TryGetValue(pixelKey, out var expectedPixels) && expectedPixels != pixelHash) throw new InvalidDataException();
                    returnedPixels[pixelKey] = pixelHash;
                    var calls = renderer.Calls.Skip(before).ToArray();
                    journal.Evidence(new { Corpus = name, Scenario = "full-page-cache-return-calls", Iteration = repeat, Warmup = repeat < 2, Enabled = fullPageCache,
                        FullPageNativeCalls = calls.Count(c => c.Width != 240 || c.Height != 320), ThumbnailNativeCalls = calls.Count(c => c.Width == 240 && c.Height == 320) });
                }
                var lane = Descendants(window).OfType<ListBox>().Single(n => AutomationProperties.GetAutomationId(n) == "Editor.Thumbnails");
                var scroll = Descendants(lane).OfType<ScrollViewer>().First();
                double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
                journal.Evidence(new { Corpus = name, Scenario = "actual-wpf-geometry", DpiScale = dpi, WindowWidthDip = window.ActualWidth, WindowHeightDip = window.ActualHeight,
                    LaneWidthDip = lane.ActualWidth, LaneHeightDip = lane.ActualHeight, MetadataRows = lane.Items.Count,
                    RealizedRows = Descendants(lane).OfType<ListBoxItem>().Count(), VisibleRows = model.VisibleThumbnails.Count,
                    Virtualized = VirtualizingPanel.GetIsVirtualizing(lane), Recycling = VirtualizingPanel.GetVirtualizationMode(lane).ToString() });
                if (item.Pages >= 1000)
                {
                    for (int repeat = 0; repeat < 20; repeat++)
                        await journal.MeasureAsync(name, "wpf-scroll-settled-viewport", repeat, async () =>
                        { scroll.ScrollToVerticalOffset((repeat % 2 == 0 ? 400 : 0) * 140); await SettleAsync(window, model); await NextCompositionAsync(); return model.Frame; });
                    int before = renderer.Calls.Count;
                    await journal.MeasureAsync(name, "wpf-active-scroll-burst-30-demands", 0, async () =>
                    {
                        for (int n = 0; n < 30; n++) { scroll.ScrollToVerticalOffset((n + 1) * 15 * 140); await Task.Delay(20); }
                        await SettleAsync(window, model); await NextCompositionAsync(); return model.Frame;
                    });
                    journal.Evidence(new { Corpus = name, Scenario = "scroll-coalescing", Demands = 30, NativeCalls = renderer.Calls.Count - before,
                        RealizedRows = Descendants(lane).OfType<ListBoxItem>().Count(), VisibleRows = model.VisibleThumbnails.Count,
                        StaleVisibleFrames = model.VisibleThumbnails.Count(t => t.Frame is not null && !model.Pages.Any(p => p.Id == t.Page)) });
                    scroll.ScrollToVerticalOffset(0); await SettleAsync(window, model);
                }
                for (int repeat = 0; repeat < 3; repeat++)
                    await EditAsync("rotate-current", model.RotateClockwiseCommand, null);
                await EditAsync("undo-current", model.UndoCommand, null);
                await EditAsync("redo-current", model.RedoCommand, null);
                await EditAsync("crop-current", model.CropCommand, model.CaptureCropIntent(new(0, 0, model.ActivePage!.Geometry.Width / 2, model.ActivePage.Geometry.Height / 2)));
                await EditAsync("zoom-view", model.DisplayScaleCommand, 1.25d);
                var pageScroll = Descendants(window).OfType<ScrollViewer>().Single(n => AutomationProperties.GetAutomationId(n) == "Editor.PageScroll");
                await journal.MeasureAsync(name, "wpf-pan", 0, async () => { pageScroll.ScrollToHorizontalOffset(10); pageScroll.ScrollToVerticalOffset(10); await NextCompositionAsync(); return model.Frame; });
                if (name != "mega-8.tif")
                {
                    var annotation = new EditingAnnotation(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(4, 8, 40, 32), "synthetic-author", "1",
                        new(0xff000000, 0xffffff00, 1, new("Arial", 6)), "Synthetic note", true);
                    await EditAsync("annotation-current", model.AddAnnotationCommand, new EditorAnnotationIntent(model.ActivePage!.Id, model.State!.Graph.Revision, annotation));
                }
                await journal.MeasureAsync(name, "wpf-close-normal", 0, async () =>
                {
                    var task = (Task)window.GetType().GetMethod("CloseOwnedAsync", BindingFlags.Public | BindingFlags.Instance)!.Invoke(window, null)!;
                    await task.WaitAsync(TimeSpan.FromSeconds(60)); if (!closed) throw new InvalidOperationException(); return null;
                });
                if (!closed) throw new InvalidOperationException();

                async Task EditAsync(string scenario, AsyncUiCommand command, object? parameter)
                {
                    await SettleAsync(window, model); int count = renderer.Calls.Count;
                    var thumbnailsBefore = model.VisibleThumbnails.ToDictionary(t => t.Page, t => t.Frame);
                    var bitmapsBefore = ThumbnailBitmaps(lane); var previousFrame = model.Frame;
                    long started = Stopwatch.GetTimestamp(); double? firstFrameMs = null;
                    int metadataChanged = 0;
                    void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
                    {
                        metadataChanged++;
                        if (firstFrameMs is null && model.Frame is { } frame && !ReferenceEquals(frame, previousFrame))
                            firstFrameMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    }
                    model.PropertyChanged += Changed;
                    try
                    {
                        await journal.MeasureAsync(name, "wpf-" + scenario + "-pixels", count, async () =>
                        {
                            if (!command.CanExecute(parameter)) throw new InvalidOperationException("Command disabled.");
                            await command.ExecuteAsync(parameter); if (command.Error.Length != 0) throw new InvalidOperationException();
                            await SettleAsync(window, model); await NextCompositionAsync(); return model.Frame;
                        });
                    }
                    finally { model.PropertyChanged -= Changed; }
                    var calls = renderer.Calls.Skip(count).ToArray();
                    var nativeThumbnails = calls.Where(c => c.Width == 240 && c.Height == 320).ToArray();
                    journal.Evidence(new { Corpus = name, Scenario = "invalidation-" + scenario, ActiveSourceIndex = model.ActivePage!.SourcePageIndex,
                        RenderCalls = calls.Length, ThumbnailDecodePages = nativeThumbnails.Select(c => c.Page).ToArray(),
                        UnrelatedThumbnailDecodes = nativeThumbnails.Count(c => c.Page != model.ActivePage.SourcePageIndex),
                        VisibleRows = model.VisibleThumbnails.Count, RealizedRows = Descendants(lane).OfType<ListBoxItem>().Count(), PropertyNotifications = metadataChanged,
                        FirstCurrentFramePublishedMs = firstFrameMs,
                        ReplacedWpfThumbnailBitmaps = ThumbnailBitmaps(lane).Count(pair => bitmapsBefore.TryGetValue(pair.Key, out var old) && !ReferenceEquals(pair.Value, old)),
                        ReplacedThumbnailFrames = model.VisibleThumbnails.Count(t => thumbnailsBefore.TryGetValue(t.Page, out var old) && !ReferenceEquals(t.Frame, old)) });
                }
            }
            finally
            {
                stallsLifetime.Cancel(); await stallProbe;
                var delays = stalls.Order().ToArray(); journal.Evidence(new { Corpus = name, Scenario = "dispatcher-input-priority-probe", N = delays.Length,
                    MedianMs = delays.Length == 0 ? (double?)null : delays[delays.Length / 2], P95Ms = delays.Length < 20 ? (double?)null : delays[(int)Math.Ceiling(delays.Length * .95) - 1],
                    MaxMs = delays.Length == 0 ? (double?)null : delays[^1], ActualClosed = closed });
                if (window is not null && !closed)
                {
                    var cleanup = (Task)window.GetType().GetMethod("CloseOwnedAsync")!.Invoke(window, null)!; await cleanup.WaitAsync(TimeSpan.FromSeconds(60));
                }
            }
            File.Delete(named);
        }
        journal.Evidence(new { Scenario = "wpf-final-cleanup", RemainingPrivateFiles = Directory.Exists(Path.Combine(root, "ui-work")) ? Directory.GetFiles(Path.Combine(root, "ui-work"), "*", SearchOption.AllDirectories).Length : 0 });
    }

    /// <summary>Owns independent synthetic windows through normal close, rapid selection and close with an outstanding render.</summary>
    private static async Task RunLifecycleAsync(string root, string worker, bool navigationFix, bool fullPageCache)
    {
        using var journal = new Journal(root, navigationFix ? "ui-navigation-fix" : fullPageCache ? "ui-full-cache-lifecycle" : "ui-lifecycle");
        journal.Evidence(new { Scenario = "full-page-cache-lifecycle-configuration", Enabled = fullPageCache, MaximumEntries = 8, MaximumBytes = 128L * 1024 * 1024, DefaultChanged = false });
        var items = JsonSerializer.Deserialize<Corpus.Item[]>(await File.ReadAllTextAsync(Path.Combine(root, "corpus.json")))!;
        var opened = new List<(Window Window, DocumentEditorViewModel Model, DocumentEditingHostService Host,
            DocumentEditingOwnerRegistry Registry, ProcessEditingArtifactProvider Provider, CountingRenderer Renderer, string Archive)>();
        var closedWindows = new HashSet<Window>(); var closeRequested = new HashSet<Window>();
        try
        {
            await OpenAsync("mega-8.tif", 0); var heavy = opened[^1]; int before = heavy.Renderer.Calls.Count;
            await heavy.Model.NavigateCommand.ExecuteAsync(EditorPageNavigation.Last);
            var waiting = Stopwatch.StartNew();
            while (heavy.Renderer.Calls.Count == before && waiting.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(5);
            if (heavy.Renderer.Calls.Count == before) throw new TimeoutException();
            await Task.Delay(50);
            journal.Evidence(new { Scenario = "close-render-precondition", OutstandingRendererCalls = heavy.Renderer.Pending,
                ModelRendering = heavy.Model.IsRendering });
            if (heavy.Renderer.Pending == 0) throw new InvalidOperationException();
            await CloseAsync(heavy, "wpf-close-outstanding-render", 0);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                await OpenAsync("small/color.tif", repeat);
                await CloseAsync(opened[^1], "wpf-repeated-normal-close", repeat);
                journal.Evidence(new { Scenario = "post-wpf-close-resources", Iteration = repeat,
                    ManagedRetainedBytes = GC.GetTotalMemory(true), Handles = Process.GetCurrentProcess().HandleCount,
                    RemainingPrivateFiles = Directory.GetFiles(Path.Combine(root, "ui-lifecycle-work"), "*", SearchOption.AllDirectories).Length });
            }
            foreach (string name in new[] { "small/color.tif", "small/document.pdf" })
                await OpenAsync(name, opened.Count);
            journal.Evidence(new { Scenario = "two-independent-wpf-documents", ActualOpenWindows = opened.Count,
                IndependentHosts = true, IndependentProviders = true });
            for (int repeat = 0; repeat < 20; repeat++)
            {
                var current = opened[repeat % 2];
                current.Window.Activate();
                var switched = await journal.MeasureAsync(repeat % 2 == 0 ? "small/color.tif" : "small/document.pdf", "wpf-rapid-page-switch-burst-6", repeat, async () =>
                {
                    for (int n = 0; n < 6; n++)
                    {
                        await current.Model.NavigateCommand.ExecuteAsync(n % 2 == 0 ? EditorPageNavigation.Last : EditorPageNavigation.First);
                        await Task.Delay(20);
                    }
                    if (navigationFix)
                    {
                        var drain = Stopwatch.StartNew();
                        while (Viewport(current.Window).IsWorking && drain.Elapsed < TimeSpan.FromSeconds(2)) await Task.Delay(5);
                        bool refresh = !current.Model.IsClosed && current.Model.CanEdit && current.Model.Frame is null && !Viewport(current.Window).IsWorking;
                        journal.Evidence(new { Scenario = "local-navigation-rendition-recovery", Iteration = repeat, SingleRefreshIssued = refresh,
                            CancelledDemandDrained = !Viewport(current.Window).IsWorking });
                        if (refresh) Viewport(current.Window).Refresh();
                    }
                    else await Task.Delay(1000);
                    journal.Evidence(new { Scenario = "rapid-switch-early-state", CurrentPage = current.Model.CurrentPageNumber,
                        IsClosed = current.Model.IsClosed, CanEdit = current.Model.CanEdit, MissingFrame = current.Model.Frame is null,
                        Availability = current.Model.State?.Availability.ToString(), ViewportWorking = Viewport(current.Window).IsWorking,
                        WindowVisible = current.Window.IsVisible, ModelBusy = current.Model.IsBusy });
                    await SettleAsync(current.Window, current.Model); await NextCompositionAsync();
                    if (current.Model.CurrentPageNumber != 1) throw new InvalidDataException();
                    return current.Model.Frame;
                });
                if (switched is null)
                {
                    var viewport = Viewport(current.Window);
                    var desired = viewport.GetType().GetField("desired", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(viewport);
                    var attempted = viewport.GetType().GetField("attemptedPage", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(viewport);
                    var desiredPage = desired?.GetType().GetProperty("Page")!.GetValue(desired);
                    journal.Evidence(new { Scenario = "rapid-switch-failed-state", CurrentPage = current.Model.CurrentPageNumber,
                        MissingFrame = current.Model.Frame is null, ViewportWorking = viewport.IsWorking,
                        ModelBusy = current.Model.IsBusy, ModelRendering = current.Model.IsRendering,
                        HasRenderError = current.Model.RenderError.Length != 0, HasViewportError = viewport.Status.Length != 0,
                        IsClosed = current.Model.IsClosed, CanEdit = current.Model.CanEdit, Availability = current.Model.State?.Availability.ToString(),
                        AttemptedPageEqualsDesiredPage = Equals(attempted, desiredPage) });
                    var recovered = await journal.MeasureAsync("small/color.tif", "wpf-explicit-refresh-after-rapid-switch-refusal", 0, async () =>
                    { viewport.Refresh(); await SettleAsync(current.Window, current.Model); await NextCompositionAsync(); return current.Model.Frame; });
                    if (recovered is null) throw new InvalidOperationException();
                    break; // Preserve the first product failure; no further burst repetitions.
                }
            }
            while (opened.Count > 0) await CloseAsync(opened[^1], "wpf-independent-normal-close", opened.Count);
        }
        finally
        {
            while (opened.Count > 0) await CloseAsync(opened[^1], "wpf-finally-close", opened.Count);
        }
        foreach (var item in items) if (await Corpus.HashAsync(Path.Combine(root, "corpus", item.Name)) != item.Sha256) throw new InvalidDataException();
        journal.Evidence(new { Scenario = "wpf-lifecycle-final-cleanup", ActualOpenWindows = opened.Count,
            RemainingPrivateFiles = Directory.GetFiles(Path.Combine(root, "ui-lifecycle-work"), "*", SearchOption.AllDirectories).Length });

        async Task OpenAsync(string name, int iteration)
        {
            var item = items.Single(i => i.Name == name); string archive = Path.Combine(root, "ui-lifecycle-archive", Guid.NewGuid().ToString("N"));
            string named = ArchiveImagePath.Resolve(archive, 501, item.Format); Directory.CreateDirectory(Path.GetDirectoryName(named)!);
            File.Copy(Path.Combine(root, "corpus", item.Name), named);
            var ports = new SyntheticPorts(item, archive);
            var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "ui-lifecycle-work"), worker, ports, new ProbeLogger<ProcessEditingArtifactProvider>(journal), 1251);
            var renderer = new CountingRenderer(provider, false);
            var access = new DocumentEditingAccessService(new(ports, NullLogger<DocumentPropertyService>.Instance), ports, NullLogger<DocumentEditingAccessService>.Instance);
            var factory = new DocumentEditingSessionFactory(access, provider, renderer, provider, ports, NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance,
                fullPageCacheOptions: new DocumentFullPageCacheOptions(Enabled: fullPageCache));
            var registry = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            var host = new DocumentEditingHostService(registry, new DiscardSynthetic(), NullLogger<DocumentEditingHostService>.Instance);
            try
            {
                await journal.MeasureAsync(name, "wpf-lifecycle-open-first-present", iteration, async () =>
                {
                    var lease = await host.AcquireAsync(new(new DocumentNodeContext(1), ports.Image), default);
                    var model = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance);
                    var type = typeof(MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
                    var window = (Window)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke([model, NullLoggerFactory.Instance, null, null, null, null]);
                    window.Closing += (_, _) => journal.Evidence(new { Scenario = "wpf-closing-event", Tick = Stopwatch.GetTimestamp(),
                        RequestedByHarness = closeRequested.Contains(window), IsClosed = model.IsClosed, CurrentPage = model.CurrentPageNumber });
                    window.Closed += (_, _) => { closedWindows.Add(window); journal.Evidence(new { Scenario = "wpf-closed-event", Tick = Stopwatch.GetTimestamp(), RequestedByHarness = closeRequested.Contains(window) }); };
                    opened.Add((window, model, host, registry, provider, renderer, named)); window.Show();
                    await SettleAsync(window, model); await NextCompositionAsync(); return model.Frame;
                });
                if (!opened.Any(o => ReferenceEquals(o.Host, host))) throw new InvalidOperationException();
            }
            catch { await host.DisposeAsync(); await registry.DisposeAsync(); await provider.DisposeAsync(); throw; }
        }
        async Task CloseAsync((Window Window, DocumentEditorViewModel Model, DocumentEditingHostService Host,
            DocumentEditingOwnerRegistry Registry, ProcessEditingArtifactProvider Provider, CountingRenderer Renderer, string Archive) current, string scenario, int iteration)
        {
            bool closed = closedWindows.Contains(current.Window); closeRequested.Add(current.Window);
            current.Window.Closed += (_, _) => closed = true;
            try
            {
                await journal.MeasureAsync("synthetic-owned-window", scenario, iteration, async () =>
                {
                    await ((Task)current.Window.GetType().GetMethod("CloseOwnedAsync")!.Invoke(current.Window, null)!).WaitAsync(TimeSpan.FromSeconds(60));
                    if (!closed) throw new InvalidOperationException(); return null;
                });
                if (!closed) throw new InvalidOperationException();
            }
            finally { opened.Remove(current); await current.Host.DisposeAsync(); await current.Registry.DisposeAsync(); await current.Provider.DisposeAsync(); File.Delete(current.Archive); }
        }
    }

    private static async Task SettleAsync(Window window, DocumentEditorViewModel model, bool thumbnails = true)
    {
        var viewport = Viewport(window);
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(90))
        {
            await Task.Delay(10);
            if (model.IsClosed) throw new ObjectDisposedException(nameof(DocumentEditorViewModel));
            if (!model.IsBusy && !model.IsRendering && model.Frame is not null &&
                (!thumbnails || !viewport.IsWorking && model.VisibleThumbnails.Count > 0 && model.VisibleThumbnails.All(t => t.Frame is not null)))
            { await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); return; }
        }
        throw new TimeoutException();
    }
    private static EditorViewportLoadCoordinator Viewport(Window window)
    {
        var surface = window.GetType().GetField("surface", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        return (EditorViewportLoadCoordinator)surface.GetType().GetField("viewport", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
    }
    internal static async Task NextCompositionAsync()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Rendering(object? sender, EventArgs args) => completion.TrySetResult();
        CompositionTarget.Rendering += Rendering;
        try { await completion.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { CompositionTarget.Rendering -= Rendering; }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
    private static Dictionary<string, ImageSource?> ThumbnailBitmaps(ListBox lane) => Descendants(lane).OfType<ListBoxItem>()
        .ToDictionary(row => AutomationProperties.GetAutomationId(row), row => (ImageSource?)Descendants(row).OfType<Image>().Single().Source);
    private static async Task ProbeDispatcherAsync(Dispatcher dispatcher, ConcurrentQueue<double> results, CancellationToken token)
    {
        try
        {
            await Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(10, token); long start = Stopwatch.GetTimestamp();
                    await dispatcher.InvokeAsync(() => results.Enqueue(Stopwatch.GetElapsedTime(start).TotalMilliseconds), DispatcherPriority.Input, token).Task;
                }
            }, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
    private sealed class DiscardSynthetic : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard); }
    private sealed class CountingRenderer(ProcessEditingArtifactProvider provider, bool localExperiment) : IEditingArtifactRenderer, IEditingArtifactCacheValidator
    {
        internal sealed record Call(int Page, int Width, int Height);
        internal readonly ConcurrentQueue<Call> Calls = new();
        private int pending;
        internal int Pending => Volatile.Read(ref pending);
        private readonly LocalThumbnailExperiment experiment = new(provider);
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token) => provider.IsCacheSourceCurrentAsync(source, token);
        public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int width, int height, CancellationToken token)
        {
            Interlocked.Increment(ref pending);
            try
            {
            void Native() => Calls.Enqueue(new(page.SourcePageIndex, width, height));
            if (localExperiment) return await experiment.RenderAsync(source, page, annotations, view, width, height, token, Native);
            Native(); return await provider.RenderAsync(source, page, annotations, view, width, height, token);
            }
            finally { Interlocked.Decrement(ref pending); }
        }
    }
    internal sealed class SyntheticPorts : IDocumentContentReader, IArchiveLocationProvider, IDocumentPropertyStore, IEditingAnnotationAuthorReader
    {
        private readonly string archive;
        internal volatile bool Revoked;
        internal DocumentImageMetadata Image { get; }
        internal SyntheticPorts(Corpus.Item item, string archive)
        { this.archive = archive; var date = new DateTime(2026, 10, 7); Image = new(501, 1, date, 1, date, 1, 1, date, 1, item.Format, item.Pages, item.Bytes, null, ""); }
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentContentSnapshot?>(new(1, 501, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int page, CancellationToken token) => Task.FromResult<DocumentImagePage?>(new(Image, 0));
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Synthetic", archive, true)]);
        Task<DocumentPropertySnapshot?> IDocumentPropertyStore.ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { var date = new DateTime(2026, 10, 7); return Task.FromResult<DocumentPropertySnapshot?>(Revoked ? null : new(1, 1, new(10, "Synthetic", "SYN-1", new(2026, 10, 7), false, "Synthetic"), date, 1, 1, date, date, [], [], false, true, 0, DocumentPropertyFields.All)); }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new NotSupportedException();
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(1, "synthetic-author"));
    }
}
