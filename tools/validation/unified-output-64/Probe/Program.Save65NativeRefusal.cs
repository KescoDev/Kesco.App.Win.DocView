using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using PDFiumCore;

internal sealed record Native65RefusalManifest
{
    public int SchemaVersion { get; init; }
    public string RelativePath { get; init; } = "";
    public long Bytes { get; init; }
    public string Sha256 { get; init; } = "";
    [JsonIgnore] internal string Input => Path.Combine(@"C:\Dev\corpus\Files", RelativePath);
    internal static Native65RefusalManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded refusal manifest required.");
        var value = JsonSerializer.Deserialize<Native65RefusalManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing refusal manifest.");
        string[] admitted = ["00011545.TIF", "00011555.TIF", "00011556.TIF", "00011557.TIF", @"tiff_problem\00005932.TIF", @"tiff_problem\00006197.TIF", @"tiff_problem\00006328.TIF", @"tiff_problem\00007327.TIF", @"tiff_problem\00006319.TIF", @"tiff_problem\00010383.TIF", @"test_pdf_stamps\эцп.pdf", @"test_pdf_stamps\Account Notice Letter - Art Jet.pdf", @"test_pdf_stamps\Jet A KYC.pdf"];
        if (value.SchemaVersion != 1 || !admitted.Contains(value.RelativePath, StringComparer.Ordinal) || value.Bytes is <= 0 or > 64 * 1024 * 1024 ||
            value.Sha256 is not { Length: 64 } || value.Sha256.Any(c => !char.IsAsciiHexDigit(c)) ||
            new FileInfo(value.Input).Length != value.Bytes || Native65Runtime.Hash(value.Input) != value.Sha256)
            throw new InvalidDataException("Refusal diagnosis permits only exact pinned existing user TIFF inputs.");
        for (FileSystemInfo? item = new FileInfo(value.Input); item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("No source reparse points permitted.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativeRefusalAsync(string path)
    {
        var manifest = Native65RefusalManifest.Read(path);
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Native refusal investigation requires Native build.");
        Native65Runtime.RequireWorkerBinding(worker, Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90)); var token = deadline.Token;
        var facts = new List<object>();
        await using (var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251))
        {
            using var selection = provider.RegisterImport(manifest.Input);
            await using var source = await provider.OpenImportAsync(selection.Selection, token);
            int selected = source.NativePages.Length - 1;
            var native = (NativeEditingPage)source.GetType().GetMethod("NativePage", Instance)!.Invoke(source, [selected])!;
            // Explicit immutable copy, independently hash-checked; no FileStream.Name or private-provider path is invented.
            bool pdf = manifest.RelativePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
            string extension = pdf ? ".pdf" : ".tif";
            string sealedPath = Path.Combine(root, "sealed-source" + extension);
            using (var input = File.OpenRead(manifest.Input))
            using (var output = new FileStream(sealedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) await input.CopyToAsync(output, token);
            Check(Native65Runtime.Hash(sealedPath) == source.Sha256 && source.Sha256 == manifest.Sha256 && source.Bytes == manifest.Bytes,
                "Native65Refusal:ExactImmutableSourceAndHashCheckedPrivateDiagnosticCopy");
            if (pdf)
            {
                fpdfview.FPDF_InitLibrary();
                try
                {
                    var document = fpdfview.FPDF_LoadDocument(sealedPath, null) ?? throw new InvalidDataException("Pinned PDF metadata unavailable.");
                    try { facts.Add(new { Lane = "ActualNativePdfCapabilityFacts", FormType = fpdf_formfill.FPDF_GetFormType(document),
                        SignatureCount = fpdf_signature.FPDF_GetSignatureCount(document), SecurityHandlerRevision = fpdfview.FPDF_GetSecurityHandlerRevision(document),
                        CryptographicSignatureValidity = "NOT_VERIFIED" }); }
                    finally { fpdfview.FPDF_CloseDocument(document); }
                }
                finally { fpdfview.FPDF_DestroyLibrary(); }
            }
            var descriptor = new NativeOutputSource(sealedPath, manifest.Bytes, source.NativePages.Length, manifest.Sha256);
            foreach (int turns in new[] { 0, 1 })
            {
                var page = new NativeOutputPage(0, native, new(0, 0, native.Width, native.Height), turns);
                var plan = new NativeOutputPlan([descriptor], [page], Path.Combine(root, "worker-q" + turns + extension), Format: pdf ? "PDF" : "TIF", SourceCodePage: 1251);
                var transportType = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
                var transport = Activator.CreateInstance(transportType, Instance, null, [worker, NullLogger.Instance], null)!;
                try
                {
                    try
                    {
                        var task = (Task)transportType.GetMethod("PrepareOutputAsync", Instance)!.Invoke(transport, [plan, token])!;
                        await task;
                        facts.Add(new { Lane = "ActualIsolatedNativeWorker", QuarterTurns = turns, Outcome = "Ready", NativePages = 1, OutputExists = File.Exists(plan.OutputPath) });
                    }
                    catch (Exception exception)
                    {
                        var error = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
                        facts.Add(new { Lane = "ActualIsolatedNativeWorker", QuarterTurns = turns, Outcome = "Refused", ExceptionType = error.GetType().Name,
                            WireCode = error.GetType().GetProperty("Code", Instance)?.GetValue(error)?.ToString(),
                            OutputRefusal = error.GetType().GetProperty("OutputRefusal", Instance)?.GetValue(error)?.ToString(), OutputExists = File.Exists(plan.OutputPath) });
                    }
                }
                finally { await (ValueTask)transportType.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
                var directPlan = plan with { OutputPath = Path.Combine(root, "direct-q" + turns + extension) };
                try
                {
                    var result = pdf ? PdfDocumentOutputWriter.Prepare(directPlan, token) : TiffDocumentOutputWriter.Prepare(directPlan, token);
                    facts.Add(new { Lane = "SamePublicNativeEngineExactException", QuarterTurns = turns, Outcome = "Ready", result.OriginalPassthrough, result.PageCount, result.Bytes, result.Sha256 });
                }
                catch (UnsupportedDocumentFeaturesException error)
                {
                    facts.Add(new { Lane = "SamePublicNativeEngineExactException", QuarterTurns = turns, Outcome = "Refused", ExceptionType = error.GetType().Name,
                        OutputRefusal = error.Reason.ToString(), error.Diagnostic, TechnicalStack = error.StackTrace, OutputExists = File.Exists(directPlan.OutputPath) });
                }
                catch (Exception error)
                {
                    facts.Add(new { Lane = "SamePublicNativeEngineExactException", QuarterTurns = turns, Outcome = "Failure", ExceptionType = error.GetType().Name,
                        TechnicalStack = error.StackTrace, OutputExists = File.Exists(directPlan.OutputPath) });
                }
            }
            var receipt = new { Case = "Save65NativeRefusal", manifest.RelativePath, manifest.Bytes, manifest.Sha256, SourcePages = source.NativePages.Length,
                SelectedOriginalPage = selected, NativeGeometry = native, Facts = facts, SqlOpened = false, ArchiveWrite = false, SourceConverted = false };
            File.WriteAllText(Path.Combine(root, "native65-refusal-diagnostic.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
            Check(Native65Runtime.Hash(sealedPath) == manifest.Sha256 && Native65Runtime.Hash(manifest.Input) == manifest.Sha256,
                "Native65Refusal:OriginalAndPrivateDiagnosticSourceUnchanged");
            outputs.Add(receipt);
        }
        Check(DatabaseActivity.ActiveCount == 0, "Native65Refusal:NoSqlAndAllOwnedSourceLeasesDrained");
    }
}
