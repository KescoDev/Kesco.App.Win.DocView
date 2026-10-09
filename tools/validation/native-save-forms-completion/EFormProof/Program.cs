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

internal static class Program
{
    private static readonly List<string> checks = [];
    private static readonly XNamespace R = ElectronicFormPrintWorker.ReportNamespace, S = "http://schemas.xmlsoap.org/soap/envelope/";
    [STAThread] private static int Main(string[] args)
    {
        if (args is ["--native-print-worker", var pipe]) return Worker(pipe);
        if (args.Length is < 1 or > 2) return 2;
        string? error = null;
        try { RunAsync().GetAwaiter().GetResult(); }
        catch (Exception failure) { Console.Error.WriteLine(failure); error = failure.GetType().Name; }
        File.WriteAllText(Path.Combine(args[0], "eform.json"), JsonSerializer.Serialize(new { Success = error is null,
            Scope = "ActualOwnedStaNamedPipeJobReport2005AdapterGdiEmfTiffImagingWorkerControlledSqlAndSoapNoPhysicalPrinting",
            Checks = checks, FailureType = error, OwnArtifactsDisposed = checks.Contains("OwnedImmutableArtifactDisposed"),
            WpfSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(ElectronicFormPrintWorker).Assembly.Location))) }, new JsonSerializerOptions { WriteIndented = true }));
        return error is null ? 0 : 1;
    }
    private static async Task RunAsync()
    {
        var worker = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../../src/DocView.Imaging.Worker/bin/Debug/net10.0/win-x64/DocView.Imaging.Worker.exe"));
        Require(File.Exists(worker), "ActualImagingWorkerPresent");
        var process = new NativePrintProcess(Environment.ProcessPath!); var reader = new FactsReader();
        string workspace = Path.Combine(Path.GetTempPath(), "docview-eform-proof-" + Guid.NewGuid().ToString("N"));
        var provider = new ProcessEditingArtifactProvider(workspace, worker, new Locations(), NullLogger<ProcessEditingArtifactProvider>.Instance);
        string ownScope = (string)typeof(ProcessEditingArtifactProvider).GetField("workspace", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(provider)!;
        try
        {
            var renderer = new IsolatedElectronicFormPrintRenderer(process, provider, reader, "https://reports.example.test/ReportExecution2005.asmx", ["https://reports.example.test"]);
            var facts = reader.Current!;
            await using (var artifact = await renderer.RenderAsync(facts, facts.Templates[0], default))
            {
                Require(artifact.RegistrationId != Guid.Empty && artifact.Lease.Id != Guid.Empty && artifact.Lease.NativePages.Length == 2, "ActualMultiFrameTiffInspectedByExistingImagingWorker");
                Require(artifact.Lease.NativePages[0].Height > artifact.Lease.NativePages[0].Width && artifact.Lease.NativePages[1].Width > artifact.Lease.NativePages[1].Height,
                    "OriginalReportPageOrderAndFrameGeometry");
                Require(artifact.Lease.Bytes > 0 && artifact.Lease.Sha256.Length == 64 && artifact.VersionFingerprint == ElectronicFormPrintPolicy.Fingerprint(facts, facts.Templates[0]), "ActualByteDigestAndRealSourceBinding");
                var geometry = artifact.Lease.NativePages[0]; var page = new EditingPage(Guid.NewGuid(), artifact.Lease.Id, 0, geometry, new(0), geometry.Bounds);
                var frame = await provider.RenderAsync(artifact.Lease, page, null, new(EditingAnnotationViewMode.Hidden), 240, 240, default);
                Require(frame.Width > 0 && frame.Height > 0, "ActualOwnedNativePageRender");
            }
            checks.Add("OwnedImmutableArtifactDisposed");
            foreach (string fault in new[] { "bad-bytes", "bad-soap", "empty", "exit" })
            {
                var broken = facts.Templates[0] with { Url = "/proof/" + fault }; reader.Current = facts with { Templates = [broken] };
                bool refused = false; try { await using var unexpected = await renderer.RenderAsync(reader.Current, broken, default); }
                catch (DeliveryRefusalException) { refused = true; }
                Require(refused, "OwnedWorkerRefuses_" + fault);
            }
            var waiting = facts.Templates[0] with { Url = "/proof/wait" }; reader.Current = facts with { Templates = [waiting] };
            using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
            {
                bool refused = false; try { await using var unexpected = await renderer.RenderAsync(reader.Current, waiting, cancel.Token); }
                catch (OperationCanceledException) { refused = true; }
                Require(refused, "ActualWaitCancellationDrainsOwnedChildWithoutPrinterAccess");
            }
            reader.Current = null; bool denied = false;
            try { await using var unexpected = await renderer.RenderAsync(facts, facts.Templates[0], default); }
            catch (DeliveryRefusalException failure) { denied = failure.Issue == DeliveryIssue.Denied; }
            Require(denied, "RevokedSourceRefusesBeforeOwnedWorker");
        }
        finally
        {
            await provider.DisposeAsync();
            // Provider removes registered bytes; its empty per-instance directory is not an artifact cleanup debt.
            var owned = new DirectoryInfo(ownScope);
            Require(owned.Parent!.FullName == Path.GetFullPath(workspace) && Guid.TryParseExact(owned.Name, "N", out _), "ExactOwnedProviderScope");
            if (owned.Exists) { Require((owned.Attributes & FileAttributes.ReparsePoint) == 0 && !owned.EnumerateFileSystemInfos().Any(), "ExistingArtifactOwnerRemovedEveryOwnedFile"); owned.Delete(false); }
            if (Directory.Exists(workspace)) { Require(!Directory.EnumerateFileSystemEntries(workspace).Any(), "OwnedWorkspaceEmpty"); Directory.Delete(workspace, false); }
        }
    }
    private static int Worker(string pipeName)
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
    private sealed class FactsReader : IElectronicFormPrintFactsReader
    {
        internal ElectronicFormPrintFacts? Current = new(new DocumentNodeContext(1), new(1, 1, new(10, "Controlled eform", "1", null, false, ""),
            null, 1, 1, new(2026, 10, 1), new(2026, 10, 1), [], [], true, true, 0, DocumentPropertyFields.All), new(2026, 10, 1), 1, [new(17, "Controlled report", "/proof/ok", 1, 9)]);
        public Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin, int id, int actor, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(Current); }
    }
    private sealed class Locations : IArchiveLocationProvider
    { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext origin, int document, int image, CancellationToken token) => throw new InvalidOperationException("No archive image may be invented."); }
    private static void Require(bool success, string name) { if (!success) throw new InvalidOperationException(name); checks.Add(name); }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateEnhMetaFileW(nint dc, string? file, ref Rect rectangle, string? description);
    [DllImport("gdi32.dll")] private static extern bool Rectangle(nint dc, int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern nint CloseEnhMetaFile(nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(nint handle, uint count, byte[]? bytes);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(nint handle);
}
