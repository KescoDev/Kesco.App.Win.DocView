using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static int Visuals(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Width = 760, Height = 540, Title = "DocView A50 owned preview visual proof" };
        var store = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
        store.Set(new(1, 10, true, Enumerable.Range(10, 100).Select(id => new DocumentImageMetadata(id, 1, DateTime.UnixEpoch.AddDays(id), 1,
            DateTime.UnixEpoch, 1, 1, DateTime.UnixEpoch, 1, "TIF", 1, 100, null, "")).ToArray()));
        var renderer = new VisualRenderer();
        var preview = new PreviewViewModel(new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance));
        var signatureFixture = new SignatureFixture();
        var profileIds = new List<int>();
        var signatures = new DocumentSignaturePanelViewModel(preview, () => 1, signatureFixture.Create, NullLogger<DocumentSignaturePanelViewModel>.Instance,
            openEmployee: (id, token) => { token.ThrowIfCancellationRequested(); profileIds.Add(id); return Task.CompletedTask; });
        object? surface = null; string? failure = null; var cases = new List<object>();
        window.Loaded += async (_, _) =>
        {
            try
            {
                await preview.SelectContextAsync(new DocumentNodeContext(1), new(1, "Fixture", "Type", "1", null, "", 0, 10, default, default));
                var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.DocumentContentSurface")!;
                surface = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                    [preview, NullLogger.Instance, null, null, null, false, signatures, null, null, null, false], null)!;
                window.Content = surface;
                foreach (int width in new[] { 760, 420 })
                {
                    window.Width = width; window.UpdateLayout();
                    await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    var variants = Descendants(window).OfType<ListView>().Single(view => AutomationProperties.GetAutomationId(view) == "Preview.Variants");
                    var zoom = Descendants(window).OfType<ComboBox>().Single(view => AutomationProperties.GetAutomationId(view) == "Preview.ZoomMode");
                    var signatureRows = Descendants(window).OfType<ListView>().Single(view => AutomationProperties.GetAutomationId(view) == "Signatures.Rows");
                    if (signatures.Active?.Scope.ImageId != 10 || signatureRows.Items.Count != 3)
                        throw new InvalidOperationException($"ActualSignaturePaneScopeOrRowsMissing image={signatures.Active?.Scope.ImageId}, rows={signatureRows.Items.Count}, state={signatures.Active?.State}, status={signatures.Active?.Status}, panel={signatures.Status}");
                    var signedRow = (DependencyObject)signatureRows.ItemContainerGenerator.ContainerFromItem(signatureRows.Items.Cast<DocumentSignatureRow>().Single(row => row.Id == 71));
                    foreach (int id in new[] { 1, 2 })
                    {
                        var link = Descendants(signedRow).OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "Signatures.Employee." + id);
                        if (!link.Command.CanExecute(link.CommandParameter)) throw new InvalidOperationException("EmployeeLinkDisabled");
                        await ((AsyncUiCommand)link.Command).ExecuteAsync(link.CommandParameter);
                        if (profileIds.Last() != id) throw new InvalidOperationException("EmployeeLinkIdentityChanged");
                    }
                    if (variants.Items.Count != 101 || !zoom.IsEnabled) throw new InvalidOperationException("VariantsOrZoomMissing");
                    variants.ScrollIntoView(variants.Items[90]); window.UpdateLayout();
                    int realized = Descendants(variants).OfType<ListViewItem>().Count();
                    if (realized > 20) throw new InvalidOperationException("VariantVirtualizationLost");
                    preview.SetDisplayPercent("50%", System.Globalization.CultureInfo.InvariantCulture);
                    window.UpdateLayout(); Screenshot(window, Path.Combine(root, "preview-" + width + ".png"));
                    cases.Add(new { Width = width, VariantCount = variants.Items.Count, RealizedVariants = realized, ZoomEnabled = zoom.IsEnabled,
                        Scale = preview.DisplayScale, SignatureRows = signatureRows.Items.Count, SignatureImageId = signatures.Active.Scope.ImageId, RasterScreenshot = "preview-" + width + ".png" });
                }
                await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1));
                await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                if (signatures.Active is null || signatures.Active.Scope.ImageId is not null) throw new InvalidOperationException("ElectronicSignatureScopeNotReplaced");
                await signatures.Active.AddCommand.ExecuteAsync(DocumentSignatureKind.Primary);
                await signatures.Active.RemoveCommand.ExecuteAsync(71);
                if (signatureFixture.Writes != 0) throw new InvalidOperationException("CanceledSignatureReachedWrite");
                cases.Add(new { ElectronicSignatureScope = signatures.Active.Scope.DocumentId, WritesAfterCancel = signatureFixture.Writes });
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                if (surface is IAsyncDisposable disposable) await disposable.DisposeAsync(); else await signatures.DisposeAsync();
                await preview.DisposeAsync(); await signatureFixture.DisposeAsync();
                File.WriteAllText(Path.Combine(root, "visuals.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure, Cases = cases,
                    ActualReusableContentSurface = true, NativePerMonitorDpi = "NOT_RUN", SignatureNativeWrites = false }));
                window.Close(); app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run(window); return failure is null ? 0 : 1;
    }
    private static void Screenshot(Window window, string path)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path); png.Save(file);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private sealed class VisualRenderer : IImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token) =>
            Task.FromResult(new PageFrame(1, 64, 96, Enumerable.Repeat((byte)220, 64 * 96 * 4).ToArray(), 0)
            { SourceGeometry = new(2000, 3000, "Pixels", 0, 0) });
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
