using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class UiContracts
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static async Task CheckAsync(Window owner, string? applicationExecutable, string evidence)
    {
        var assembly = owner.GetType().Assembly;
        var store = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
        store.Set(new(1, 10, false, [new DocumentImageMetadata(10, 1, new(2026, 10, 1), 1, new(2026, 10, 1), 1, 1, new(2026, 10, 1), 1, "TIF", 3, 1000, null, "")]));
        var renderer = new Renderer();
        await using var preview = new PreviewViewModel(new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance));
        await preview.SelectContextAsync(new WorkDocumentContext(new(1)), new(1, "Document", "Type", "1", null, "", 0, 10, default, default));
        await using var history = new WorkHistoryViewModel(new WorkHistory(null!));
        var signatureStore = new SignatureStore();
        await using var signaturePanel = new DocumentSignaturePanelViewModel(preview, () => 1, (scope, employee) =>
            new(new DocumentSignatureService(signatureStore, NullLogger<DocumentSignatureService>.Instance), null!, null!, null!, history,
                scope, employee, NullLogger<DocumentSignaturesViewModel>.Instance), NullLogger<DocumentSignaturePanelViewModel>.Instance);
        var ctor = assembly.GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!.GetConstructors(Flags).Single();
        var parameters = ctor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        values[0] = preview; values[1] = NullLogger.Instance;
        values[Array.FindIndex(parameters, p => p.Name == "signaturePanel")] = signaturePanel;
        var surface = (FrameworkElement)ctor.Invoke(values);
        var window = new Window { Owner = owner, Width = 800, Height = 600, Content = surface };
        window.Show(); await Task.Delay(150); window.UpdateLayout();
        try
        {
            var variants = (ListView)Field(surface, "variants");
            var signatures = (FrameworkElement)Field(surface, "signatures");
            var header = (Grid)Field(surface, "contentHeader");
            var signatureRows = (ListView)Field(signatures, "rows");
            if (signatureRows.Items.Count != 2 || variants.Items.Count != 1 || variants.ActualWidth < 80 ||
                Math.Abs(variants.ActualWidth + signatures.ActualWidth + 4 - surface.ActualWidth) > 4 ||
                Math.Abs(header.ActualHeight - 50) > 1 || header.ColumnDefinitions[2].Width != GridLength.Auto)
                throw new InvalidOperationException($"Legacy panel geometry failed: variants={variants.ActualWidth}, signatures={signatures.ActualWidth}, header={header.ActualHeight}, rows={signatureRows.Items.Count}");
            if (Visuals(signatures).OfType<TextBlock>().Any(text => text.IsVisible && text.Text.StartsWith("Подписи ", StringComparison.Ordinal)) ||
                Visuals(signatures).OfType<Button>().Any(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) == "Signatures.Reload"))
                throw new InvalidOperationException("Non-legacy signature title or reload button remains");
            Capture(window, Path.Combine(evidence, "legacy-panels-wide.png"));
            var next = Visuals(surface).OfType<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) == "Preview.Next");
            var image = (Image)Field(surface, "page"); var pixels = image.Source;
            var color = next.Foreground; double opacity = next.Opacity;
            renderer.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var navigation = preview.NextCommand.ExecuteAsync(); await Task.Delay(50); window.UpdateLayout();
            if (next.IsEnabled || !ReferenceEquals(pixels, image.Source) || next.Foreground != color || next.Opacity != opacity || !surface.IsEnabled)
                throw new InvalidOperationException("Navigation faded or cleared the retained page, or allowed duplicate input");
            renderer.Release.TrySetResult(); await navigation;
            if (preview.PageIndex != 1) throw new InvalidOperationException("Toolbar navigation did not commit the next page");
            window.Width = 450; await Task.Delay(50); window.UpdateLayout();
            if (variants.ActualWidth < 80 || signatures.ActualWidth > surface.ActualWidth - 80 ||
                Math.Abs(variants.ActualWidth + signatures.ActualWidth + 4 - surface.ActualWidth) > 4)
                throw new InvalidOperationException("Variant width exceeded the resized container");
            Capture(window, Path.Combine(evidence, "legacy-panels-narrow.png"));
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Close(); }

        var preferences = new Preferences();
        await using var settings = new WorkflowSettingsViewModel(preferences, NullLogger.Instance);
        await settings.ReloadAsync();
        Func<CancellationToken, Task<IReadOnlyList<string>>> list = async token =>
        {
            if (applicationExecutable is null) return ["Microsoft Print to PDF"];
            var result = await new NativePrintProcess(applicationExecutable).ExecuteAsync(new("list"), token);
            if (result.Issue != DeliveryIssue.None || result.Printers is null) throw new InvalidOperationException("Installed printer catalog unavailable");
            return result.Printers;
        };
        var settingsWindow = (Window)assembly.GetType("DocView.Presentation.Wpf.WorkflowSettingsWindow", true)!.GetConstructors(Flags).Single().Invoke([settings, list]);
        settingsWindow.Owner = owner; settingsWindow.Show();
        try
        {
            await Task.Delay(50);
            if (Field(settingsWindow, "printerLoading") is Task loading) await loading;
            var printer = (ComboBox)Field(settingsWindow, "printer");
            if (printer.IsEditable || printer.SelectedValue as string != "Unavailable domain queue" || printer.Items.Count < 2)
                throw new InvalidOperationException("Printer picker lost the saved domain queue or stayed editable");
            printer.SelectedIndex = 0;
        }
        finally { await (Task)settingsWindow.GetType().GetMethod("CloseOwnedAsync", Flags)!.Invoke(settingsWindow, null)!; }
        if (preferences.Writes != 0) throw new InvalidOperationException("Cancelling printer selection wrote preferences");
    }
    static object Field(object target, string name) => target.GetType().GetField(name, Flags)!.GetValue(target)!;
    static void Capture(Window window, string path)
    {
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        image.Render(window);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var output = File.Create(path); png.Save(output);
    }
    static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    { yield return root; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child; }
    sealed class Renderer : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal TaskCompletionSource? Release;
        public async Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token)
        { if (Release is not null) await Release.Task.WaitAsync(token); return new(3, 1, 1, [0, 0, 0, 255], 0); }
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token)
            => Task.FromResult(new PageFrame(3, 1, 1, [0, 0, 0, 255], 0) { Purpose = PageRenderPurpose.Thumbnail });
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    sealed class Preferences : IWorkflowPreferenceStore
    {
        internal int Writes;
        public Task<WorkflowPreferences> ReadAsync(CancellationToken token) => Task.FromResult(new WorkflowPreferences(PersonPrinter: "Unavailable domain queue"));
        public Task<bool> SaveAsync(WorkflowPreferences original, WorkflowPreferences next, CancellationToken token) { Writes++; return Task.FromResult(true); }
    }
    sealed class SignatureStore : IDocumentSignatureStore
    {
        public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token)
        {
            var now = new DateTime(2026, 10, 13, 12, 0, 0);
            var properties = new DocumentPropertySnapshot(scope.DocumentId, 1, new(1, "", "1", null, false, ""), null,
                1, 2, now, now, [], [], false, false, 0, DocumentPropertyFields.All);
            return Task.FromResult<DocumentSignatureSnapshot?>(new(scope, properties, "fixture", "", 0,
                [new(-1, 1, 1, now, null, "Создан", "Nick", "Nick", false), new(0, 2, 2, now, null, "Изменён", "admin", "admin", false)],
                [new(1, "Nick")], -1));
        }
        public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token) => throw new InvalidOperationException("No writes in visual proof");
        public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int id, bool financial, CancellationToken token) => throw new InvalidOperationException("No writes in visual proof");
        public Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token) => throw new InvalidOperationException("No messages in visual proof");
    }
}
