using System.Reflection;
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
    internal static async Task CheckAsync(Window owner, string? applicationExecutable)
    {
        var assembly = owner.GetType().Assembly;
        var store = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
        store.Set(new(1, 10, false, [new DocumentImageMetadata(10, 1, new(2026, 10, 1), 1, new(2026, 10, 1), 1, 1, new(2026, 10, 1), 1, "TIF", 3, 1000, null, "")]));
        var renderer = new Renderer();
        await using var preview = new PreviewViewModel(new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance));
        await preview.SelectContextAsync(new WorkDocumentContext(new(1)), new(1, "Document", "Type", "1", null, "", 0, 10, default, default));
        var ctor = assembly.GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!.GetConstructors(Flags).Single();
        var parameters = ctor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        values[0] = preview; values[1] = NullLogger.Instance;
        var surface = (FrameworkElement)ctor.Invoke(values);
        var window = new Window { Owner = owner, Width = 800, Height = 600, Content = surface };
        window.Show(); await Task.Delay(150); window.UpdateLayout();
        try
        {
            var variants = (ListView)Field(surface, "variants");
            if (variants.Items.Count != 1 || variants.ActualWidth > 190 || variants.ActualWidth < 100)
                throw new InvalidOperationException($"Single variant did not fit its tile: {variants.ActualWidth}");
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
            if (variants.ActualWidth > 190 || variants.ActualWidth > surface.ActualWidth)
                throw new InvalidOperationException("Variant width exceeded the resized container");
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
}
