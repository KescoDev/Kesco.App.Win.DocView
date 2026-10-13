using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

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
            // Extended selection uses the same WPF collection/Core reconciliation seam; these are not physical Ctrl/Shift presses.
            editorLane.SelectedItems.Add(editor.Pages[0]); editorLane.SelectedItems.Add(editor.Pages[1]);
            var selected = editor.SelectedPages.ToHashSet(); await editor.SetThumbnailViewportAsync(editor.Pages.Take(4).Select(p => p.Id).ToArray(), Token);
            Check(selected.SetEquals(editor.SelectedPages) && editorLane.SelectedItems.Count == selected.Count, "EditorExtendedSelectionSurvivesThumbnailCompletion");
            await editor.NavigateCommand.ExecuteAsync(EditorPageNavigation.Last); await Layout();
            Check(editorLane.SelectedItems.Count == 1 && editorLane.SelectedItem == editor.Pages[^1], "EditorToolbarFinalSelection");
        }
        finally { ((IDisposable)editorLane).Dispose(); Window.Content = null; }
    }
}
