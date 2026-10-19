using System.IO;
using System.IO.Pipes;
using System.Printing;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using DocumentPage = System.Windows.Documents.DocumentPage;
using System.Windows.Documents.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using System.Windows.Xps.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>Вход помощника STA без интерфейса только для --native-print-worker до создания App и любого окна.</summary>
/// <remarks>All blocking printer/XPS calls live here under the parent's finite job/process owner. No output goes to
/// stdout/logs, no default printer/driver settings are changed, and no failed submission is repeated.</remarks>
public static class NativePrintWorker
{
    private static NativePrintFailureStage failureStage;
    /// <summary>Обрабатывает ровно одну подтверждённую команду локального канала в основном STA процесса, затем выходит.</summary>
    public static int Run(string pipeName)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA ||
            !pipeName.StartsWith("docview-native-print-", StringComparison.Ordinal) || pipeName.Length != 53) return 2;
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);
        pipe.Connect(10000);
        using var reader = new BinaryReader(pipe, System.Text.Encoding.UTF8, true);
        using var writer = new BinaryWriter(pipe, System.Text.Encoding.UTF8, true);
        int size = reader.ReadInt32();
        if (size is <= 0 or > 1048576) return 2;
        byte[] bytes = reader.ReadBytes(size);
        if (bytes.Length != size) return 2;
        NativePrintResponse result;
        try
        {
            failureStage = NativePrintFailureStage.Dispatch;
            var command = JsonSerializer.Deserialize<NativePrintCommand>(bytes) ?? throw new InvalidDataException();
            result = Execute(command);
        }
        catch (Exception error) { result = new(DeliveryIssue.Unavailable, FailureStage: failureStage, FailureHResult: error.HResult); }
        byte[] response = JsonSerializer.SerializeToUtf8Bytes(result);
        writer.Write(response.Length); writer.Write(response); writer.Flush();
        return 0;
    }

    private static NativePrintResponse Execute(NativePrintCommand command)
    {
        if (command.Operation == "eform-report") return ElectronicFormPrintWorker.Execute(command);
        if (command.Operation.StartsWith("wia-", StringComparison.Ordinal)) return WiaScannerOperations.Execute(command);
        if (command.Operation == "udc-profile")
        {
            if (command.Printer is not { Length: > 0 and <= 512 }) throw new InvalidDataException();
            return new(DeliveryIssue.None, UdcProfile: UdcProfileInspection.Read(command.Printer));
        }
        if (command.Operation == "render")
        {
            Render(command, null); return new(DeliveryIssue.None);
        }
        using var server = new LocalPrintServer();
        if (command.Operation == "list")
        {
            var names = new List<string>();
            foreach (var item in server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]))
            {
                using (item)
                {
                    if (names.Count >= 128) throw new InvalidDataException();
                    names.Add(item.Name);
                }
            }
            return new(DeliveryIssue.None, names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
        }
        if (command.Printer is not { Length: > 0 and <= 512 }) throw new InvalidDataException();
        using var queue = server.GetPrintQueue(command.Printer);
        if (command.Operation == "surface") return new(DeliveryIssue.None, Surface: Surface(queue, command.Orientation));
        if (command.Intent == Guid.Empty || command.Actor <= 0) throw new InvalidDataException();
        string title = $"DocView:{command.Actor}:{command.Intent:N}";
        if (command.UdcJobName is not null)
        {
            if (UdcFileIdentity.Parse(command.UdcJobName + ".tif") is null)
                throw new InvalidDataException();
            title = command.UdcJobName;
        }
        if (command.Operation == "udc-status" && (command.JobId <= 0 || command.UdcJobName is null)) throw new InvalidDataException();
        if (command.Operation is "status" or "cancel" or "udc-status")
        {
            int count = 0; NativePrintResponse result = new(DeliveryIssue.Unconfirmed);
            foreach (var item in queue.GetPrintJobInfoCollection())
            {
                using (item)
                {
                    if (++count > 4096) throw new InvalidDataException();
                    if (item.JobName != title || (command.Operation is "cancel" or "udc-status") && item.JobIdentifier != command.JobId) continue;
                    if (result.Observed) throw new InvalidDataException();
                    bool cancelled = false;
                    if (command.Operation == "cancel") { item.Cancel(); cancelled = true; }
                    result = new(DeliveryIssue.None, JobId: item.JobIdentifier, Observed: true, CancelRequested: cancelled,
                        JobCompleted: item.IsCompleted || item.IsPrinted);
                }
            }
            return result;
        }
        if (command.Operation != "submit" || command.Copies is < 1 or > 999) throw new InvalidDataException();
        var orientation = command.Orientation == PrintOrientation.Auto ? PrintOrientation.Portrait : command.Orientation;
        var surface = Surface(queue, orientation);
        // Конфигурация драйвера могла измениться при подготовке страниц. Не меняем их компоновку неявно.
        if (surface != command.Surface) return new(DeliveryIssue.SourceChanged);
        if (command.Orientation == PrintOrientation.Auto && Surface(queue, PrintOrientation.Landscape) != command.LandscapeSurface)
            return new(DeliveryIssue.SourceChanged);
        var ticket = Ticket(queue, orientation, command.Copies);
        Render(command, ticket);
        using var job = queue.AddJob(title, Path.Combine(command.Directory!, "output.xps"), false, ticket);
        return new(DeliveryIssue.None, JobId: job.JobIdentifier, Observed: true);
    }

    private static PrintTicket Ticket(PrintQueue queue, PrintOrientation orientation, int copies)
    {
        if (orientation is not (PrintOrientation.Portrait or PrintOrientation.Landscape)) throw new InvalidDataException();
        var request = queue.DefaultPrintTicket.Clone();
        request.CopyCount = copies;
        request.PageOrientation = orientation == PrintOrientation.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
        var actual = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket, request).ValidatedPrintTicket;
        if (actual.CopyCount != copies || actual.PageOrientation != request.PageOrientation) throw new InvalidDataException();
        return actual;
    }

    private static PrintSurface Surface(PrintQueue queue, PrintOrientation orientation)
    {
        var ticket = Ticket(queue, orientation, 1);
        var capabilities = queue.GetPrintCapabilities(ticket);
        var area = capabilities.PageImageableArea ?? throw new InvalidDataException();
        // Разрешение наследуется из фактических параметров драйвера, как в исходной системе, без подмены произвольным новым DPI.
        var resolution = ticket.PageResolution ?? throw new InvalidDataException();
        var surface = new PrintSurface(capabilities.OrientedPageMediaWidth ?? 0, capabilities.OrientedPageMediaHeight ?? 0,
            area.OriginWidth, area.OriginHeight, area.ExtentWidth, area.ExtentHeight, resolution.X ?? 0, resolution.Y ?? 0);
        if (!surface.IsValid()) throw new InvalidDataException();
        return surface;
    }

    private static void Render(NativePrintCommand command, PrintTicket? ticket)
    {
        if (command.Directory is null || !Path.IsPathFullyQualified(command.Directory) || command.Directory.StartsWith("\\\\", StringComparison.Ordinal) ||
            command.Pages is < 1 or > 10000 || command.Surface?.IsValid() != true || command.Margins?.IsValid() != true ||
            command.Orientation == PrintOrientation.Auto && command.LandscapeSurface?.IsValid() != true)
            throw new InvalidDataException();
        var directory = new DirectoryInfo(command.Directory);
        if (!directory.Name.StartsWith("docview-print-", StringComparison.Ordinal) || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException();
        string output = Path.Combine(directory.FullName, "output.xps");
        if (File.Exists(output)) throw new InvalidDataException();
        failureStage = NativePrintFailureStage.RenderOpen;
        using var document = new XpsDocument(output, FileAccess.ReadWrite);
        var writer = XpsDocument.CreateXpsDocumentWriter(document);
        // Копии относятся к окончательным параметрам диспетчера печати, а не к повторённому растровому содержимому подготовленного XPS.
        var renderTicket = ticket?.Clone();
        if (renderTicket is not null) renderTicket.CopyCount = null;
        int nextPageTicket = 0;
        writer.WritingPrintTicketRequired += (_, args) =>
        {
            if (args.CurrentPrintTicketLevel == PrintTicketLevel.FixedDocumentSequencePrintTicket)
            {
                args.CurrentPrintTicket = renderTicket;
                return;
            }
            if (args.CurrentPrintTicketLevel != PrintTicketLevel.FixedPagePrintTicket) return;
            if (nextPageTicket >= command.Pages) throw new InvalidDataException();
            bool landscape = command.Orientation == PrintOrientation.Landscape;
            if (command.Orientation == PrintOrientation.Auto)
            {
                using var file = File.OpenRead(Path.Combine(command.Directory!, nextPageTicket.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".raster"));
                using var input = new BinaryReader(file);
                if (input.ReadInt32() != 0x44565031) throw new InvalidDataException();
                _ = input.ReadInt32(); _ = input.ReadInt32();
                double width = input.ReadDouble(), height = input.ReadDouble(); landscape = width > height;
            }
            nextPageTicket++;
            args.CurrentPrintTicket = new PrintTicket { PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait };
        };
        failureStage = NativePrintFailureStage.RenderWrite;
        writer.Write(new RasterPaginator(command));
        failureStage = NativePrintFailureStage.RenderTicketCount;
        if (nextPageTicket != command.Pages) throw new InvalidDataException();
    }

    private sealed class RasterPaginator(NativePrintCommand command) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;
        public override int PageCount => command.Pages;
        public override Size PageSize { get => new(command.Surface!.Width, command.Surface.Height); set => throw new NotSupportedException(); }
        public override IDocumentPaginatorSource Source => null!;
        public override DocumentPage GetPage(int pageNumber)
        {
            if (pageNumber < 0 || pageNumber >= PageCount) return DocumentPage.Missing;
            using var file = new FileStream(Path.Combine(command.Directory!, pageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".raster"),
                FileMode.Open, FileAccess.Read, FileShare.Read);
            using var input = new BinaryReader(file);
            if (input.ReadInt32() != 0x44565031) throw new InvalidDataException();
            int width = input.ReadInt32(), height = input.ReadInt32();
            double widthMm = input.ReadDouble(), heightMm = input.ReadDouble();
            long length = (long)width * height * 4;
            if (width <= 0 || height <= 0 || length > 64 * 1024 * 1024 || file.Length - file.Position != length) throw new InvalidDataException();
            byte[] pixels = input.ReadBytes((int)length);
            if (pixels.Length != length) throw new InvalidDataException();
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4); bitmap.Freeze();
            var s = command.Orientation == PrintOrientation.Auto && widthMm > heightMm ? command.LandscapeSurface! : command.Surface!;
            var pageSize = new Size(s.Width, s.Height);
            var layout = PrintPageLayout.Calculate(command.Scale, command.Margins!, widthMm, heightMm,
                s.Width, s.Height, s.Left, s.Top, s.PrintableWidth, s.PrintableHeight);
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            {
                drawing.DrawRectangle(Brushes.White, null, new Rect(pageSize));
                drawing.PushClip(new RectangleGeometry(new Rect(layout.ClipX, layout.ClipY, layout.ClipWidth, layout.ClipHeight)));
                drawing.DrawImage(bitmap, new Rect(layout.X, layout.Y, layout.Width, layout.Height)); drawing.Pop();
            }
            return new(visual, pageSize, new Rect(pageSize), new Rect(layout.ClipX, layout.ClipY, layout.ClipWidth, layout.ClipHeight));
        }
    }
}
