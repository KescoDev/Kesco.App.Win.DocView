// Controlled SOAP/GDI fixture reused from the accepted B EFormProof; product renderer remains unchanged.
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ControlledReportWorker
{
    private static readonly List<string> checks = [];
    private static readonly XNamespace R = ElectronicFormPrintWorker.ReportNamespace, S = "http://schemas.xmlsoap.org/soap/envelope/";
    internal static int Worker(string pipeName)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None); pipe.Connect(10000);
        var command = NativePrintProtocol.ReadAsync<NativePrintCommand>(pipe, default).GetAwaiter().GetResult();
        if (command.ElectronicForm?.ReportPath == "/proof/exit") return 5;
        var response = ElectronicFormPrintWorker.Execute(command, new OriginalContract(command.ElectronicForm!));
        NativePrintProtocol.WriteAsync(pipe, response, default).GetAwaiter().GetResult(); return 0;
    }
    private sealed class OriginalContract(ElectronicFormReportCommand command) : HttpMessageHandler
    {
        private int nextPage;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (command.ReportPath == "/proof/wait") await Task.Delay(TimeSpan.FromMinutes(2), token);
            var envelope = XDocument.Parse(await request.Content!.ReadAsStringAsync(token)); var call = envelope.Root!.Element(S + "Body")!.Elements().Single(); string action = call.Name.LocalName;
            Require(request.RequestUri!.AbsoluteUri == command.Endpoint && request.Headers.GetValues("SOAPAction").Single() == '"' + R.NamespaceName + "/" + action + '"', "OriginalSoapAction");
            if (action != "LoadReport") Require(envelope.Root.Element(S + "Header")?.Element(R + "ExecutionHeader")?.Element(R + "ExecutionID")?.Value == "controlled-execution", "OriginalExecutionHeader");
            XElement content;
            switch (action)
            {
                case "LoadReport": Require(call.Element(R + "Report")?.Value == command.ReportPath, "OriginalLogicalReportPath"); content = new(R + "executionInfo"); break;
                case "SetExecutionParameters":
                    var parameters = call.Element(R + "Parameters")!.Elements().ToDictionary(p => p.Element(R + "Name")!.Value, p => p.Element(R + "Value")!.Value);
                    Require(parameters.Count == 2 && parameters["id"] == command.DocumentId.ToString(CultureInfo.InvariantCulture) && parameters["DT"] == command.DateTimeParameter && call.Element(R + "ParameterLanguage")?.Value == "ru-ru", "OriginalIdDtRuRuWithoutInventedLanguageVersion");
                    content = new(R + "executionInfo"); break;
                case "Render":
                    var device = XDocument.Parse(call.Element(R + "DeviceInfo")!.Value); nextPage++;
                    Require(call.Element(R + "Format")?.Value == "IMAGE" && device.Root!.Element("OutputFormat")?.Value == "EMF" &&
                        device.Root.Element("PrintDpiX")?.Value == "300" && device.Root.Element("PrintDpiY")?.Value == "300" && device.Root.Element("StartPage")?.Value == nextPage.ToString(CultureInfo.InvariantCulture), "OriginalPerPageImageEmf300Dpi");
                    byte[] bytes = command.ReportPath == "/proof/empty" || nextPage > 2 ? [] : command.ReportPath == "/proof/bad-bytes" ? [1, 2, 3] : Emf(nextPage == 2);
                    content = new(R + "Result", Convert.ToBase64String(bytes)); break;
                case "GetExecutionInfo2":
                    content = new(R + "executionInfo", new XElement(R + "ReportPageSettings", new XElement(R + "PaperSize",
                        new XElement(R + "Width", nextPage == 2 ? 20 : 10), new XElement(R + "Height", nextPage == 2 ? 10 : 20)),
                        new XElement(R + "Margins", new[] { "Left", "Top", "Right", "Bottom" }.Select(name => new XElement(R + name, 0))))); break;
                default: throw new InvalidDataException("Unexpected source SOAP operation.");
            }
            var result = new XDocument(new XElement(S + "Envelope", new XElement(S + "Header", new XElement(R + "ExecutionHeader", new XElement(R + "ExecutionID", "controlled-execution"))),
                new XElement(S + "Body", new XElement(command.ReportPath == "/proof/bad-soap" ? XName.Get(action + "Response", "https://wrong.test") : R + action + "Response", content,
                    action == "Render" ? new XElement(R + "Extension", "emf") : null))));
            return new(HttpStatusCode.OK) { Content = new StringContent(result.ToString()) };
        }
    }
    private static byte[] Emf(bool landscape)
    {
        var frame = new Rect { Right = landscape ? 2000 : 1000, Bottom = landscape ? 1000 : 2000 }; nint dc = CreateEnhMetaFileW(0, null, ref frame, null);
        if (dc == 0) throw new InvalidDataException("Controlled EMF creation failed.");
        Rectangle(dc, 0, 0, 30, 30); nint handle = CloseEnhMetaFile(dc);
        try { uint size = GetEnhMetaFileBits(handle, 0, null); var bytes = new byte[size]; if (GetEnhMetaFileBits(handle, size, bytes) != size) throw new InvalidDataException(); return bytes; }
        finally { DeleteEnhMetaFile(handle); }
    }
    private static void Require(bool success, string name) { if (!success) throw new InvalidOperationException(name); checks.Add(name); }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateEnhMetaFileW(nint dc, string? file, ref Rect rectangle, string? description);
    [DllImport("gdi32.dll")] private static extern bool Rectangle(nint dc, int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern nint CloseEnhMetaFile(nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(nint handle, uint count, byte[]? bytes);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(nint handle);
}
