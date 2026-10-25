using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record C65GuiPartVerifyManifest
{
    public int SchemaVersion { get; init; }
    public string EntryRoute { get; init; } = "";
    public string FirstManifestPath { get; init; } = "";
    public string FirstManifestSha256 { get; init; } = "";
    public string SecondManifestPath { get; init; } = "";
    public string SecondManifestSha256 { get; init; } = "";
    internal static C65GuiPartVerifyManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded GUI SavePart verification wrapper required.");
        var value = JsonSerializer.Deserialize<C65GuiPartVerifyManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing GUI SavePart wrapper.");
        static bool Bound(string path, string hash) => Path.IsPathFullyQualified(path) && new FileInfo(path).Length is > 0 and <= 32768 &&
            hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit) && Native65Runtime.Hash(path) == hash;
        if (value.SchemaVersion != 1 || value.EntryRoute != "SavePart" || !Bound(value.FirstManifestPath, value.FirstManifestSha256) ||
            !Bound(value.SecondManifestPath, value.SecondManifestSha256) || Path.GetFullPath(value.FirstManifestPath).Equals(Path.GetFullPath(value.SecondManifestPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Exactly two distinct hash-bound readonly manifests and explicit SavePart route required.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65GuiPartVerifyAsync(string path)
    {
        var wrapper = C65GuiPartVerifyManifest.Read(path);
        var first = C65GuiEntryVerifyManifest.Read(wrapper.FirstManifestPath);
        var second = C65GuiEntryVerifyManifest.Read(wrapper.SecondManifestPath);
        Check(first.OperationId != second.OperationId && first.DocumentId > 0 && first.DocumentId != 37321 && first.ImageId > 0 && first.ImageId != 442 &&
            second.DocumentId == 37321 && second.ImageId == 442 && first.WriterProcessId == second.WriterProcessId &&
            first.EntryRoute == "Scanner" && second.EntryRoute == "Scanner" && !first.IsPdf && !second.IsPdf &&
            first.SourcePath.Equals(second.SourcePath, StringComparison.OrdinalIgnoreCase) && first.FixtureManifestPath.Equals(second.FixtureManifestPath, StringComparison.OrdinalIgnoreCase) &&
            first.FixtureManifestSha256 == second.FixtureManifestSha256 && first.ExpectedDocumentCount == 162 && second.ExpectedDocumentCount == 162 &&
            first.ExpectedActorLabel == second.ExpectedActorLabel && first.ExpectedValues.TypeId == 2 && second.ExpectedValues.TypeId == 2 &&
            first.ExpectedValues.Name.StartsWith("DOCVIEW-TEST-v1-C65-SAVEPART-", StringComparison.Ordinal) &&
            second.ExpectedValues.Name == "DOCVIEW-TEST-v1-C65-SCANNER-a451f74b90b34470a25e734dcadae609",
            "C65GuiPartVerify:ExactTwoOperationsOwnSource442AndSeparateNewDocumentWithPinnedScannerProvenance");
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Native GUI SavePart verifier required.");
        string bound = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, bound);
        using var fixture = JsonDocument.Parse(File.ReadAllText(first.FixtureManifestPath));
        Check(Native65Runtime.Hash(Path.Combine(Path.GetDirectoryName(bound)!, "DocView.Imaging.dll")) == fixture.RootElement.GetProperty("WorkerImagingSha").GetString(),
            "C65GuiPartVerify:ExactNative35WorkerBinding");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = limit.Token;
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenGuiEntryReadOnlyAsync(first, telemetry, token);
        await Native65Runtime.OpenGuiEntryReadOnlyAsync(second, telemetry, token);
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var properties = new SqlDocumentPropertyStore(database);
        var journal = new ProcessDocumentSaveJournal(bound, NullLogger<ProcessDocumentSaveJournal>.Instance);
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(bound, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        var receipts = new List<object>();
        string? firstCanonical = null, firstSha = null;
        foreach (bool isFirst in new[] { true, false })
        {
            var manifest = isFirst ? first : second;
            int expectedPages = isFirst ? 1 : 2;
            var context = new DocumentNodeContext(manifest.DocumentId);
            var before = await properties.ReadAsync(context, manifest.DocumentId, token);
            var content = await reader.ReadAsync(context, manifest.DocumentId, token) ?? throw new InvalidDataException("Exact GUI SavePart content unavailable.");
            var after = await properties.ReadAsync(context, manifest.DocumentId, token);
            Check(before is not null && after is not null && before.HasSameRevision(after) && after.ActorId == 4 && after.AllowedFields == DocumentPropertyFields.All &&
                after.Signatures.IsEmpty && after.Values == manifest.ExpectedValues && after.Persons.All(person => !person.SignatureProtected) &&
                after.Persons.Select(person => new C65GuiPerson(person.PersonId, person.Position)).OrderBy(person => person.PersonId).ThenBy(person => person.Position)
                    .SequenceEqual(manifest.ExpectedPersons.OrderBy(person => person.PersonId).ThenBy(person => person.Position)),
                "C65GuiPartVerify:FreshExactRequisitesPersonsAndStablePermissions:" + (isFirst ? "First" : "Remainder"));
            Check(content.Images.Count == 1 && content.MainImageId == manifest.ImageId && content.Images.Single().ImageId == manifest.ImageId,
                "C65GuiPartVerify:ExactSingleImageAndMainIdentity:" + (isFirst ? "First" : "Remainder"));
            var image = content.Images.Single();
            var entry = await journal.ReadAsync(manifest.OperationId, token) ?? throw new InvalidDataException("Exact GUI SavePart operation unavailable.");
            DocumentSaveJournalRules.Validate(entry);
            Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive && entry.ActorId == 4 && entry.ArchiveId == 1 &&
                entry.Mode == (isFirst ? DocumentSaveMode.NewDocument : DocumentSaveMode.ReplaceImage) && entry.Required == entry.Completed && !entry.CleanupPending &&
                entry.Identities == new DocumentSaveIdentities(manifest.DocumentId, manifest.ImageId) && entry.Artifact is not null && entry.Artifact.Pages == expectedPages &&
                entry.Artifact.Format == EditingOutputFormat.Tiff,
                "C65GuiPartVerify:TrustedCompletedNativeJournalAllRequiredAndExactMode:" + (isFirst ? "First" : "Remainder"));
            await Native65RequireOwnedLocationsAsync(reader, context, [image], token);
            string canonical = Native65OwnedCanonicalPath(image);
            Check(image.PrintedFormId is null && image.Format == "TIF" && image.Pages == expectedPages && image.Bytes == entry.Artifact!.Bytes &&
                new FileInfo(canonical).Length == image.Bytes && Native65Runtime.Hash(canonical) == entry.Artifact.Sha256,
                "C65GuiPartVerify:CanonicalArchiveMembershipBytesPagesAndJournalSha:" + (isFirst ? "First" : "Remainder"));
            if (isFirst) { firstCanonical = canonical; firstSha = entry.Artifact!.Sha256; }
            if (manifest.RequireWorkRoot)
            {
                var work = await new DocumentWorkService(new SqlDocumentWorkStore(database), NullLogger<DocumentWorkService>.Instance).ReadAsync(image.DocumentId, 4, token);
                Check(work?.Placements.Any(row => row.Folder.EmployeeId == 4 && row.Folder.FolderId is null) == true,
                    "C65GuiPartVerify:ExplicitActorWorkRoot:" + (isFirst ? "First" : "Remainder"));
            }
            int[] sourcePages = isFirst ? [1] : [0, 2];
            bool rotate = isFirst;
            var frameFacts = new List<object>();
            for (int page = 0; page < expectedPages; page++)
            {
                var expectedPhysical = Native65CorpusRawTiff(manifest.SourcePath, sourcePages[page], rotate);
                var actualPhysical = Native65CorpusRawTiff(canonical, page, false);
                Check(expectedPhysical == actualPhysical && C65GuiPartTiffMetadata(manifest.SourcePath, sourcePages[page], 3, rotate) ==
                    C65GuiPartTiffMetadata(canonical, page, expectedPages, false),
                    "C65GuiPartVerify:FullNativeRgba8AndStoredSampleGeometryDensity:" + (isFirst ? "First" : "Remainder") + (page + 1));
                frameFacts.Add(new { Page = page + 1, OriginalPage = sourcePages[page] + 1, QuarterTurns = rotate ? 1 : 0,
                    actualPhysical.Width, actualPhysical.Height, NativeRgba8Sha256 = actualPhysical.Sha256 });
            }
            using var display = catalog.RetainDisplayImage(context, image);
            await catalog.PrepareThumbnailsAsync(context, image, token);
            int admittedSql = telemetry.CommandCount;
            for (int page = 0; page < expectedPages; page++)
            {
                var expectedPhysical = Native65CorpusRawTiff(manifest.SourcePath, sourcePages[page], rotate);
                int boundPixels = Math.Max(expectedPhysical.Width, expectedPhysical.Height);
                var expected = await Native65CorpusDirectAsync(manifest.SourcePath, sourcePages[page], 3, boundPixels, rotate ? 1 : 0, token);
                var actual = await catalog.RenderAsync(context, image, page, boundPixels, boundPixels, 0, token);
                Check(!expected.HasMissingRasterBlocks && !actual.HasMissingRasterBlocks && expected.Width == actual.Width && expected.Height == actual.Height &&
                    expected.Pixels.SequenceEqual(actual.Pixels), "C65GuiPartVerify:FreshOrdinaryPixelsAndGeometryNoMissingBlocks:" + (isFirst ? "First" : "Remainder") + (page + 1));
            }
            Check(admittedSql == telemetry.CommandCount, "C65GuiPartVerify:PageSql0BeforeAnotherImageAdmission:" + (isFirst ? "First" : "Remainder"));
            receipts.Add(new { Lane = isFirst ? "FirstSelected" : "OriginalRemainder", manifest.OperationId, manifest.DocumentId, manifest.ImageId,
                Pages = image.Pages, image.Bytes, CanonicalSha256 = entry.Artifact!.Sha256, Frames = frameFacts });
        }
        Check(firstCanonical is not null && firstSha is not null && Native65Runtime.Hash(firstCanonical) == firstSha &&
            Native65Runtime.Hash(first.SourcePath) == first.SourceSha256 && Native65Runtime.Hash(first.FixtureManifestPath) == first.FixtureManifestSha256 &&
            Native65Runtime.Hash(wrapper.FirstManifestPath) == wrapper.FirstManifestSha256 && Native65Runtime.Hash(wrapper.SecondManifestPath) == wrapper.SecondManifestSha256 &&
            telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0 &&
            (!Directory.Exists(Path.Combine(root, "pending-metadata-notices")) || !Directory.EnumerateFiles(Path.Combine(root, "pending-metadata-notices"), "*.json").Any()),
            "C65GuiPartVerify:FirstCompletedBytesRetainedAfterSecondOriginalSourceUnchangedNoRpcAndActive0");
        var receipt = new { Case = "C65GuiPartVerify", EntryRoute = "SavePart", ProcessId = Environment.ProcessId, first.WriterProcessId,
            FirstOperationId = first.OperationId, FirstDocumentId = first.DocumentId, FirstImageId = first.ImageId,
            SecondOperationId = second.OperationId, SourceDocumentId = second.DocumentId, SourceImageId = second.ImageId,
            OriginalSurvivingPages = new[] { 1, 3 }, SelectedPage = 2, SelectedQuarterTurns = 1, Results = receipts,
            NativeArchiveRpc = false, SaveCalled = false, DiscoverCalled = false, RecoveryCalled = false, RealSql = true, FreshRam = true,
            ActualGuiInputPerformedByVerifier = false, WriterGuiRouteAndLiveOwnerEvidence = "SeparateRootCuaAndReadonlyHookReceipts",
            HistoricalScannerThreePageReceipt = "SupersededForCurrentImage442AfterExplicitReplacement;PreservedAsHistoricalEvidence" };
        outputs.Add(receipt);
        File.WriteAllText(Path.Combine(root, "c65-gui-savepart-fresh-verification.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "c65-gui-savepart-readonly-sql.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
    }

    private sealed record C65GuiPartPageMetadata(int Width, int Height, int Bits, int Samples, int Photometric, int Planar, int SampleFormat,
        int Orientation, double? XResolution, double? YResolution, int Unit);
    private static C65GuiPartPageMetadata C65GuiPartTiffMetadata(string path, int page, int pages, bool clockwise)
    {
        using var tiff = Tiff.Open(path, "r") ?? throw new InvalidDataException("SavePart independent TIFF metadata unavailable.");
        if (tiff.NumberOfDirectories() != pages || !tiff.SetDirectory((short)page)) throw new InvalidDataException("SavePart exact TIFF directory count differs.");
        int Field(TiffTag tag) => tiff.GetFieldDefaulted(tag)[0].ToInt();
        double? Density(TiffTag tag) => tiff.GetField(tag) is { } values ? values[0].ToDouble() : null;
        int orientation = Field(TiffTag.ORIENTATION);
        if (orientation != 1) throw new InvalidDataException("This exact C105 QA source/output must have physical top-left samples.");
        return new(clockwise ? Field(TiffTag.IMAGELENGTH) : Field(TiffTag.IMAGEWIDTH), clockwise ? Field(TiffTag.IMAGEWIDTH) : Field(TiffTag.IMAGELENGTH),
            Field(TiffTag.BITSPERSAMPLE), Field(TiffTag.SAMPLESPERPIXEL), Field(TiffTag.PHOTOMETRIC), Field(TiffTag.PLANARCONFIG), Field(TiffTag.SAMPLEFORMAT), orientation,
            clockwise ? Density(TiffTag.YRESOLUTION) : Density(TiffTag.XRESOLUTION), clockwise ? Density(TiffTag.XRESOLUTION) : Density(TiffTag.YRESOLUTION), Field(TiffTag.RESOLUTIONUNIT));
    }
}
