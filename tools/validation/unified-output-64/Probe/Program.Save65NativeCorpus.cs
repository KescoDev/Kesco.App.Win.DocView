using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using BitMiracle.LibTiff.Classic;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record Native65CorpusManifest
{
    public int SchemaVersion { get; init; } = 1;
    public string Mode { get; init; } = "Baseline";
    public Native65Manifest Target { get; init; } = new();
    public string FileName { get; init; } = "";
    public DocumentImageMetadata[] ExpectedImages { get; init; } = [];
    public Dictionary<int, string> ExpectedHashes { get; init; } = [];
    public DocumentPropertySnapshot? ExpectedProperties { get; init; }
    public int WriterProcessId { get; init; }
    public int SavedImageId { get; init; }
    public string SavedSha256 { get; init; } = "";
    public long SavedBytes { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public int RenderBound { get; init; }
    public string PixelSha256 { get; init; } = "";
    public int PhysicalWidth { get; init; }
    public int PhysicalHeight { get; init; }
    public string PhysicalPixelSha256 { get; init; } = "";
    public string PageTextSha256 { get; init; } = "";
    [JsonIgnore] internal string InputPath => Path.Combine(@"C:\Dev\corpus\small", FileName);
    internal static readonly Dictionary<string, (int Pages, long Bytes, string Sha)> Inputs = new(StringComparer.Ordinal)
    {
        ["document.pdf"] = (3, 6565, "F5F8C352C9099FF6E08D53E4BCF870271C054298B2FC02DDA8135069A536490B"),
        ["color.tif"] = (3, 174466, "C105406A8D38A50A998EC4630F7F71D8D12C34E4089171740032F509118D024C"),
        ["bilevel.tif"] = (2, 32072, "C5E43582D3740F7C6B72FD62B17E3B0ED34A5CC49E88784AE98303F28ED948DC"),
        ["large.tif"] = (2, 842520, "C2BB06D05E0A92C6CC8615B402850F1A396310C989ED47360DAC4427A4E3C814"),
        ["tiled.tif"] = (2, 16508, "A71DDB0B4A6C85684DDE450248E75685FA90D5A500DA3A7CF1AE8E3632E1D109"),
        ["malformed.tif"] = (0, 8, "A0EFE1BD51FE8F4CC8B75F221DF5889A3DEDEB5DFED38B993C1C801D8FA0E72C")
    };
    internal static Native65CorpusManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 131072)
            throw new InvalidDataException("Bounded absolute corpus manifest required.");
        var value = JsonSerializer.Deserialize<Native65CorpusManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing corpus manifest.");
        value.Target.Validate(value.Mode == "Save");
        static bool Hash(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        if (value.Mode is not ("Baseline" or "Save" or "Malformed" or "Verify" or "SourceInspect") || value.Target.Action != "AddLocalEditorNewImage" ||
            value.Target.NativeWritesApproved != (value.Mode == "Save") || !Inputs.TryGetValue(value.FileName, out var input) ||
            (value.Mode is not ("Baseline" or "SourceInspect") && (value.Mode == "Malformed") != (input.Pages == 0)) || new FileInfo(value.InputPath).Length != input.Bytes ||
            Native65Runtime.Hash(value.InputPath) != input.Sha || value.ExpectedImages is null || value.ExpectedHashes is null ||
            (value.Mode is not ("Baseline" or "SourceInspect") && (value.ExpectedImages.Length is < 1 or > 16 || value.ExpectedImages.Any(image => image.DocumentId != value.Target.DocumentId) ||
                value.ExpectedImages.Select(image => image.ImageId).Distinct().Count() != value.ExpectedImages.Length ||
                value.ExpectedHashes.Count != value.ExpectedImages.Length || value.ExpectedImages.Any(image => !value.ExpectedHashes.TryGetValue(image.ImageId, out string? hash) || !Hash(hash)) ||
                value.ExpectedProperties is not { ActorId: 4, AllowedFields: DocumentPropertyFields.All } properties ||
                properties.DocumentId != value.Target.DocumentId || properties.Values.Description != value.Target.ExpectedDescription)) ||
            (value.Mode == "Verify" && (value.WriterProcessId <= 0 || value.WriterProcessId == Environment.ProcessId || value.SavedImageId <= 0 ||
                value.SavedBytes <= 0 || !Hash(value.SavedSha256) || !Hash(value.PixelSha256) ||
                value.PixelWidth <= 0 || value.PixelHeight <= 0 || (long)value.PixelWidth * value.PixelHeight > 32_000_000L ||
                (value.FileName != "document.pdf" && (value.PhysicalWidth <= 0 || value.PhysicalHeight <= 0 || (long)value.PhysicalWidth * value.PhysicalHeight > 32_000_000L || !Hash(value.PhysicalPixelSha256))) ||
                value.RenderBound is < 1 or > 4096 || !value.ExpectedImages.Any(image => image.ImageId == value.SavedImageId))))
            throw new InvalidDataException("Corpus test must bind exact approved source, baseline, mode and one operation.");
        for (FileSystemInfo? item = new FileInfo(value.InputPath); item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Corpus path cannot traverse a reparse point.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativeCorpusAsync(string manifestPath)
    {
        var manifest = Native65CorpusManifest.Read(manifestPath);
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Corpus acceptance requires Native backend.");
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, boundWorker);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        if (manifest.Mode == "SourceInspect") { await Native65CorpusInspectAsync(manifest, token); return; }
        if (manifest.Mode == "Save") { await Native65CorpusSaveAsync(manifest, token); return; }
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenReadOnlyPortAsync(manifest.Target, telemetry, token);
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var propertyStore = new SqlDocumentPropertyStore(database);
        var context = new DocumentNodeContext(manifest.Target.DocumentId);
        var before = await propertyStore.ReadAsync(context, manifest.Target.DocumentId, token);
        var content = await reader.ReadAsync(context, manifest.Target.DocumentId, token) ?? throw new InvalidDataException("No corpus target content.");
        var properties = await propertyStore.ReadAsync(context, manifest.Target.DocumentId, token);
        Check(before is not null && properties is { ActorId: 4, AllowedFields: DocumentPropertyFields.All } && before.HasSameRevision(properties) &&
            properties.Values.Description == manifest.Target.ExpectedDescription && properties.Values.TypeId == manifest.Target.DocumentTypeId &&
            properties.Signatures.IsEmpty && content.MainImageId == manifest.Target.ExpectedMainImageId && content.Images.Count is >= 1 and <= 16,
            "Native65Corpus:FreshStableAuthorizedTarget");
        await Native65RequireOwnedLocationsAsync(reader, context, content.Images, token);
        var hashes = content.Images.ToDictionary(image => image.ImageId, image => Native65Runtime.Hash(Native65OwnedCanonicalPath(image)));
        if (manifest.Mode == "Baseline")
        {
            var template = manifest with { Mode = manifest.FileName == "malformed.tif" ? "Malformed" : "Save", Target = manifest.Target with { NativeWritesApproved = false },
                ExpectedImages = content.Images.ToArray(), ExpectedHashes = hashes, ExpectedProperties = properties };
            File.WriteAllText(Path.Combine(root, "native65-corpus-save-template.json"), JsonSerializer.Serialize(template, Native65Runtime.Json));
            Check(telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0, "Native65Corpus:BaselineCannotAuthorizeWrites");
            outputs.Add(new { Case = "Save65NativeCorpusBaseline", manifest.FileName, manifest.Target.DocumentId, ImageIds = hashes.Keys.Order().ToArray(), NativeImageRpcs = 0 });
            return;
        }
        Native65CorpusRequireBaseline(manifest, content.Images, properties!, hashes);
        if (manifest.Mode == "Malformed")
        {
            await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "malformed-work"), worker, new NoArchive(),
                NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            using var registration = provider.RegisterImport(manifest.InputPath);
            bool refused = false; string? issue = null;
            try { await using var source = await provider.OpenImportAsync(registration.Selection, token); }
            catch (DocumentContentException exception) { refused = true; issue = exception.GetType().Name; }
            catch (InvalidDataException exception) { refused = true; issue = exception.GetType().Name; }
            Check(refused, "Native65Corpus:MalformedRefusedByActualNativeInspectionBeforeCaptureOrSave");
            var after = await reader.ReadAsync(context, manifest.Target.DocumentId, token) ?? throw new InvalidDataException("Target disappeared.");
            var afterProperties = await propertyStore.ReadAsync(context, manifest.Target.DocumentId, token);
            Native65CorpusRequireBaseline(manifest, after.Images, afterProperties!, after.Images.ToDictionary(image => image.ImageId, image => Native65Runtime.Hash(Native65OwnedCanonicalPath(image))));
            Check(Native65Runtime.Hash(manifest.InputPath) == Native65CorpusManifest.Inputs[manifest.FileName].Sha && telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0,
                "Native65Corpus:MalformedSourceAndArchiveUnchangedNoRpcActive0");
            outputs.Add(new { Case = "Save65NativeCorpusMalformed", manifest.FileName, Refusal = issue, SaveCalled = false, NativeImageRpcs = 0 });
            return;
        }
        var journal = new ProcessDocumentSaveJournal(boundWorker, NullLogger<ProcessDocumentSaveJournal>.Instance);
        var entry = await journal.ReadAsync(manifest.Target.OperationId, token) ?? throw new InvalidDataException("Missing completed corpus save.");
        DocumentSaveJournalRules.Validate(entry);
        var image = content.Images.Single(image => image.ImageId == manifest.SavedImageId);
        Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive && entry.Mode == DocumentSaveMode.NewImage &&
            entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Identities == new DocumentSaveIdentities(manifest.Target.DocumentId, image.ImageId) &&
            entry.Required == entry.Completed && !entry.CleanupPending && entry.Artifact is not null && entry.Artifact.Pages == 1 &&
            entry.Artifact.Sha256 == manifest.SavedSha256 && entry.Artifact.Bytes == manifest.SavedBytes && image.Bytes == manifest.SavedBytes && image.Pages == 1,
            "Native65Corpus:FreshProcessExactCompletedNewRenditionReceipt");
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(boundWorker, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await Native65CorpusCheckReopenAsync(manifest, catalog, context, image, telemetry, token);
        Check(Native65Runtime.Hash(manifest.InputPath) == Native65CorpusManifest.Inputs[manifest.FileName].Sha && telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0,
            "Native65Corpus:FreshProcessNoSaveNoRecoverySourceUnchangedActive0");
        var receipt = new { Case = "Save65NativeCorpusVerify", ProcessId = Environment.ProcessId, manifest.WriterProcessId, manifest.FileName,
            manifest.Target.OperationId, manifest.SavedImageId, manifest.SavedSha256, manifest.PixelWidth, manifest.PixelHeight, manifest.PixelSha256,
            NativeImageRpcs = 0, SaveCalled = false, RecoveryCalled = false, FreshRam = true };
        outputs.Add(receipt);
        File.WriteAllText(Path.Combine(root, "native65-corpus-fresh-verification.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
    }

    private static async Task Native65CorpusInspectAsync(Native65CorpusManifest manifest, CancellationToken token)
    {
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "inspection-work"), worker, new NoArchive(),
            NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        using var registration = provider.RegisterImport(manifest.InputPath);
        await using var source = await provider.OpenImportAsync(registration.Selection, token);
        var geometry = source.NativePages[1];
        int bound = Math.Min(PageProtocol.MaxDimension, checked((int)Math.Ceiling(Math.Max(geometry.Width, geometry.Height))));
        object Facts(PageFrame frame) => new { frame.Width, frame.Height, frame.SourceGeometry, Sha256 = Convert.ToHexString(SHA256.HashData(frame.Pixels)) };
        var p0 = await provider.RenderAsync(source, new(Guid.NewGuid(), source.Id, 1, geometry, new(0), geometry.Bounds), null, new(), bound, bound, token);
        var p1 = await provider.RenderAsync(source, new(Guid.NewGuid(), source.Id, 1, geometry, new(1), geometry.Bounds), null, new(), bound, bound, token);
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(type, Instance, null, [worker, NullLogger.Instance], null)!;
        PageFrame d0, d1;
        try
        {
            d0 = await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport,
                [new DocView.Imaging.Contracts.PageRequest(manifest.InputPath, 1, bound, bound, 0, ExpectedPages: source.NativePages.Length), token])!;
            d1 = await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport,
                [new DocView.Imaging.Contracts.PageRequest(manifest.InputPath, 1, bound, bound, 1, ExpectedPages: source.NativePages.Length), token])!;
        }
        finally { await (ValueTask)type.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
        var result = new { Case = "Save65NativeCorpusSourceInspect", manifest.FileName, NativePageGeometry = geometry,
            First = source.NativePages[0], Last = source.NativePages[^1], RequestedBound = bound, PageProtocol.MaxDimension,
            ProviderFullRoiQ0 = Facts(p0), ProviderFullRoiQ1 = Facts(p1), DirectNoRoiQ0 = Facts(d0), DirectNoRoiQ1 = Facts(d1),
            SaveCalled = false, SqlOpened = false, NativeImageRpcs = 0 };
        File.WriteAllText(Path.Combine(root, "native65-corpus-source-inspection.json"), JsonSerializer.Serialize(result, Native65Runtime.Json));
        Check(Native65Runtime.Hash(manifest.InputPath) == Native65CorpusManifest.Inputs[manifest.FileName].Sha, "Native65Corpus:ReadonlySourceInspectionPreservesInput");
        outputs.Add(result);
    }
    private static void Native65CorpusRequireBaseline(Native65CorpusManifest manifest, IEnumerable<DocumentImageMetadata> images,
        DocumentPropertySnapshot properties, IReadOnlyDictionary<int, string> hashes)
    {
        Check(properties is not null && manifest.ExpectedProperties!.HasSameRevision(properties) &&
            images.OrderBy(image => image.ImageId).SequenceEqual(manifest.ExpectedImages.OrderBy(image => image.ImageId)) &&
            hashes.Count == manifest.ExpectedHashes.Count && hashes.All(pair => manifest.ExpectedHashes.TryGetValue(pair.Key, out string? hash) && pair.Value == hash),
            "Native65Corpus:ExactMetadataPropertiesAndCanonicalBaseline");
    }

    private static async Task Native65CorpusSaveAsync(Native65CorpusManifest manifest, CancellationToken token)
    {
        var runtime = await Native65Runtime.OpenAsync(manifest.Target, worker, root, token);
        Exception? primary = null;
        try
        {
            var before = await runtime.RequireFreshTargetAsync(token);
            await Native65RequireOwnedLocationsAsync(runtime.ContentReader, before.Origin, before.Images, token);
            Native65CorpusRequireBaseline(manifest, before.Images, before.Properties,
                before.Images.ToDictionary(image => image.ImageId, image => Native65Runtime.Hash(Native65OwnedCanonicalPath(image))));
            using var registration = runtime.Artifacts.RegisterImport(manifest.InputPath);
            await using var source = await runtime.Artifacts.OpenImportAsync(registration.Selection, token);
            Check(source.NativePages.Length == Native65CorpusManifest.Inputs[manifest.FileName].Pages && source.Bytes == Native65CorpusManifest.Inputs[manifest.FileName].Bytes &&
                source.Sha256 == Native65CorpusManifest.Inputs[manifest.FileName].Sha, "Native65Corpus:ExactNativeSourceAdmission");
            var geometry = source.NativePages[1];
            if (geometry.Width <= 0 || geometry.Height <= 0 || geometry.Width * geometry.Height > 32_000_000L || Math.Max(geometry.Width, geometry.Height) > 16384)
                throw new InvalidDataException("Selected corpus page exceeds explicit 32M-pixel native-fidelity test budget; no save attempted.");
            bool pdf = manifest.FileName == "document.pdf";
            int bound = pdf ? 800 : Math.Min(PageProtocol.MaxDimension, checked((int)Math.Ceiling(Math.Max(geometry.Width, geometry.Height))));
            var physical = pdf ? (Width: 0, Height: 0, Sha256: "") : Native65CorpusRawTiff(manifest.InputPath, 1, true);
            PageFrame? expected = pdf ? await Native65EditorDirectPdfAsync(manifest.InputPath, 1, source.NativePages.Length, 1, token) : null;
            await using var owner = await OutputEditingOwner.OpenAsync(source, null, Guid.NewGuid(), () => true,
                runtime.Artifacts, runtime.Artifacts, runtime.Artifacts, new Authors(), NullLogger<DocumentEditingSession>.Instance, token);
            var initial = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            var rotated = await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[1].Id], 1), token);
            Check(rotated.Outcome == EditingRequestOutcome.Applied && rotated.State!.Graph.IsDirty &&
                rotated.State.Graph.Pages.Where((_, index) => index != 1).All(page => page.Transform.QuarterTurns == 0),
                "Native65Corpus:ActualOwnerRotatesOnlySelectedSecondPage");
            var dirty = rotated.State!.Graph;
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel(); bool refused = false;
                try { var cancellation = await owner.ExecuteAsync(new CaptureEditingOutputCopy(dirty.Revision, [dirty.Pages[1].Id]), cancelled.Token); refused = cancellation.Outcome == EditingRequestOutcome.Cancelled && cancellation.OutputCopy is null; }
                catch (OperationCanceledException) { refused = true; }
                Check(refused && (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph == dirty && runtime.Telemetry.ImageDispatches == 0,
                    "Native65Corpus:CancelledCapturePreservesExactDirtyGraphBeforeAnyRpc");
            }
            var captured = await owner.ExecuteAsync(new CaptureEditingOutputCopy(dirty.Revision, [dirty.Pages[1].Id]), token);
            var capture = captured.OutputCopy ?? throw new InvalidDataException("Actual local capture missing.");
            await using var import = new LocalEditorDocumentSaveImport(runtime.Artifacts, capture);
            await import.InitializeAsync(token); import.RequireCurrent();
            var people = before.Properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray();
            if (people.IsEmpty) throw new InvalidDataException("Target lacks required native persons.");
            var request = new DocumentSaveRequest(manifest.Target.OperationId, 4, before.Origin, before.Properties, import.Source,
                new(DocumentSaveMode.NewImage, 1, before.Properties.DocumentId, null, null, false, null,
                    new(before.Properties.Values, !string.IsNullOrEmpty(before.Properties.Values.Name), string.IsNullOrEmpty(before.Properties.Values.Number), people)),
                new(import.Format, [], []), [], null, []);
            request.Validate(); import.RequireCurrent();
            File.WriteAllText(Path.Combine(root, "native65-corpus-before-submit.json"), JsonSerializer.Serialize(new
            { manifest.FileName, request.OperationId, SourceSha256 = source.Sha256, SourcePages = source.NativePages.Length, SelectedPage = 2,
                FirstGeometry = source.NativePages[0], LastGeometry = source.NativePages[^1], SelectedGeometry = geometry, NativePixelBudget = 32_000_000L }, Native65Runtime.Json));
            var result = await runtime.Saves.SubmitAsync(request, token);
            Native65WriteReceipt("corpus-result", result);
            Check(result.IsComplete && result.Backend == DocumentSaveBackend.NativeArchive && result.Identities is { } ids &&
                ids.DocumentId == manifest.Target.DocumentId && !manifest.ExpectedImages.Any(image => image.ImageId == ids.ImageId),
                "Native65Corpus:OneActualNativeNewRenditionCompleted");
            var entry = await Native65RequireCompletedAsync(runtime, request.OperationId, result, token);
            var after = await runtime.RequireFreshTargetAsync(token);
            var saved = after.Images.Single(image => image.ImageId == result.Identities!.ImageId);
            Check(after.Images.Length == before.Images.Length + 1 && after.MainImageId == before.MainImageId &&
                after.Images.Where(image => image.ImageId != saved.ImageId).OrderBy(image => image.ImageId).SequenceEqual(before.Images.OrderBy(image => image.ImageId)) &&
                before.Images.All(image => Native65Runtime.Hash(Native65OwnedCanonicalPath(image)) == manifest.ExpectedHashes[image.ImageId]) &&
                runtime.Telemetry.ImageDispatches == 1, "Native65Corpus:ExactMainAllOldImagesAndOneRpc");
            await Native65RequireOwnedLocationsAsync(runtime.ContentReader, after.Origin, after.Images, token);
            string canonical = Native65OwnedCanonicalPath(saved);
            Check(saved.Pages == 1 && saved.Bytes == entry.Artifact!.Bytes && new FileInfo(canonical).Length == saved.Bytes &&
                Native65Runtime.Hash(canonical) == entry.Artifact.Sha256, "Native65Corpus:CanonicalExactReceipt");
            if (!pdf)
            {
                var actualPhysical = Native65CorpusRawTiff(canonical, 0, false);
                Check(actualPhysical == physical, "Native65Corpus:FullNativePhysicalPixelsGeometryAndRotationExact");
                expected = await Native65CorpusDirectAsync(canonical, 0, 1, bound, 0, token);
            }
            var verification = manifest with { Mode = "Verify", Target = manifest.Target with { NativeWritesApproved = false },
                ExpectedProperties = after.Properties, ExpectedImages = after.Images.ToArray(),
                ExpectedHashes = after.Images.ToDictionary(image => image.ImageId, image => Native65Runtime.Hash(Native65OwnedCanonicalPath(image))),
                WriterProcessId = Environment.ProcessId, SavedImageId = saved.ImageId, SavedSha256 = entry.Artifact!.Sha256, SavedBytes = saved.Bytes,
                PixelWidth = expected!.Width, PixelHeight = expected.Height, RenderBound = bound,
                PhysicalWidth = physical.Width, PhysicalHeight = physical.Height, PhysicalPixelSha256 = physical.Sha256,
                PixelSha256 = Convert.ToHexString(SHA256.HashData(expected.Pixels)), PageTextSha256 = pdf ? Native65PdfTextHashes(manifest.InputPath)[1] : "" };
            await Native65CorpusCheckReopenAsync(verification, runtime.Content, after.Origin, saved, runtime.Telemetry, token);
            Check((await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph == dirty && dirty.IsDirty && import.IsCurrent &&
                Native65Runtime.Hash(manifest.InputPath) == Native65CorpusManifest.Inputs[manifest.FileName].Sha && DatabaseActivity.ActiveCount == 0,
                "Native65Corpus:SourceBytesDirtyGraphAndHeldImportPreservedAfterSave");
            File.WriteAllText(Path.Combine(root, "native65-corpus-verify-manifest.json"), JsonSerializer.Serialize(verification, Native65Runtime.Json));
            outputs.Add(new { Case = "Save65NativeCorpusSave", ProcessId = Environment.ProcessId, manifest.FileName, request.OperationId,
                result.Identities, SavedSha256 = entry.Artifact.Sha256, saved.Bytes, SourcePages = source.NativePages.Length, SavedPages = 1,
                SelectedPage = 2, QuarterTurns = 1, expected.Width, expected.Height, verification.PixelSha256,
                verification.PhysicalWidth, verification.PhysicalHeight, verification.PhysicalPixelSha256, NativeImageRpcs = runtime.Telemetry.ImageDispatches,
                OriginalDirtyPreserved = true, SourceSha256 = source.Sha256, ActualWpfCommands = false, NativeArchiveRpc = true });
        }
        catch (Exception exception) { primary = exception; Native65RecordFailure("corpus-original", exception, manifest.Target.OperationId); throw; }
        finally
        {
            try { await runtime.DisposeAsync(); }
            catch (Exception cleanup) { Native65RecordFailure("corpus-cleanup", cleanup, manifest.Target.OperationId); if (primary is null) throw; }
        }
    }

    // Independent physical oracle: normalized RGBA samples, one source and at most one rotated buffer.
    // This never uses the smaller preview budget, encoder output as its own source oracle, or tolerance.
    internal static (int Width, int Height, string Sha256) Native65CorpusRawTiff(string path, int page, bool clockwise)
    {
        using var tiff = Tiff.Open(path, "r") ?? throw new InvalidDataException("Physical TIFF oracle cannot open input.");
        if (page < 0 || page > short.MaxValue || !tiff.SetDirectory((short)page)) throw new InvalidDataException("Physical TIFF oracle page unavailable.");
        int width = tiff.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
        int height = tiff.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        int orientation = tiff.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt();
        if (width <= 0 || height <= 0 || (long)width * height > 32_000_000L || orientation is < 1 or > 4)
            throw new InvalidDataException("Physical TIFF oracle supports up to32M native pixels and non-axis-swapped source orientation only; no save attempted.");
        var samples = new int[checked(width * height)];
        if (!tiff.ReadRGBAImageOriented(width, height, samples, Orientation.TOPLEFT)) throw new InvalidDataException("Physical TIFF oracle could not decode every sample.");
        if (!clockwise) return (width, height, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan()))));
        var rotated = new int[samples.Length];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) rotated[x * height + height - 1 - y] = samples[y * width + x];
        return (height, width, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(rotated.AsSpan()))));
    }

    private static async Task<PageFrame> Native65CorpusDirectAsync(string path, int page, int pages, int bound, int turns, CancellationToken token)
    {
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(type, Instance, null, [worker, NullLogger.Instance], null)!;
        try
        {
            return await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport,
                [new DocView.Imaging.Contracts.PageRequest(path, page, bound, bound, turns, ExpectedPages: pages), token])!;
        }
        finally { await (ValueTask)type.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
    }
    private static async Task Native65CorpusCheckReopenAsync(Native65CorpusManifest manifest, DocumentContentCatalog catalog,
        DocumentReadContext context, DocumentImageMetadata image, Native65Telemetry telemetry, CancellationToken token)
    {
        string path = Native65OwnedCanonicalPath(image);
        Check(Native65Runtime.Hash(path) == manifest.SavedSha256 && (manifest.FileName != "document.pdf" ||
            Native65PdfTextHashes(path).SequenceEqual([manifest.PageTextSha256])), "Native65Corpus:PhysicalSelectedPageTextAndCanonicalSha");
        if (manifest.FileName != "document.pdf")
        {
            var physical = Native65CorpusRawTiff(path, 0, false);
            Check(physical.Width == manifest.PhysicalWidth && physical.Height == manifest.PhysicalHeight && physical.Sha256 == manifest.PhysicalPixelSha256,
                "Native65Corpus:FullNativePhysicalReopenMatchesIndependentSourceRotation");
        }
        using var display = catalog.RetainDisplayImage(context, image);
        await catalog.PrepareThumbnailsAsync(context, image, token);
        int count = telemetry.CommandCount;
        var frame = await catalog.RenderAsync(context, image, 0, manifest.RenderBound, manifest.RenderBound, 0, token);
        Check(frame.Width == manifest.PixelWidth && frame.Height == manifest.PixelHeight &&
            Convert.ToHexString(SHA256.HashData(frame.Pixels)) == manifest.PixelSha256, "Native65Corpus:OrdinaryReopenExactNativeSelectedPixelsGeometryAndRotation");
        Check(count == telemetry.CommandCount, "Native65Corpus:OrdinaryPageSql0AfterAdmission");
    }
}
