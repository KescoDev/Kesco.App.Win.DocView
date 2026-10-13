using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

internal static partial class Program
{
    internal sealed class RowProjection : IDisposable
    {
        private readonly StackPanel panel = new();
        private readonly Type type;
        private readonly object? cache;
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageSource, object> seen = new();
        private long baselineCreations;
        internal long Creations
        {
            get
            {
                if (cache is not null) return (long)cache.GetType().GetProperty("Creations", Hidden)!.GetValue(cache)!;
                foreach (var source in Visuals(panel).OfType<Image>().Select(i => i.Source).OfType<ImageSource>())
                    if (!seen.TryGetValue(source, out _)) { seen.Add(source, new()); baselineCreations++; }
                return baselineCreations;
            }
        }
        internal RowProjection(bool editor)
        {
            type = Wpf.GetType(editor ? "DocView.Presentation.Wpf.EditorThumbnailLane+PageItem" : "DocView.Presentation.Wpf.ThumbnailLane+PageItem", true)!;
            var cacheType = Wpf.GetType("DocView.Presentation.Wpf.ThumbnailBitmapCache57");
            if (cacheType is not null) cache = Activator.CreateInstance(cacheType, true);
            Window.Content = panel;
        }
        internal void Bind<T>(IReadOnlyList<T> rows)
        {
            while (panel.Children.Count < Math.Min(rows.Count, 4)) panel.Children.Add((UIElement)Activator.CreateInstance(type, Hidden, null, cache is null ? [] : [cache], CultureInfo.InvariantCulture)!);
            for (int i = 0; i < panel.Children.Count; i++)
            {
                var element = panel.Children[i];
                if (i < rows.Count)
                {
                    if (rows[i] is PageThumbnail page) type.GetMethod("SetIndex", Hidden)!.Invoke(element, [page.PageIndex]);
                    type.GetMethod("Bind", Hidden)!.Invoke(element, [rows[i]]);
                }
                else type.GetMethod("Bind", Hidden)!.Invoke(element, [null]);
            }
        }
        public void Dispose() { foreach (var child in panel.Children) type.GetMethod("Bind", Hidden)!.Invoke(child, [null]); Window.Content = null; }
    }
    internal static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static async Task NavigationProof()
    {
        Stage = "Viewer image selection";
        string sourceRoot = Path.Combine(Root, "navigation"); Directory.CreateDirectory(sourceRoot);
        string source = ArchiveImagePath.Resolve(sourceRoot, 1, "PDF"); Directory.CreateDirectory(Path.GetDirectoryName(source)!); Fixtures.Pdf(source, 20);
        var image = new DocumentImageMetadata(1, 1, new(2026, 1, 1), 1, new(2026, 1, 1), 1, 0, default, 1, "PDF", 20, new FileInfo(source).Length, null, "");
        var reader = new FixtureReader(image, sourceRoot);
        await using var renderer = new ProcessPageRenderer(Worker, NullLogger<ProcessPageRenderer>.Instance);
        var counted = new CountedViewer(renderer); var catalog = new DocumentContentCatalog(reader, reader, counted, NullLogger<DocumentContentCatalog>.Instance);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(Scope, new(1, "synthetic", "PDF", "", null, "", 0, 1, default, default), Token);
        Console.WriteLine($"Navigation image selected; frame={preview.Frame is not null}; status={preview.Status}; image={preview.SelectedImage?.ImageId}");
        var laneType = Wpf.GetType("DocView.Presentation.Wpf.ThumbnailLane", true)!;
        var lane = (FrameworkElement)Activator.CreateInstance(laneType, Hidden, null, [preview, NullLogger.Instance], CultureInfo.InvariantCulture)!;
        void Update(object? sender, PropertyChangedEventArgs args) => laneType.GetMethod("Update", Hidden)!.Invoke(lane, null);
        preview.PropertyChanged += Update; Window.Content = lane; Update(null, new(null)); await Layout();
        var list = (ListBox)laneType.GetField("pages", Hidden)!.GetValue(lane)!;
        try
        {
            Stage = "Viewer lane containers";
            await Until(() => list.Items.Count == 20 && list.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem);
            list.SelectedIndex = 0; ((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0)).Focus();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            counted.BeforePage = _ => release.Task; var pending = preview.GoToPageAsync("2");
            Stage = "Viewer delayed arrows";
            int selectedDuring = 0;
            for (int i = 0; i < 5; i++)
            {
                var target = Keyboard.FocusedElement as UIElement ?? list;
                target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, Key.Down) { RoutedEvent = Keyboard.KeyDownEvent });
                selectedDuring = list.SelectedIndex;
            }
            counted.BeforePage = null; release.TrySetResult(); await pending; await Until(() => !preview.IsBusy); await Layout();
            bool stable = selectedDuring >= 5 && preview.PageIndex == selectedDuring && list.SelectedIndex == selectedDuring;
            Results.Add(new { Name = "ViewerDelayedRoutedArrows", Passed = stable, SelectedDuring = selectedDuring, Committed = preview.PageIndex, SelectedAfter = list.SelectedIndex });
            if (typeof(PreviewViewModel).GetProperty("NavigationPageIndex") is not null) Check(stable, "LatestViewerKeyboardIntent");
            foreach (var key in new[] { Key.Home, Key.End, Key.Home, Key.PageDown, Key.PageUp })
            {
                Stage = "Viewer key " + key;
                var target = Keyboard.FocusedElement as UIElement ?? list;
                target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
                await Until(() => !preview.IsBusy); await Layout();
                Check(preview.PageIndex == list.SelectedIndex, "ViewerKey:" + key);
            }
            await preview.GoToPageAsync("4"); await Layout(); Check(list.SelectedIndex == 3, "NumberToLane");
            await preview.ChangePageAsync(1); await Layout(); Check(list.SelectedIndex == 4, "ToolbarToLane");
        }
        finally { preview.PropertyChanged -= Update; await ((IAsyncDisposable)lane).DisposeAsync(); Window.Content = null; }

        await using var artifacts = new ProcessEditingArtifactProvider(Path.Combine(sourceRoot, "private"), Worker, reader, NullLogger<ProcessEditingArtifactProvider>.Instance);
        using var choice = artifacts.RegisterImport(source); var prepared = await artifacts.OpenImportAsync(choice.Selection, Token);
        await using var owner = await LocalDocumentEditingOwner.OpenAsync(Guid.NewGuid(), prepared, ct => Task.FromResult(DocumentEditingAvailability.Available),
            artifacts, artifacts, artifacts, new Authors(), NullLogger<DocumentEditingSession>.Instance, Token);
        await using var lifetime = new LocalEditorViewLifetime(owner, new Drafts());
        await using var editor = new DocumentEditorViewModel(lifetime, NullLogger<DocumentEditorViewModel>.Instance); await Until(() => editor.CanEdit);
        Stage = "Editor lane keyboard";
        var editorType = Wpf.GetType("DocView.Presentation.Wpf.EditorThumbnailLane", true)!;
        var editorLane = (ListBox)Activator.CreateInstance(editorType, Hidden, null, [editor], CultureInfo.InvariantCulture)!;
        Window.Content = editorLane; await Layout();
        try
        {
            editorLane.SelectedIndex = 0; ((ListBoxItem)editorLane.ItemContainerGenerator.ContainerFromIndex(0)).Focus();
            for (int i = 0; i < 6; i++)
            {
                var target = Keyboard.FocusedElement as UIElement ?? editorLane;
                target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editorLane), 0, Key.Down) { RoutedEvent = Keyboard.KeyDownEvent });
            }
            Check(editor.ActivePage?.Id == ((EditingPage)editorLane.SelectedItem).Id, "EditorRoutedArrows");
            foreach (var key in new[] { Key.Home, Key.End, Key.Home, Key.PageDown, Key.PageUp })
            {
                var target = Keyboard.FocusedElement as UIElement ?? editorLane;
                target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editorLane), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
                await Layout();
                Check(editor.ActivePage?.Id == ((EditingPage)editorLane.SelectedItem).Id, "EditorKey:" + key);
            }
            ModifiedKey(editorLane, Key.Home, ModifierKeys.None);
            await Layout();
            Check(editorLane.SelectedIndex == 0 && editorLane.IsKeyboardFocusWithin, "EditorRangeAnchorHome");
            ModifiedKey(editorLane, Key.Down, ModifierKeys.Shift);
            await Layout();
            int firstFocus = editorLane.ItemContainerGenerator.IndexFromContainer((DependencyObject)Keyboard.FocusedElement);
            ModifiedKey(editorLane, Key.Down, ModifierKeys.Shift);
            await Layout();
            int secondFocus = editorLane.ItemContainerGenerator.IndexFromContainer((DependencyObject)Keyboard.FocusedElement);
            // Down follows the actual tile grid (three columns at this width), not a one-column assumption.
            Check(firstFocus > 0 && secondFocus > firstFocus && editor.SelectedPages.Count == secondFocus + 1 &&
                editorLane.SelectedItems.Cast<EditingPage>().Select(p => editorLane.Items.IndexOf(p)).Order().SequenceEqual(Enumerable.Range(0, secondFocus + 1)),
                "EditorRoutedShiftExtendsActualGridRange");
            var range = editor.SelectedPages.ToHashSet();
            ModifiedKey(editorLane, Key.Down, ModifierKeys.Control);
            await Layout();
            int ctrlFocus = editorLane.ItemContainerGenerator.IndexFromContainer((DependencyObject)Keyboard.FocusedElement);
            Check(ctrlFocus > secondFocus && range.SetEquals(editor.SelectedPages), "EditorRoutedCtrlMovesFocusWithoutLosingRange");
            // Also exercise the public extended-selection collection reconciliation seam.
            editorLane.SelectedItems.Add(editor.Pages[0]); editorLane.SelectedItems.Add(editor.Pages[1]);
            var selected = editor.SelectedPages.ToHashSet(); await editor.SetThumbnailViewportAsync(editor.Pages.Take(4).Select(p => p.Id).ToArray(), Token);
            Check(selected.SetEquals(editor.SelectedPages) && editorLane.SelectedItems.Count == selected.Count, "EditorExtendedSelectionSurvivesThumbnailCompletion");
            await editor.NavigateCommand.ExecuteAsync(EditorPageNavigation.Last); await Layout();
            Check(editorLane.SelectedItems.Count == 1 && editorLane.SelectedItem == editor.Pages[^1], "EditorToolbarFinalSelection");
        }
        finally { ((IDisposable)editorLane).Dispose(); Window.Content = null; }
        if (typeof(PreviewViewModel).GetMethod("RefreshOverlaysAsync") is not null) await OverlayPaintProof();
    }

    private static void ModifiedKey(ListBox list, Key key, ModifierKeys modifiers)
    {
        byte[] previous = new byte[256]; if (!GetKeyboardState(previous)) throw new InvalidOperationException("Own keyboard state unavailable");
        var current = (byte[])previous.Clone();
        current[16] = current[160] = (byte)((modifiers & ModifierKeys.Shift) != 0 ? 128 : 0);
        current[17] = current[162] = (byte)((modifiers & ModifierKeys.Control) != 0 ? 128 : 0);
        try
        {
            if (!SetKeyboardState(current)) throw new InvalidOperationException("Own modifier state unavailable");
            Check(Keyboard.Modifiers == modifiers, "RoutedModifierState:" + modifiers);
            var target = Keyboard.FocusedElement as UIElement ?? list;
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        }
        finally { SetKeyboardState(previous); }
    }
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] states);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] states);

    private static async Task OverlayPaintProof()
    {
        Stage = "Actual WPF overlay pixels";
        var image = new DocumentImageMetadata(1, 1, new(2026, 1, 1), 1, new(2026, 1, 1), 1, 0, default, 1, "PDF", 3, 1, null, "");
        var reader = new FixtureReader(image, Root); var overlay = new FixtureOverlay57();
        var catalog = new DocumentContentCatalog(reader, reader, new PixelRenderer57(), NullLogger<DocumentContentCatalog>.Instance, overlays: overlay);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(Scope, new(1, "stamp fixture", "PDF", "", null, "", 0, 1, default, default), Token);
        var type = Wpf.GetType("DocView.Presentation.Wpf.DocumentContentSurface")!;
        var ctor = type.GetConstructors(Hidden).Single();
        var args = ctor.GetParameters().Select(p => p.ParameterType == typeof(PreviewViewModel) ? (object)preview :
            p.ParameterType == typeof(ILogger) ? NullLogger.Instance : p.DefaultValue).ToArray();
        var surface = (FrameworkElement)ctor.Invoke(args); Window.Content = surface; await Layout();
        try
        {
            var page = (Image)type.GetField("page", Hidden)!.GetValue(surface)!;
            byte[] pixels = new byte[4]; ((BitmapSource)page.Source).CopyPixels(pixels, 4, 0);
            Check(pixels[0] == 255, "DisplayedStampFixtureBeforeRefresh");
            await preview.LoadThumbnailsAsync([0, 1, 2], token: Token);
            var frames = preview.Thumbnails!.Visible.Select(row => row.Frame).ToArray();
            long decodes = preview.Thumbnails.DecodeCount;
            overlay.Visible = false;
            var refreshed = (Task<bool>)typeof(PreviewViewModel).GetMethod("RefreshOverlaysAsync")!.Invoke(preview, [new DocumentSignatureScope(Scope, 1, 1), Token])!;
            Check(await refreshed, "OverlayRefreshSucceeded"); await Layout();
            ((BitmapSource)page.Source).CopyPixels(pixels, 4, 0);
            Check(pixels[0] == 0, "ActualDisplayedStampPixelsRemovedWithoutF5");
            Check(decodes == preview.Thumbnails.DecodeCount && frames.Zip(preview.Thumbnails.Visible).All(p => ReferenceEquals(p.First, p.Second.Frame)), "DisplayedRefreshRetainsBaseThumbnailFrames");
            int selected = preview.PageIndex;
            foreach (var box in Visuals(surface).OfType<TextBox>())
                box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), 0, Key.Left) { RoutedEvent = Keyboard.KeyDownEvent });
            Check(preview.PageIndex == selected && !preview.IsBusy, "TextInputArrowDoesNotNavigateDocument");
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); Window.Content = null; }
    }
    private sealed class PixelRenderer57 : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int w, int h, int rotation, CancellationToken token) => Task.FromResult(new PageFrame(3, 1, 1, [0, 0, 0, 255], 0));
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int w, int h, int rotation, CancellationToken token) => Task.FromResult(new PageFrame(3, 1, 1, [0, 0, 0, 255], 0) { Purpose = PageRenderPurpose.Thumbnail });
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class FixtureOverlay57 : IDocumentPageOverlayComposer
    {
        internal bool Visible = true;
        public Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata image, int page, int view, int stored, PageFrame frame, CancellationToken token) =>
            Task.FromResult(frame with { Pixels = [(byte)(Visible ? 255 : 0), 0, 0, 255] });
    }
}
