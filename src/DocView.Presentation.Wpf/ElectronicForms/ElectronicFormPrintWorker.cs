using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный контракт Report2005 SOAP/IMAGE/EMF в ограниченном изолированном помощнике STA до открытия принтера.</summary>
public static class ElectronicFormPrintWorker
{
    /// <summary>Исходное закреплённое пространство WSDL, общее с контролируемыми проверками контрактов.</summary>
    public const string ReportNamespace = "http://schemas.microsoft.com/sqlserver/2005/06/30/reporting/reportingservices";
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/", Report = ReportNamespace;
    /// <summary>Выполняет только явно доверенную команду отчёта. Внедрённый HTTP — тестовый интерфейс создания, а не рабочий запасной маршрут.</summary>
    public static NativePrintResponse Execute(NativePrintCommand packet, HttpMessageHandler? transport = null)
    {
        var stage = NativePrintFailureStage.ElectronicFormAdmission;
        try { return ExecuteCore(packet, transport, value => stage = value); }
        catch (Exception error) { return new(error is OperationCanceledException ? DeliveryIssue.TimedOut : DeliveryIssue.Unavailable,
            FailureStage: stage, FailureHResult: error.HResult); }
    }
    private static NativePrintResponse ExecuteCore(NativePrintCommand packet, HttpMessageHandler? transport, Action<NativePrintFailureStage> stage)
    {
        if (!OperatingSystem.IsWindows() || Thread.CurrentThread.GetApartmentState() != ApartmentState.STA ||
            packet.Operation != "eform-report" || packet.Actor <= 0 || packet.ElectronicForm is not { } command || packet.Directory is not { } directory)
            throw new InvalidDataException("Invalid electronic-form worker command.");
        command.Validate(); ElectronicFormRenderScope.Validate(directory, command, packet.Actor);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        using var handler = transport ?? new HttpClientHandler { UseDefaultCredentials = true, AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None };
        using var client = new HttpClient(handler, false) { Timeout = Timeout.InfiniteTimeSpan };
        string? execution = null;
        stage(NativePrintFailureStage.ReportLoad);
        var load = Call("LoadReport", new XElement(Report + "Report", command.ReportPath));
        execution = load.Root?.Element(Soap + "Header")?.Element(Report + "ExecutionHeader")?.Element(Report + "ExecutionID")?.Value;
        if (execution is not { Length: > 0 and <= 512 } || execution.Any(char.IsControl)) throw new InvalidDataException("Missing original report execution identity.");
        _ = Body(load, "LoadReport").Element(Report + "executionInfo") ?? throw new InvalidDataException("Missing LoadReport result.");
        stage(NativePrintFailureStage.ReportParameters);
        Call("SetExecutionParameters", new XElement(Report + "Parameters",
            Parameter("id", command.DocumentId.ToString(CultureInfo.InvariantCulture)), Parameter("DT", command.DateTimeParameter)),
            new XElement(Report + "ParameterLanguage", "ru-ru"));
        var encoder = new TiffBitmapEncoder { Compression = TiffCompressOption.Zip };
        var pages = new List<ElectronicFormRenderedPage>(); long retainedPixels = 0;
        for (int page = 1; page <= 65; page++)
        {
            deadline.Token.ThrowIfCancellationRequested();
            string device = $"<DeviceInfo><OutputFormat>EMF</OutputFormat><PrintDpiX>300</PrintDpiX><PrintDpiY>300</PrintDpiY><StartPage>{page}</StartPage></DeviceInfo>";
            stage(NativePrintFailureStage.ReportPage);
            var response = Body(Call("Render", new XElement(Report + "Format", "IMAGE"), new XElement(Report + "DeviceInfo", device)), "Render");
            stage(NativePrintFailureStage.ReportInfo);
            var info = Body(Call("GetExecutionInfo2"), "GetExecutionInfo2").Element(Report + "executionInfo")
                ?? throw new InvalidDataException("Missing original GetExecutionInfo2 result.");
            string encoded = response.Element(Report + "Result")?.Value ?? throw new InvalidDataException("Missing original render result.");
            if (encoded.Length == 0) break;
            if (page == 65 || encoded.Length > 24 * 1024 * 1024) throw new InvalidDataException("Report exceeds page/response bounds.");
            string? extension = response.Element(Report + "Extension")?.Value;
            if (extension is not null && !extension.Equals("emf", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Wrong report format.");
            byte[] metafile = Convert.FromBase64String(encoded);
            try
            {
                stage(NativePrintFailureStage.ElectronicFormRaster);
                var rendered = ElectronicFormEmfRasterizer.Render(metafile, info.Element(Report + "ReportPageSettings"), Report);
                retainedPixels += (long)rendered.Page.Width * rendered.Page.Height;
                if (retainedPixels > 64 * 1024 * 1024) throw new InvalidDataException("Report exceeds bounded native raster memory.");
                encoder.Frames.Add(BitmapFrame.Create(rendered.Bitmap)); pages.Add(rendered.Page);
            }
            finally { Array.Clear(metafile); }
        }
        if (pages.Count == 0) throw new InvalidDataException("Original report returned no pages.");
        stage(NativePrintFailureStage.ElectronicFormOutput);
        ElectronicFormRenderScope.Validate(directory, command, packet.Actor);
        string output = Path.Combine(directory, "report.tif");
        using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { encoder.Save(file); file.Flush(true); }
        using var content = new FileStream(output, FileMode.Open, FileAccess.Read, FileShare.Read);
        var receipt = new ElectronicFormRenderReceipt(command.ScopeId, command.DocumentId, command.FormId, packet.Actor,
            command.VersionFingerprint, content.Length, Convert.ToHexString(SHA256.HashData(content)), [.. pages]);
        receipt.Validate(command, packet.Actor); return new(DeliveryIssue.None, ElectronicForm: receipt);

        XElement Parameter(string name, string value) => new(Report + "ParameterValue", new XElement(Report + "Name", name), new XElement(Report + "Value", value));
        XDocument Call(string action, params XElement[] arguments)
        {
            deadline.Token.ThrowIfCancellationRequested();
            var envelope = new XDocument(new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", Soap),
                execution is null ? null : new XElement(Soap + "Header", new XElement(Report + "ExecutionHeader", new XElement(Report + "ExecutionID", execution))),
                new XElement(Soap + "Body", new XElement(Report + action, arguments))));
            using var request = new HttpRequestMessage(HttpMethod.Post, command.Endpoint)
            { Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml") };
            request.Headers.Add("SOAPAction", '"' + ReportNamespace + "/" + action + '"');
            using var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).GetAwaiter().GetResult();
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength is > 26 * 1024 * 1024)
                throw new InvalidDataException("Original report endpoint refused the request.");
            // Ограниченное потоковое чтение. Перенаправления и ошибки SOAP не считаются отрисованной страницей.
            using var input = response.Content.ReadAsStreamAsync(deadline.Token).GetAwaiter().GetResult();
            using var bytes = new MemoryStream(); byte[] buffer = new byte[8192];
            while (true)
            {
                int read = input.ReadAsync(buffer.AsMemory(), deadline.Token).AsTask().GetAwaiter().GetResult(); if (read == 0) break;
                if (bytes.Length + read > 26 * 1024 * 1024) throw new InvalidDataException("Unbounded report SOAP reply."); bytes.Write(buffer, 0, read);
            }
            bytes.Position = 0;
            using var xml = XmlReader.Create(bytes, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 26 * 1024 * 1024 });
            var result = XDocument.Load(xml);
            if (result.Root?.Name != Soap + "Envelope" || result.Root.Element(Soap + "Body")?.Elements().SingleOrDefault()?.Name != Report + action + "Response")
                throw new InvalidDataException("Wrong original report SOAP response.");
            string? returned = result.Root.Element(Soap + "Header")?.Element(Report + "ExecutionHeader")?.Element(Report + "ExecutionID")?.Value;
            if (execution is not null && returned is not null && execution != returned) throw new InvalidDataException("Changed report execution identity.");
            return result;
        }
        static XElement Body(XDocument response, string action) => response.Root!.Element(Soap + "Body")!.Element(Report + action + "Response")!;
    }
}
