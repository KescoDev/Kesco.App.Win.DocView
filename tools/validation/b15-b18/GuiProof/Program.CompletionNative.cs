using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;

namespace DocView.B15B18.GuiProof;

internal static partial class Program
{
    private static async Task CompletionNativeAsync(Window owner)
    {
        phase = "Completion.NativeXps";
        var selection = Selection(OutputTransport.Print, true);
        var request = new PrintRequest(Guid.NewGuid(), 7, "NO-SPOOL", 2, PrintOrientation.Auto,
            PrintScale.Fit, new(0, 0, 0, 0), false, [], selection);
        var prepared = new RasterPreparation(request);
        var portrait = new PrintSurface(96, 192, 0, 0, 96, 192, 300, 300);
        var landscape = new PrintSurface(192, 96, 0, 0, 192, 96, 300, 300);
        await using var adapter = new IsolatedWindowsPrintAdapter(new NativePrintProcess(Environment.ProcessPath!), 7, "NO-SPOOL");
        string path = Path.Combine(root, "prepared-native.xps");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            await adapter.PrepareXpsAsync(prepared, portrait, output, deadline.Token, landscape);
        Require(prepared.Rendered == 3 && prepared.DriverDpi.All(x => x == 300), "NativePageCountAndDriverDpi");
        using (var xps = new XpsDocument(path, FileAccess.Read))
        {
            var pageReaders = xps.FixedDocumentSequenceReader.FixedDocuments.Single().FixedPages;
            Require(pageReaders.Count == 3, "XpsPageTicketCount");
            for (int index = 0; index < pageReaders.Count; index++)
                Require(pageReaders[index].PrintTicket?.PageOrientation == (index == 0
                    ? System.Printing.PageOrientation.Landscape : System.Printing.PageOrientation.Portrait), "PersistedPerPagePrintOrientation");
            var paginator = xps.GetFixedDocumentSequence().DocumentPaginator;
            paginator.ComputePageCount(); Require(paginator.PageCount == 3, "ReopenedXpsPageCount");
            for (int index = 0; index < 3; index++)
            {
                using var page = paginator.GetPage(index);
                Require(page.Size == (index == 0 ? new Size(192, 96) : new Size(96, 192)), "AutoOrientationInReopenedXps");
                var bitmap = new RenderTargetBitmap((int)page.Size.Width, (int)page.Size.Height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(page.Visual); byte[] pixel = new byte[4];
                bitmap.CopyPixels(new Int32Rect(30, 30, 1, 1), pixel, 4, 0);
                Require(pixel[index] >= 245 && pixel.Where((_, channel) => channel < 3 && channel != index).All(x => x < 10), "XpsPixelsAndCapturedPageOrder");
                bitmap.CopyPixels(index == 0 ? new Int32Rect(180, 50, 1, 1) : new Int32Rect(50, 180, 1, 1), pixel, 4, 0);
                Require(pixel.All(x => x >= 245), "XpsFitWhitePaperArea");
            }
        }
        Require(await adapter.RetryCleanupAsync(default), "NativeStagingCleanup");
        passed.Add("Native XPS isolated prepare/reopen/raster pixel order/auto orientation/fit/actual driver DPI/no spool effect");

        phase = "Completion.PrintPreviewInvalidation";
        var producer = new SimulatedPrintPreparation([.. selection.Items.Select(x => x.CapturedFacts)]);
        var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var model = new PrintViewModel(new(delivery, producer, new SimulatedPrintAdapter(new())), request);
        var window = new PrintWindow(model, delivery.DisposeAsync) { Owner = owner }; await ShowAsync(window);
        await ClickAsync(window, "B16.Preview"); await UntilAsync(() => !model.IsBusy && model.Preview is not null);
        SetText(window, "B16.LeftMargin", "10");
        Require(model.Preview is null, "SettingsInvalidatePreviousPreview");
        await CloseAsync(window, "B16.Close");
        passed.Add("Actual print settings UI invalidates previous preview before next render");
    }

    // Synthetic pixel producer exercises the real native renderer, not archive rights, annotation fidelity or a physical printer.
    private sealed class RasterPreparation(PrintRequest request) : IPreparedRasterPrint
    {
        public PrintRequest Request => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ImmutableArray<Guid> OrderedPageIds { get; } = [.. request.Selection.Items.Single().Editing!.Pages.Select(x => x.Id)];
        internal int Rendered;
        internal List<int> DriverDpi { get; } = [];
        public ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Rendered++; DriverDpi.Add(dpiX); DriverDpi.Add(dpiY);
            var page = request.Selection.Items.Single().Editing!.Pages[index];
            var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
            var bytes = new byte[16 * 16 * 4];
            for (int pixel = 0; pixel < 16 * 16; pixel++) { bytes[pixel * 4 + index] = 255; bytes[pixel * 4 + 3] = 255; }
            return ValueTask.FromResult(new PrintRasterPage(page.Id, new PageFrame(1, 16, 16, bytes, 0),
                geometry.Width / geometry.DpiX!.Value * 25.4, geometry.Height / geometry.DpiY!.Value * 25.4));
        }
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
}
