using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record Native65NewPdfVerifyManifest
{
    public int SchemaVersion { get; init; }
    public Native65NewPdfManifest Creation { get; init; } = new();
    public int WriterProcessId { get; init; }
    public Guid OperationId { get; init; }
    public int DocumentId { get; init; }
    public int ImageId { get; init; }
    public long Bytes { get; init; }
    public string CanonicalSha256 { get; init; } = "";
    public bool OrdinaryReplacement { get; init; }
    internal static Native65NewPdfVerifyManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded exact readonly receipt manifest required.");
        var value = JsonSerializer.Deserialize<Native65NewPdfVerifyManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing readonly receipt manifest.");
        value.Creation.Validate();
        if (value.OrdinaryReplacement && value.Creation.InputKind == "Rgb8Png") throw new InvalidDataException("Replacement verification is limited to the authored PDF or multipage TIFF.");
        if (value.SchemaVersion != 1 || value.WriterProcessId <= 0 || value.WriterProcessId == Environment.ProcessId || value.OperationId == Guid.Empty ||
            value.DocumentId <= 0 || value.ImageId <= 0 || value.Bytes <= 0 || value.CanonicalSha256 is not { Length: 64 } ||
            value.CanonicalSha256.Any(character => !char.IsAsciiHexDigit(character))) throw new InvalidDataException("Exact saved identity/digest and different process required.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativeNewPdfVerifyAsync(string manifestPath)
    {
        var manifest = Native65NewPdfVerifyManifest.Read(manifestPath);
        string label = manifest.Creation.IsPdf ? "Save65NativeNewPdfVerify" : "Save65NativeNewRasterVerify";
        int pageTwoQuarterTurns = manifest.OrdinaryReplacement ? 2 : 1;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, boundWorker);
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenCreationReadOnlyPortAsync(manifest.Creation, telemetry, token);
        await Native65RasterFixture.RequireScannerConfigurationAsync(manifest.Creation, database, token);
        var guard = await Native65NewPdfGuard.ReadAsync(database, manifest.Creation, false, token);
        Check(guard.DocumentId == manifest.DocumentId, $"{label}:FreshExactMarkerAndDocumentIdentity");
        var context = new DocumentNodeContext(manifest.DocumentId);
        var properties = await new SqlDocumentPropertyStore(database).ReadAsync(context, manifest.DocumentId, token);
        var type = await new SqlDocumentCreationTypeReader(database).ReadAsync(4, 2, token) ?? throw new InvalidDataException("Missing actual type.");
        Check(properties is { ActorId: 4, AllowedFields: DocumentPropertyFields.All } && properties.Signatures.IsEmpty &&
            properties.Values.TypeId == 2 && properties.Values.Date == manifest.Creation.DocumentDate &&
            properties.Values.Name == (type.HasCustomName ? manifest.Creation.Name.Trim() : "") && string.IsNullOrEmpty(properties.Values.Number) &&
            properties.Values.Description == manifest.Creation.Marker && properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).Order().SequenceEqual([1, 2]),
            $"{label}:FreshActualRequiredPropertiesPersonsAndRights");
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var content = await reader.ReadAsync(context, manifest.DocumentId, token) ?? throw new InvalidDataException("Missing saved content.");
        var image = content.Images.Single();
        Check(content.MainImageId == manifest.ImageId && image.ImageId == manifest.ImageId && image.PrintedFormId is null && image.Pages == manifest.Creation.PageCount && image.Format == (manifest.Creation.IsPdf ? "PDF" : "TIF") && image.Bytes == manifest.Bytes,
            $"{label}:FreshSingleOrdinaryMainExactPageMetadata");
        var entry = await new ProcessDocumentSaveJournal(boundWorker, NullLogger<ProcessDocumentSaveJournal>.Instance).ReadAsync(manifest.OperationId, token)
            ?? throw new InvalidDataException("Exact original journal is unavailable; never resubmit creation.");
        DocumentSaveJournalRules.Validate(entry);
        Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive &&
            entry.Mode == (manifest.OrdinaryReplacement ? DocumentSaveMode.ReplaceImage : DocumentSaveMode.NewDocument) &&
            (!manifest.OrdinaryReplacement || entry.TargetDocumentId == manifest.DocumentId && entry.TargetImageId == manifest.ImageId && entry.ReplacementMain?.ImageId == manifest.ImageId) &&
            entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Identities == new DocumentSaveIdentities(manifest.DocumentId, manifest.ImageId) &&
            entry.Artifact is not null && entry.Artifact.Pages == manifest.Creation.PageCount && entry.Artifact.Format == manifest.Creation.OutputFormat && entry.Artifact.Bytes == manifest.Bytes &&
            entry.Artifact.Sha256.Equals(manifest.CanonicalSha256, StringComparison.OrdinalIgnoreCase) && entry.Completed == entry.Required,
            $"{label}:TrustedCompletedNativeReceiptWithoutReplay");
        var copies = await ((IArchiveLocationProvider)reader).ReadAsync(context, manifest.DocumentId, manifest.ImageId, token);
        string canonical = ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, manifest.ImageId, image.Format);
        Check(copies?.Count(copy => copy.ArchiveId == 1 && Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root)).Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase)) == 1 &&
            new FileInfo(canonical).Length == manifest.Bytes && Hash(canonical).Equals(manifest.CanonicalSha256, StringComparison.OrdinalIgnoreCase),
            $"{label}:FreshActualMembershipAndPhysicalDigest");
        if (manifest.Creation.IsPdf)
        using (var source = UglyToad.PdfPig.PdfDocument.Open(manifest.Creation.InputPath))
        using (var saved = UglyToad.PdfPig.PdfDocument.Open(canonical))
            for (int index = 1; index <= 3; index++)
                Check(saved.GetPage(index).Text == source.GetPage(index).Text &&
                    Math.Abs(saved.GetPage(index).Width - (index == 2 && pageTwoQuarterTurns % 2 == 1 ? source.GetPage(index).Height : source.GetPage(index).Width)) < .1 &&
                    Math.Abs(saved.GetPage(index).Height - (index == 2 && pageTwoQuarterTurns % 2 == 1 ? source.GetPage(index).Width : source.GetPage(index).Height)) < .1,
                    $"{label}:VectorTextPage{index}OrderAndPage2QuarterTurns{pageTwoQuarterTurns}");
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(boundWorker, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        using var display = catalog.RetainDisplayImage(context, image);
        await catalog.PrepareThumbnailsAsync(context, image, token);
        int sqlBeforePages = telemetry.CommandCount;
        for (int index = 0; index < manifest.Creation.PageCount; index++)
        {
            int bound = manifest.Creation.IsPdf ? 800 : 96;
            var expected = await Native65CreationExpectedAsync(manifest.Creation, index, index == manifest.Creation.RotatedPage ? pageTwoQuarterTurns : 0, token);
            var actual = await catalog.RenderAsync(context, image, index, bound, bound, 0, token);
            Check(actual.Width == expected.Width && actual.Height == expected.Height && actual.Pixels.SequenceEqual(expected.Pixels),
                $"{label}:FreshProcessNativePage{index + 1}ExactPixels");
        }
        Check(telemetry.CommandCount == sqlBeforePages, $"{label}:PageSql0AfterAdmission");
        var work = await new DocumentWorkService(new SqlDocumentWorkStore(database), NullLogger<DocumentWorkService>.Instance).ReadAsync(manifest.DocumentId, 4, token);
        Check(work?.Placements.Any(row => row.Folder.EmployeeId == 4 && row.Folder.FolderId is null) == true, $"{label}:ActualWorkRootMembership");
        Check(telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0 && Hash(manifest.Creation.InputPath).Equals(manifest.Creation.InputSha256, StringComparison.OrdinalIgnoreCase),
            $"{label}:NoSaveRpcSourceUnchangedAndActiveCount0");
        var receipt = new { Case = manifest.Creation.IsPdf ? "Save65NativeNewPdfVerify" : "Save65NativeNewRasterVerify", manifest.Creation.InputKind,
            SourceProvenance = manifest.Creation.InputKind == "Tiff" ? "PhysicalConfiguredScannerDirectory" : manifest.Creation.IsPdf ? "OwnedAuthoredPdf" : "OwnedExternalFixtureDirectory",
            HardwareScan = false, ActualTreeClick = false, ProcessId = Environment.ProcessId, manifest.WriterProcessId, manifest.OperationId,
            manifest.DocumentId, manifest.ImageId, manifest.Bytes, manifest.CanonicalSha256, manifest.OrdinaryReplacement, PageTwoQuarterTurns = pageTwoQuarterTurns,
            FreshProcess = true, SaveCalled = false, DiscoverCalled = false,
            NativeArchiveRpc = false, RealSql = true, DedicatedTestStand = true, ProductionDataAccess = false };
        File.WriteAllText(Path.Combine(root, "native-newpdf-fresh-verification.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "native-newpdf-readonly-sql-observations.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
        outputs.Add(receipt);
    }
}
