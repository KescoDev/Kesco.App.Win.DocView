using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record C65GuiFragmentCrop(int X, int Y, int Width, int Height);
internal sealed record C65GuiFragmentVerifyManifest
{
    public int SchemaVersion { get; init; }
    public string EntryRoute { get; init; } = "";
    public string TargetManifestPath { get; init; } = "";
    public string TargetManifestSha256 { get; init; } = "";
    public int SourceDocumentId { get; init; }
    public int SourceImageId { get; init; }
    public int SourcePageNumber { get; init; }
    public C65GuiFragmentCrop Crop { get; init; } = new(0, 0, 0, 0);
    public string CropReceiptPath { get; init; } = "";
    public string CropReceiptSha256 { get; init; } = "";
    public string WriterPinPath { get; init; } = "";
    public string WriterPinSha256 { get; init; } = "";
    public string WorkerPinPath { get; init; } = "";
    public string WorkerPinSha256 { get; init; } = "";
    internal static C65GuiFragmentVerifyManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded GUI fragment wrapper required.");
        var value = JsonSerializer.Deserialize<C65GuiFragmentVerifyManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing GUI fragment wrapper.");
        static bool Bound(string path, string hash, long maximum) => Path.IsPathFullyQualified(path) && new FileInfo(path).Length is > 0 &&
            new FileInfo(path).Length <= maximum && hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit) && Native65Runtime.Hash(path) == hash;
        if (value.SchemaVersion != 1 || value.EntryRoute != "SaveFragment" || value.SourceDocumentId != 37322 || value.SourceImageId != 443 || value.SourcePageNumber != 1 ||
            value.Crop is null || value.Crop.X < 0 || value.Crop.Y < 0 || value.Crop.Width <= 0 || value.Crop.Height <= 0 ||
            (long)value.Crop.X + value.Crop.Width > 1200 || (long)value.Crop.Y + value.Crop.Height > 1600 ||
            !Bound(value.TargetManifestPath, value.TargetManifestSha256, 32768) || !Bound(value.CropReceiptPath, value.CropReceiptSha256, 32768) ||
            !Bound(value.WriterPinPath, value.WriterPinSha256, 16384) || !Bound(value.WorkerPinPath, value.WorkerPinSha256, 16384))
            throw new InvalidDataException("Exact own source443, positive integral page1 crop and hash-bound actual QA provenance required.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65GuiFragmentVerifyAsync(string path)
    {
        var wrapper = C65GuiFragmentVerifyManifest.Read(path);
        var target = C65GuiEntryVerifyManifest.Read(wrapper.TargetManifestPath); // Source QA only; no old worker-binding/full-three-page verifier is invoked.
        Check(target.EntryRoute == "ExternalFolder" && !target.IsPdf && target.DocumentId != wrapper.SourceDocumentId && target.ImageId != wrapper.SourceImageId &&
            target.ExpectedDocumentCount == 163 && target.ExpectedValues.TypeId == 2 &&
            target.ExpectedPersons.OrderBy(person => person.PersonId).ThenBy(person => person.Position).SequenceEqual(new[] { new C65GuiPerson(1, 0), new C65GuiPerson(2, 0) }) &&
            target.ExpectedValues.Name.StartsWith("DOCVIEW-TEST-v1-C65-SAVEFRAGMENT-", StringComparison.Ordinal),
            "C65GuiFragmentVerify:ExactNewTargetAndImmutableExternalC105SourceProvenance");
        string qaRoot = Path.GetDirectoryName(target.FixtureManifestPath)!;
        foreach (string evidencePath in new[] { wrapper.CropReceiptPath, wrapper.WriterPinPath, wrapper.WorkerPinPath })
        {
            if (!Path.GetFullPath(evidencePath).StartsWith(qaRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Fragment QA evidence must remain inside the exact root-owned QA directory.");
            for (FileSystemInfo? item = new FileInfo(evidencePath); item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Fragment QA evidence cannot traverse reparse points.");
        }
        using var cropReceipt = JsonDocument.Parse(File.ReadAllText(wrapper.CropReceiptPath));
        var capture = cropReceipt.RootElement;
        var facts = capture.GetProperty("Facts"); var crop = facts.GetProperty("Fragment"); var editor = facts.GetProperty("Editor");
        Check(capture.GetProperty("Stage").GetString() == "savefragment-original-editor-pinned" && capture.GetProperty("EntryRoute").GetString() == "SaveFragment" &&
            capture.GetProperty("ProcessId").GetInt32() == target.WriterProcessId && !capture.GetProperty("AutoSave").GetBoolean() &&
            !capture.GetProperty("SaveInvokedByHook").GetBoolean() && capture.GetProperty("RootCUANavigation").GetBoolean() &&
            !capture.GetProperty("EditorCommandsInvokedByHook").GetBoolean() && editor.GetProperty("SourceDocument").GetInt32() == wrapper.SourceDocumentId &&
            editor.GetProperty("SourceImage").GetInt32() == wrapper.SourceImageId && editor.GetProperty("DraftId").GetGuid() != Guid.Empty &&
            editor.GetProperty("PageCount").GetInt32() == 3 && !editor.GetProperty("IsClosed").GetBoolean() &&
            crop.GetProperty("X").GetDouble() == wrapper.Crop.X && crop.GetProperty("Y").GetDouble() == wrapper.Crop.Y &&
            crop.GetProperty("Width").GetDouble() == wrapper.Crop.Width && crop.GetProperty("Height").GetDouble() == wrapper.Crop.Height,
            "C65GuiFragmentVerify:ActualRootHookPage1IntegralCropAndSameWriterPinnedBeforeArchiveEntry");
        using var fixture = JsonDocument.Parse(File.ReadAllText(target.FixtureManifestPath));
        using var writerPin = JsonDocument.Parse(File.ReadAllText(wrapper.WriterPinPath));
        using var workerPin = JsonDocument.Parse(File.ReadAllText(wrapper.WorkerPinPath));
        var wp = writerPin.RootElement; var vp = workerPin.RootElement;
        string writerProduct = wp.GetProperty("ProductCommit").GetString() ?? "";
        string writerWpf = wp.GetProperty("WpfSha256").GetString() ?? "";
        string writerApplication = wp.GetProperty("Application").GetString() ?? "";
        string oldImaging = fixture.RootElement.GetProperty("WorkerImagingSha").GetString() ?? "";
        if (writerProduct.Length != 40 || writerProduct.Any(value => !char.IsAsciiHexDigit(value)) || writerWpf.Length != 64 ||
            !Path.IsPathFullyQualified(writerApplication) || !Path.GetFullPath(writerApplication).StartsWith(qaRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            Native65Runtime.Hash(Path.Combine(writerApplication, "DocView.Presentation.Wpf.dll")) != writerWpf ||
            wp.GetProperty("WorkerImagingSha256").GetString() != oldImaging)
            throw new InvalidDataException("Actual new GUI writer pin must remain distinct from old immutable source fixture provenance.");
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Native fragment verifier required.");
        string bound = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, bound);
        Check(vp.GetProperty("SchemaVersion").GetInt32() == 1 && vp.GetProperty("Backend").GetString() == "Native" &&
            vp.GetProperty("Authorizer").GetString() == "RootC65-05" && vp.GetProperty("ImagingCodeUnchangedFromSourceFixture").GetBoolean() &&
            vp.GetProperty("WriterImagingSha256").GetString() == oldImaging &&
            Path.GetFullPath(vp.GetProperty("WorkerPath").GetString()!).Equals(Path.GetFullPath(worker), StringComparison.OrdinalIgnoreCase) &&
            Native65Runtime.Hash(worker) == vp.GetProperty("WorkerSha256").GetString() &&
            Native65Runtime.Hash(Path.Combine(Path.GetDirectoryName(bound)!, "DocView.Imaging.dll")) == vp.GetProperty("ImagingSha256").GetString(),
            "C65GuiFragmentVerify:SeparateRootAuthorizedCurrentNativeVerifierWorkerAndImmutableWriterSourceBinding");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = limit.Token;
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenGuiEntryReadOnlyAsync(target, telemetry, token);
        var sourceRequest = target with { DocumentId = wrapper.SourceDocumentId, ImageId = wrapper.SourceImageId,
            ExpectedValues = target.ExpectedValues with { Name = "DOCVIEW-TEST-v1-C65-EXTERNAL-a451f74b90b34470a25e734dcadae609",
                Date = new DateOnly(2026, 10, 25), Number = "", Protected = false,
                Description = "DOCVIEW-TEST-v1-C65-EXTERNAL-a451f74b90b34470a25e734dcadae609" } };
        await Native65Runtime.OpenGuiEntryReadOnlyAsync(sourceRequest, telemetry, token);
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var properties = new SqlDocumentPropertyStore(database);
        string? sourceCanonical = null; DocumentImageMetadata? outputImage = null;
        foreach (bool source in new[] { true, false })
        {
            var manifest = source ? sourceRequest : target;
            var context = new DocumentNodeContext(manifest.DocumentId);
            var before = await properties.ReadAsync(context, manifest.DocumentId, token);
            var content = await reader.ReadAsync(context, manifest.DocumentId, token) ?? throw new InvalidDataException("Exact source/target fragment content unavailable.");
            var after = await properties.ReadAsync(context, manifest.DocumentId, token);
            Check(before is not null && after is not null && before.HasSameRevision(after) && after.ActorId == 4 && after.AllowedFields == DocumentPropertyFields.All &&
                after.Signatures.IsEmpty && after.Values == manifest.ExpectedValues && after.Persons.All(person => !person.SignatureProtected) &&
                after.Persons.Select(person => new C65GuiPerson(person.PersonId, person.Position)).OrderBy(person => person.PersonId).ThenBy(person => person.Position)
                    .SequenceEqual(manifest.ExpectedPersons.OrderBy(person => person.PersonId).ThenBy(person => person.Position)),
                "C65GuiFragmentVerify:ExactFreshPropertiesPersonsAndPermissions:" + (source ? "Source" : "Target"));
            Check(content.Images.Count == 1 && content.MainImageId == manifest.ImageId && content.Images.Single().ImageId == manifest.ImageId,
                "C65GuiFragmentVerify:ExactSingleImageAndMain:" + (source ? "Source" : "Target"));
            var image = content.Images.Single();
            await Native65RequireOwnedLocationsAsync(reader, context, [image], token);
            string canonical = Native65OwnedCanonicalPath(image);
            Check(image.PrintedFormId is null && image.Format == "TIF" && image.Pages == (source ? 3 : 1) && new FileInfo(canonical).Length == image.Bytes,
                "C65GuiFragmentVerify:CanonicalMetadataAndArchive1:" + (source ? "Source" : "Target"));
            if (source)
            {
                sourceCanonical = canonical;
                Check(image.Bytes == 174466 && Native65Runtime.Hash(canonical) == target.SourceSha256, "C65GuiFragmentVerify:OriginalSource443RemainsC105ThreePages");
            }
            else outputImage = image;
        }
        var journal = new ProcessDocumentSaveJournal(bound, NullLogger<ProcessDocumentSaveJournal>.Instance);
        var entry = await journal.ReadAsync(target.OperationId, token) ?? throw new InvalidDataException("Exact fragment native operation unavailable.");
        DocumentSaveJournalRules.Validate(entry);
        Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive && entry.Mode == DocumentSaveMode.NewDocument &&
            entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Required == entry.Completed && !entry.CleanupPending &&
            entry.Identities == new DocumentSaveIdentities(target.DocumentId, target.ImageId) && entry.Artifact is not null && entry.Artifact.Format == EditingOutputFormat.Tiff &&
            entry.Artifact.Pages == 1 && entry.Artifact.Bytes == outputImage!.Bytes,
            "C65GuiFragmentVerify:TrustedCompletedNativeNewDocumentAndAllRequiredActions");
        string outputPath = Native65OwnedCanonicalPath(outputImage!);
        Check(Native65Runtime.Hash(outputPath) == entry.Artifact!.Sha256, "C65GuiFragmentVerify:CanonicalExactTrustedJournalSha");
        var rawExpected = C65GuiFragmentRawCrop(target.SourcePath, wrapper.Crop);
        var rawActual = Native65CorpusRawTiff(outputPath, 0, false);
        var metadataExpected = C65GuiPartTiffMetadata(target.SourcePath, 0, 3, false) with { Width = wrapper.Crop.Width, Height = wrapper.Crop.Height };
        Check(rawExpected == rawActual && metadataExpected == C65GuiPartTiffMetadata(outputPath, 0, 1, false),
            "C65GuiFragmentVerify:FullNativeCpuCropRgba8AndStoredSampleGeometryDensityExact");
        var outputContext = new DocumentNodeContext(target.DocumentId);
        if (target.RequireWorkRoot)
        {
            var work = await new DocumentWorkService(new SqlDocumentWorkStore(database), NullLogger<DocumentWorkService>.Instance).ReadAsync(target.DocumentId, 4, token);
            Check(work?.Placements.Any(row => row.Folder.EmployeeId == 4 && row.Folder.FolderId is null) == true, "C65GuiFragmentVerify:RequiredActorWorkRoot");
        }
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(bound, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        using var display = catalog.RetainDisplayImage(outputContext, outputImage!);
        await catalog.PrepareThumbnailsAsync(outputContext, outputImage!, token);
        int admittedSql = telemetry.CommandCount;
        var expected = await C65GuiFragmentRenderExpectedAsync(target.SourcePath, wrapper.Crop, token);
        int boundPixels = Math.Max(wrapper.Crop.Width, wrapper.Crop.Height);
        var actual = await catalog.RenderAsync(outputContext, outputImage!, 0, boundPixels, boundPixels, 0, token);
        Check(expected.Width == actual.Width && expected.Height == actual.Height && !expected.HasMissingRasterBlocks && !actual.HasMissingRasterBlocks &&
            expected.Pixels.SequenceEqual(actual.Pixels), "C65GuiFragmentVerify:FreshOrdinaryFrameExactOriginalRoiPixelsGeometryNoMissingBlocks");
        Check(admittedSql == telemetry.CommandCount && telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0,
            "C65GuiFragmentVerify:PageSql0AfterAdmissionNoRpcAndActive0");
        Check(Native65Runtime.Hash(sourceCanonical!) == target.SourceSha256 && Native65Runtime.Hash(target.SourcePath) == target.SourceSha256 &&
            Native65Runtime.Hash(outputPath) == entry.Artifact.Sha256 && Native65Runtime.Hash(wrapper.CropReceiptPath) == wrapper.CropReceiptSha256 &&
            Native65Runtime.Hash(wrapper.TargetManifestPath) == wrapper.TargetManifestSha256 &&
            (!Directory.Exists(Path.Combine(root, "pending-metadata-notices")) || !Directory.EnumerateFiles(Path.Combine(root, "pending-metadata-notices"), "*.json").Any()),
            "C65GuiFragmentVerify:OriginalSourceAndQaGoldenUnchangedCanonicalRetainedNoMismatchNotice");
        var receipt = new { Case = "C65GuiFragmentVerify", EntryRoute = "SaveFragment", ProcessId = Environment.ProcessId, target.WriterProcessId,
            target.OperationId, target.DocumentId, target.ImageId, wrapper.SourceDocumentId, wrapper.SourceImageId, wrapper.SourcePageNumber, wrapper.Crop,
            Pages = outputImage!.Pages, outputImage.Bytes, CanonicalSha256 = entry.Artifact.Sha256, actual.Width, actual.Height,
            NativeRgba8Sha256 = rawActual.Sha256, FramePixelSha256 = Convert.ToHexString(SHA256.HashData(actual.Pixels)), actual.HasMissingRasterBlocks,
            WriterProductCommit = writerProduct, WriterWpfSha256 = writerWpf, WriterSourceImagingSha256 = oldImaging,
            VerifierImagingSha256 = vp.GetProperty("ImagingSha256").GetString(), ImagingCodeUnchangedPerRootPin = true,
            NativeArchiveRpc = false, SaveCalled = false, DiscoverCalled = false, RecoveryCalled = false, RealSql = true, FreshRam = true,
            ActualGuiInputPerformedByVerifier = false, WriterGuiAndOriginalDraftEvidence = "SeparateRootCuaAndReadonlyHookReceipts" };
        outputs.Add(receipt);
        File.WriteAllText(Path.Combine(root, "c65-gui-fragment-fresh-verification.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "c65-gui-fragment-readonly-sql.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
    }

    private static (int Width, int Height, string Sha256) C65GuiFragmentRawCrop(string source, C65GuiFragmentCrop crop)
    {
        using var file = Tiff.Open(source, "r") ?? throw new InvalidDataException("Independent source TIFF unavailable.");
        if (file.NumberOfDirectories() != 3 || !file.SetDirectory(0) || file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt() != 1200 ||
            file.GetField(TiffTag.IMAGELENGTH)[0].ToInt() != 1600 || file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() != 1)
            throw new InvalidDataException("Exact C105 native page1 geometry required.");
        var samples = new int[1200 * 1600];
        if (!file.ReadRGBAImageOriented(1200, 1600, samples, Orientation.TOPLEFT)) throw new InvalidDataException("Independent full native source decode failed.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int row = 0; row < crop.Height; row++) hash.AppendData(MemoryMarshal.AsBytes(samples.AsSpan((crop.Y + row) * 1200 + crop.X, crop.Width)));
        return (crop.Width, crop.Height, Convert.ToHexString(hash.GetHashAndReset()));
    }
    private static async Task<PageFrame> C65GuiFragmentRenderExpectedAsync(string source, C65GuiFragmentCrop crop, CancellationToken token)
    {
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(type, Instance, null, [worker, NullLogger.Instance], null)!;
        try
        {
            int boundPixels = Math.Max(crop.Width, crop.Height);
            var request = new DocView.Imaging.Contracts.PageRequest(source, 0, boundPixels, boundPixels, 0, 174466, "TIF", 3,
                new(crop.X, crop.Y, crop.Width, crop.Height));
            return await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport, [request, token])!;
        }
        finally { await (ValueTask)type.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
    }
}

