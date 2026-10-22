using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Forwards bounded worker-owned timing facts through the existing structured logger.</summary>
internal static class TiffDiagnosticLogging
{
    internal static void Write(ILogger logger, TiffRequestDiagnostics? diagnostics, bool targetedFailure = false)
    {
        if (diagnostics is null || diagnostics.Version != 1) return;
        if (!targetedFailure && !logger.IsEnabled(LogLevel.Debug)) return;
        if (!Guid.TryParseExact(diagnostics.OperationId, "N", out _) || diagnostics.Frequency <= 0 ||
            diagnostics.Identity is null || diagnostics.Identity.Backend is not ("Managed" or "Native") ||
            diagnostics.Identity.LibraryVersion.Length > 2048 || diagnostics.Stages is null || diagnostics.Stages.Length > 16 ||
            diagnostics.Stages.Any(stage => stage.Stage.Length > 64 || stage.StartTick < 0 || stage.DurationTicks < 0 || stage.Calls < 1))
            throw new InvalidDataException("Invalid optional worker diagnostics.");
        logger.LogInformation(new EventId(2104, "TiffBackendDiagnostics"),
            "Worker codec {WorkerOperationId}, backend {TiffBackend}, library {LibraryVersion}, ABI {NativeAbi}, BigTIFF {BigTiff}, codecs {AvailableCodecs}, missing {MissingStages}",
            diagnostics.OperationId, diagnostics.Identity.Backend, diagnostics.Identity.LibraryVersion,
            diagnostics.Identity.NativeAbi, diagnostics.Identity.BigTiff,
            string.Join(",", diagnostics.Identity.AvailableCodecs.Take(32)).Substring(0, Math.Min(1024, string.Join(",", diagnostics.Identity.AvailableCodecs.Take(32)).Length)),
            string.Join(",", diagnostics.Missing.Take(16)));
        if (diagnostics.Structure is { } structure)
        {
            if (structure.Tags.Length > 16) throw new InvalidDataException("Oversized TIFF structure diagnostic.");
            logger.LogInformation(new EventId(2112, "TiffStructure"),
                "TIFF structure {WorkerOperationId}: bytes {FileBytes}, order {ByteOrder}, magic {Magic}, BigTIFF {BigTiff}, first IFD {FirstIfd}, page {PageIndex}, selected {SelectedIfd}, entries {EntryCount}, captured {CapturedEntries}, omitted {OmittedEntries}, truncated {Truncated}, status {Status}",
                diagnostics.OperationId, structure.FileBytes, structure.ByteOrder, structure.Magic, structure.BigTiff,
                structure.FirstIfd, structure.PageIndex, structure.SelectedIfd, structure.EntryCount, structure.CapturedEntries,
                structure.OmittedEntries, structure.Truncated, structure.Status);
            foreach (var tag in structure.Tags)
            {
                if (tag.Values.Length > 4) throw new InvalidDataException("Oversized TIFF tag diagnostic.");
                logger.LogInformation(new EventId(2113, "TiffTechnicalTag"),
                    "TIFF tag {WorkerOperationId}: id {TagId}, type {TagType}, count {TagCount}, value or offset {ValueOrOffset}, numeric values {NumericValues}",
                    diagnostics.OperationId, tag.Id, tag.Type, tag.Count, tag.ValueOrOffset, string.Join(",", tag.Values));
            }
        }
        if (!logger.IsEnabled(LogLevel.Debug)) return;
        if (diagnostics.Edges is { } edges)
        {
            if (edges.Stages.Length > 8 || edges.PageIndex < 0 || edges.QuarterTurns is < 0 or > 3)
                throw new InvalidDataException("Invalid bounded edge capture.");
            logger.LogDebug("TIFF edge context {WorkerOperationId}: source {SourceGeneration}, page {PageIndex}, rotation {Number}, {Mode}, annotations {Enabled}, truncated {Truncated}, ROI x {Offset}, y {State}, {Width}x{Height}",
                Guid.ParseExact(diagnostics.OperationId, "N"), edges.SourceGeneration, edges.PageIndex, edges.QuarterTurns,
                edges.Resampling, edges.SeparateAnnotations, edges.Truncated, edges.Region.X, edges.Region.Y, edges.Region.Width, edges.Region.Height);
            foreach (var stage in edges.Stages) Edge(logger, stage.Stage, stage.Samples, edges.SourceGeneration, edges.PageIndex, Guid.ParseExact(diagnostics.OperationId, "N"));
        }
        // Primitive bounded projections survive the existing protected file policy. The
        // worker CommandId joins these stages to the parent's inherited RequestId/OperationId.
        foreach (var stage in diagnostics.Stages)
            logger.LogDebug(new EventId(2105, "TiffStageTiming"),
                "Worker timing {CommandId}: {Provider}, {Stage}, start {StartTick}, duration {DurationTicks}, frequency {Frequency}, calls {Count}, aggregation {Mode}",
                Guid.ParseExact(diagnostics.OperationId, "N"), diagnostics.Identity.Backend, stage.Stage,
                stage.StartTick, stage.DurationTicks, diagnostics.Frequency, stage.Calls, stage.Aggregation);
        if (diagnostics.LibraryCalls is { } calls)
        {
            if (calls.Clock != "Stopwatch" || calls.Intervals is null || calls.Intervals.Length > 32 || calls.DroppedEvents < 0 ||
                calls.Calls != calls.Intervals.Length + calls.DroppedEvents || calls.Complete != (calls.DroppedEvents == 0) ||
                calls.Intervals.Any(span => span.Library is not ("LibTiffNET" or "NativeLibtiffShim" or "DotNetZlib") ||
                    span.StartTick < 0 || span.DurationTicks < 0 || span.Outcome is not ("Returned" or "Threw")))
                throw new InvalidDataException("Invalid optional direct-library capture.");
            logger.LogDebug(new EventId(2107, "TiffLibraryCapture"),
                "Direct-library capture {CommandId}: calls {Count}, dropped {DroppedCount}, complete {Matches}, scope {Mode}",
                Guid.ParseExact(diagnostics.OperationId, "N"), calls.Calls, calls.DroppedEvents, calls.Complete,
                "SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction");
            foreach (var span in calls.Intervals)
                logger.LogDebug(new EventId(2106, "TiffLibraryInterval"),
                    "Direct-library call {CommandId}: {Provider}, start {StartTick}, duration {DurationTicks}, frequency {Frequency}, outcome {Outcome}",
                    Guid.ParseExact(diagnostics.OperationId, "N"), span.Library, span.StartTick, span.DurationTicks,
                    diagnostics.Frequency, span.Outcome);
        }
    }
    internal static void Failure(ILogger logger, PageFailureDiagnostic? failure)
    {
        if (failure is null) return;
        failure.Validate();
        logger.LogWarning(new EventId(2114, "PageStructuralFailure"),
            "Page refusal: stage {Stage}, reason {Reason}, feature {Feature}, expected {Expected}, actual {Actual}, mark {MarkOrdinal}, kind {MarkKind}, codepage {CodePage}, backend {Backend}, HRESULT {HResult}",
            failure.Stage, failure.Reason, failure.Feature, failure.Expected, failure.Actual, failure.MarkOrdinal,
            failure.MarkKind, failure.CodePage, failure.Backend, failure.HResult);
        if (failure.WangBounds is { } bounds)
            logger.LogWarning(new EventId(2115, "WangParserBounds"),
                "Wang refusal rule {Rule}: position {ParserOffset}, remaining {RemainingBytes}, kind {RecordKind}, descriptor {DescriptorBytes}, data {DataBytes}, parsed {ParsedRecords}",
                bounds.Rule, bounds.Offset, bounds.Remaining, bounds.Kind, bounds.DescriptorBytes, bounds.DataBytes, bounds.ParsedRecords);
        if (failure.CodePage is not null)
            logger.LogWarning(new EventId(2116, "WangEncodingAdmission"),
                "Wang encoding: codepage {CodePage}, source {CodePageSource}, field {EncodingField}, encoded bytes {EncodedFieldBytes}",
                failure.CodePage, failure.CodePageSource ?? (failure.CodePage > 0 ? "ExplicitArchiveProfile" : "Unknown"), failure.EncodingField, failure.EncodedFieldBytes);
        if (failure.WangHeader is not null || failure.SourceObjectKind is not null)
            logger.LogWarning(new EventId(2117, "SourceFramingIdentity"),
                "Source refusal identity: Wang header {WangHeader}, integer width {WangIntegerWidth}, object {SourceObjectKind}, OS code {NativeErrorCode}",
                failure.WangHeader, failure.WangIntegerWidth, failure.SourceObjectKind, failure.HResult is { } code ? code & 65535 : null);
    }
    internal static void ReceivedFrame(ILogger logger, PageReply reply, byte[] pixels, string stage = "IpcRead")
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_TIFF_EDGE_DIAGNOSTICS") != "1" || !logger.IsEnabled(LogLevel.Debug) || reply.TiffDiagnostics?.Edges is not { } context) return;
        Edge(logger, stage, FrameEdgeSampling.Capture(pixels, reply.Width, reply.Height), reply.SourceGeneration,
            context.PageIndex, Guid.ParseExact(reply.TiffDiagnostics.OperationId, "N"));
    }
    internal static void ComposedFrame(ILogger logger, PageFrame frame, byte[] pixels)
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_TIFF_EDGE_DIAGNOSTICS") != "1" || !logger.IsEnabled(LogLevel.Debug) || frame.SourceGeometry?.Space != "Pixels") return;
        Edge(logger, "AfterDbStampComposition", FrameEdgeSampling.Capture(pixels, frame.Width, frame.Height), frame.SourceGeneration,
            frame.SourceGeometry.PageIndex, Guid.Empty);
    }
    private static void Edge(ILogger logger, string stage, FrameEdgeSummary edge, Guid generation, int page, Guid worker)
    {
        if (stage.Length > 64 || edge.Width < 1 || edge.Height < 1 || edge.HorizontalSamples is < 1 or > 128 || edge.VerticalSamples is < 1 or > 128 ||
            edge.TopObserved < 0 || edge.TopObserved > edge.HorizontalSamples || edge.BottomObserved < 0 || edge.BottomObserved > edge.HorizontalSamples ||
            edge.LeftObserved < 0 || edge.LeftObserved > edge.VerticalSamples || edge.RightObserved < 0 || edge.RightObserved > edge.VerticalSamples ||
            edge.TopDark < 0 || edge.TopDark > edge.TopObserved || edge.BottomDark < 0 || edge.BottomDark > edge.BottomObserved ||
            edge.LeftDark < 0 || edge.LeftDark > edge.LeftObserved || edge.RightDark < 0 || edge.RightDark > edge.RightObserved ||
            edge.MinimumAlpha is < -1 or > 255 || edge.MaximumAlpha is < -1 or > 255) throw new InvalidDataException("Invalid edge aggregate.");
        logger.LogDebug("TIFF edge aggregate {WorkerOperationId}: {Stage}, source {SourceGeneration}, page {PageIndex}, {Width}x{Height}, stride {Stride}, selected {HorizontalSamples}/{VerticalSamples}, observed {TopObserved}/{BottomObserved}/{LeftObserved}/{RightObserved}, dark {TopDark}/{BottomDark}/{LeftDark}/{RightDark}, alpha {MinimumAlpha}..{MaximumAlpha}, complete {Complete}",
            worker, stage, generation, page, edge.Width, edge.Height, edge.Stride, edge.HorizontalSamples, edge.VerticalSamples,
            edge.TopObserved, edge.BottomObserved, edge.LeftObserved, edge.RightObserved, edge.TopDark, edge.BottomDark, edge.LeftDark, edge.RightDark, edge.MinimumAlpha, edge.MaximumAlpha, edge.Complete);
    }
    internal static void BinaryIdentity(ILogger logger, string executable)
    {
        foreach (var binary in new[] { (Path: executable, Role: "WorkerExe"), (Path: Path.ChangeExtension(executable, ".dll"), Role: "WorkerAssembly") })
        {
            string hash;
            try { using var input = File.OpenRead(binary.Path); hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { hash = "Unavailable"; }
            logger.LogWarning(new EventId(2118, "WorkerBinaryIdentity"), "Worker binary {Provider}: {DiagnosticFingerprint}", binary.Role, hash);
        }
    }
}
