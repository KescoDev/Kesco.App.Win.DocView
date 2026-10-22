using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Private binary-stdio document/owned-files host; requests are owned and terminated by the parent application.</summary>
/// <remarks>
/// Synchronous codec work is intentionally isolated here. Stdout contains length-prefixed JSON plus BGRA only.
/// EOF exits and closes resources; cancellation/deadline kills this process. It has no database or UI access.
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--source-snapshot-v1-stdio"]) return SourceSnapshotHost.Run();
        if (args is ["--tiff-backend-v1-stdio"])
        {
            using var identityOutput = Console.OpenStandardOutput();
            byte[] identity = JsonSerializer.SerializeToUtf8Bytes(TiffDiagnostics.Identity());
            byte[] identityPrefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(identityPrefix, identity.Length);
            identityOutput.Write(identityPrefix); identityOutput.Write(identity); identityOutput.Flush(); return 0;
        }
        if (args is ["--private-journal-v1-stdio"]) return PrivateJournalHost.Run();
        if (args is ["--private-save-artifact-v1-stdio"]) return PrivateSaveArtifactHost.Run();
        if (args is ["--private-archive-stage-v1-stdio"]) return PrivateArchiveStageHost.Run();
        if (args is ["--native-archive-stage-v1-stdio"]) return PrivateArchiveStageHost.Run(native: true);
        if (args is ["--private-archive-commit-v1-stdio"]) return PrivateArchiveCommitHost.Run();
        if (args is ["--private-stand-catalog-v1-stdio"]) return PrivateStandCatalogHost.Run();
        if (args is ["--private-archive-probe-v1-stdio"]) return PrivateArchiveProbeHost.Run();
        if (args is ["--delete-private-stdio"]) return PrivateArtifactCleanupHost.Run();
        if (args is ["--prepare-stdio"]) return SourcePreparationHost.Run();
        if (args is ["--prepare-held-stdio"]) return SourcePreparationHost.Run(heldSource: true);
        if (args is ["--prepare-output-stdio"]) return NativeOutputHost.Run();
        if (args is ["--annotations-once-stdio"]) return AnnotationInspectionHost.Run();
        if (args is ["--annotation-groups-once-stdio"]) return AnnotationGroupHost.Run();
        if (args is ["--render-annotations-v1-stdio"]) return AnnotationRenderHost.Run();
        if (args is ["--stamp-bitmap-v1-stdio"]) return StampBitmapHost.Run();
        if (args is ["--stamp-bmp-v1-stdio"]) return StampBmpHost.Run();
        if (args is ["--domain-administrator-v1-stdio"]) return DomainAdministratorHost.Run();
        if (args is ["--stamp-compose-v1-stdio"]) return StampCompositionHost.Run();
        bool oneShot = args is ["--render-once-stdio"] or ["--render-color-v2-stdio"];
        if (!oneShot && args is not ["--stdio"]) return 2;
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        // Native TIFF warnings can contain filenames; keep them out of the transport and application logs.
        Console.SetError(TextWriter.Null);
        using var renderer = PreviewRenderingHost.Create();
        using var decoder = new PageDecoder(new SkiaAnnotationRasterizer(), new SkiaRasterPageDecoder(renderer), new SkiaPdfAnnotationAppearance(), renderer);
        byte[] prefix = new byte[4];
        while (true)
        {
            int first = input.ReadByte(); if (first < 0) return 0;
            prefix[0] = (byte)first; input.ReadExactly(prefix.AsSpan(1));
            int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > PageProtocol.MaxHeaderBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            PageFrame? frame = null; PageReply reply; Guid sourceGeneration = Guid.Empty;
            using var measurement = TiffDiagnostics.BeginRequest();
            try
            {
                var request = JsonSerializer.Deserialize<PageRequest>(json) ?? throw new InvalidDataException();
                sourceGeneration = request.Snapshot?.Generation ?? Guid.Empty;
                if (request.ProbeOnly)
                {
                    if (oneShot) throw new ArgumentException("One-shot render cannot be a metadata probe.");
                    reply = new(0, 0, 0, 0, null, 0, decoder.Probe(request));
                }
                else
                {
                    renderer.BeginRequest();
                    frame = decoder.Render(request);
                    reply = new(frame.PageCount, frame.Width, frame.Height, frame.Pixels.Length, null, frame.DecodeMilliseconds, frame.SourceEvidence?.Stamp, frame.StampView, renderer.Outcome)
                    { SourceGeometry = frame.SourceGeometry, Purpose = frame.Purpose, PdfDiagnostics = frame.PdfDiagnostics, HasMissingRasterBlocks = frame.HasMissingRasterBlocks };
                }
            }
            catch (Exception error)
            {
                string code = error switch
                {
                    FileNotFoundException or DirectoryNotFoundException => "MissingFile",
                    UnauthorizedAccessException => "AccessDenied",
                    UnsupportedDocumentFeaturesException => "UnsupportedContent",
                    NotSupportedException => "Unsupported",
                    ArgumentOutOfRangeException => "PageRange",
                    FileMetadataMismatchException => "IntegrityViolation",
                    _ => "DecodeFailed"
                };
                var detail = error switch
                {
                    UnsupportedDocumentFeaturesException feature => feature.Diagnostic ?? new("ContentAdmission", "UnsupportedFeature", feature.Reason.ToString()),
                    FileMetadataMismatchException mismatch => mismatch.Diagnostic ?? new("SourceMetadata", "UnspecifiedIntegrityMismatch"),
                    _ => error.Data[PageFailureDiagnostic.ExceptionDataKey] as PageFailureDiagnostic ??
                        new PageFailureDiagnostic("PageDecode", code, error.GetType().Name.Split('`')[0])
                };
                string backend = typeof(PageDecoder).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                    .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "DocViewTiffBackend")?.Value ?? "Unknown";
                detail = detail with { Backend = backend, HResult = error.HResult };
                detail.Validate();
                reply = new(0, 0, 0, 0, code, 0) { Failure = detail };
            }
            reply = reply with { SourceGeneration = sourceGeneration };
            if (frame is not null) measurement.CaptureTransportFrame(frame);
            // Identity is probed separately if DLL loading itself failed; never mask a finite DecodeFailed reply.
            try { reply = reply with { TiffDiagnostics = measurement.Snapshot() }; }
            catch when (reply.Error is not null) { /* A missing codec must not mask the original refusal. */ }
            json = JsonSerializer.SerializeToUtf8Bytes(reply);
            BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json);
            if (frame is not null) output.Write(frame.Pixels);
            output.Flush();
            if (oneShot) return frame is not null ? 0 : 4;
        }
    }
}
