using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Finite real-view fixture for long variant/signature captions, independent of unavailable SQL admission.</summary>
/// <remarks>Uses public controllers and synthetic readonly ports. No private model state, replacement bindings,
/// product configuration or signature action is used. Native capture is delegated to the unchanged supervised driver.</remarks>
internal static class ViewerEdgeProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect value);
    private static string directory = "", phase = "initializing";
    private static readonly string LongName = string.Join(" ", Enumerable.Repeat("Тестовое длинное синтетическое имя для проверки полного текста", 4));
    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0]; SetProcessDpiAwarenessContext(new(-4));
        var app = new System.Windows.Application(); var code = 1;
        var window = new Window
        {
            Title = "DocView synthetic viewer edge fixture",
            Width = 650,
            Height = 470,
            FontFamily = new FontFamily("Microsoft Sans Serif"),
            FontSize = 11,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        AutomationProperties.SetAutomationId(window, "DocView.ViewerEdgeFixture");
        window.Loaded += async (_, _) =>
        {
            try { await Run(window); code = 0; }
            catch (Exception error) { Json("probe-result.json", new { Success = false, Phase = phase, ExceptionType = error.GetType().Name }); }
            finally { window.Close(); app.Shutdown(code); }
        };
        app.Run(window); return code;
    }
    private static async Task Run(Window window)
    {
        var store = new SimulatedDocumentContent((_, _, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        var at = new DateTime(2026, 10, 1, 12, 30, 0, DateTimeKind.Utc);
        DocumentImageMetadata Image(int id, int? printed) => new(id, 1, at, 1, at, 1, 1, at, 1, "PDF", 3, 1000, printed, printed is null ? "" : LongName);
        store.Set(new(1, 10, false, [Image(10, null), Image(11, 3)]));
        await using var renderer = new SimulatedContentRenderer();
        await using var preview = new PreviewViewModel(new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance));
        var archive = new SimulatedArchiveReader(); var work = new WorkBatchService(archive, NullLogger<WorkBatchService>.Instance);
        var read = new MessageReadService(archive, NullLogger<MessageReadService>.Instance);
        await using var history = new WorkHistoryViewModel(new WorkHistory(work, messages: read));
        var signatures = new SignatureStore(); var service = new DocumentSignatureService(signatures, NullLogger<DocumentSignatureService>.Instance);
        var followups = new SignaturePostCommitService(service, read, work, NullLogger<SignaturePostCommitService>.Instance);
        var prompts = new NoMutationPrompts();
        var panel = new DocumentSignaturePanelViewModel(preview, () => 1,
            (scope, employee) => new(service, followups, prompts, prompts, history, scope, employee, NullLogger<DocumentSignaturesViewModel>.Instance),
            NullLogger<DocumentSignaturePanelViewModel>.Instance);
        var views = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll"));
        var type = views.GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!;
        var surface = (FrameworkElement)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
            [preview, NullLogger.Instance, null, null, null, false, panel, null, null, null], null)!;
        window.Content = surface;
        try
        {
            await preview.SelectContextAsync(new WorkDocumentContext(new(1)), new(1, LongName, "Тестовый тип", "Т-001", null, "", 0, 10, default, default));
            await Until(() => preview.IsImageReady);
            Json("phase-plan.json", new[] { "viewer-long-collapsed", "viewer-long-expanded", "viewer-minimum-expanded" });
            await Phase(window, "viewer-long-collapsed");
            if (signatures.Reads != 0) throw new InvalidOperationException("Collapsed signature panel read");
            var expander = All<Expander>(surface).Single(x => AutomationProperties.GetAutomationId(x) == "Signatures.Panel");
            expander.IsExpanded = true; await Until(() => panel.Active?.State == DocumentSignatureEditorState.Viewing);
            if (panel.Active!.Snapshot?.Rows.Length != 2) throw new InvalidOperationException("Actual signature rows unavailable");
            await Phase(window, "viewer-long-expanded");
            window.Width = 450; window.Height = 360; await Phase(window, "viewer-minimum-expanded");
            expander.IsExpanded = false;
            if (signatures.Writes != 0) throw new InvalidOperationException("Unexpected signature write");
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
        Json("probe-result.json", new { Success = true, SignatureReads = signatures.Reads, SignatureWrites = signatures.Writes, Disposal = "surface/panel disposed; renderer/preview/history scoped and drained before process exit", LegacyRuntimeMatched = false });
    }
    private static async Task Phase(Window window, string id)
    {
        phase = id; window.UpdateLayout(); await Task.Delay(100);
        var handle = new WindowInteropHelper(window).Handle; GetClientRect(handle, out var client);
        var controls = All<FrameworkElement>(window).Where(x => x.IsVisible && AutomationProperties.GetAutomationId(x).Length > 0).Select(x =>
        {
            var rect = x.TransformToAncestor(window).TransformBounds(new System.Windows.Rect(0, 0, x.ActualWidth, x.ActualHeight));
            return new { Id = AutomationProperties.GetAutomationId(x), x.IsEnabled, rect.X, rect.Y, rect.Width, rect.Height };
        }).ToArray();
        Json(id + ".json", new { Phase = id, Kind = "HOST_SYNTHETIC", WindowHandle = handle.ToInt64(), Dpi = GetDpiForWindow(handle), ClientWidth = client.Right - client.Left, ClientHeight = client.Bottom - client.Top, Controls = controls });
        File.WriteAllText(Path.Combine(directory, id + ".ready"), "ready");
        await Until(() => File.Exists(Path.Combine(directory, id + ".release")), 60);
    }
    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    { if (root is T item) yield return item; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in All<T>(VisualTreeHelper.GetChild(root, i))) yield return child; }
    private static async Task Until(Func<bool> ready, int seconds = 10)
    { var watch = Stopwatch.StartNew(); while (!ready()) { if (watch.Elapsed.TotalSeconds >= seconds) throw new TimeoutException("Synthetic viewer deadline"); await Task.Delay(25); } }
    private static void Json(string name, object value) => File.WriteAllText(Path.Combine(directory, name), JsonSerializer.Serialize(value));
    private sealed class SignatureStore : IDocumentSignatureStore
    {
        internal int Reads, Writes;
        public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Reads++;
            var at = new DateTime(2026, 10, 1, 12, 30, 0, DateTimeKind.Utc);
            var properties = new DocumentPropertySnapshot(1, 1, new(1, "Синтетический документ", "Т-001", new(2026, 10, 1), false, ""), at, 1, 1, at, at, [], [], false, true, 0, DocumentPropertyFields.All);
            return Task.FromResult<DocumentSignatureSnapshot?>(new(scope, properties, "synthetic-content", "synthetic-finance", 0,
                [new(-1, 1, 1, at, null, "Создал", LongName, LongName, false), new(0, 1, 1, at, null, "Изменил", LongName, LongName, false)],
                [new(1, LongName[..180])], 2));
        }
        public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token) { Writes++; throw new InvalidOperationException("Visual fixture cannot add signatures"); }
        public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int id, bool financial, CancellationToken token) { Writes++; throw new InvalidOperationException("Visual fixture cannot remove signatures"); }
        public Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token) => Task.FromResult<string?>(null);
    }
    private sealed class NoMutationPrompts : ISignatureDocumentPreparation, IDocumentSignatureInteraction
    {
        public Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token) => Task.FromResult(false);
        public Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, CancellationToken token) => Task.FromResult<DocumentSignatureIntent?>(null);
        public Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row, CancellationToken token) => Task.FromResult(new DocumentSignatureRemovalChoice(false, false));
        public Task OpenMessageAsync(int document, string text, CancellationToken token) => throw new InvalidOperationException("Visual fixture cannot open messages");
    }
}
