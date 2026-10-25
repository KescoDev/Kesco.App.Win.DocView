using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record C65GuiPerson(int PersonId, byte Position);
internal sealed record C65GuiEntryVerifyManifest
{
    public int SchemaVersion { get; init; }
    public string FixtureManifestPath { get; init; } = "";
    public string FixtureManifestSha256 { get; init; } = "";
    public string SourcePath { get; init; } = "";
    public Guid OperationId { get; init; }
    public int DocumentId { get; init; }
    public int ImageId { get; init; }
    public int WriterProcessId { get; init; }
    public int ExpectedDocumentCount { get; init; }
    public string ExpectedActorLabel { get; init; } = "";
    public DocumentPropertyValues ExpectedValues { get; init; } = new(0, "", "", null, false, "");
    public C65GuiPerson[] ExpectedPersons { get; init; } = [];
    public bool RequireWorkRoot { get; init; }
    public string EntryRoute { get; init; } = "";
    [JsonIgnore] internal bool IsPdf => SourcePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] internal string SourceSha256 => IsPdf ? "F5F8C352C9099FF6E08D53E4BCF870271C054298B2FC02DDA8135069A536490B" :
        "C105406A8D38A50A998EC4630F7F71D8D12C34E4089171740032F509118D024C";

    internal static C65GuiEntryVerifyManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 32768) throw new InvalidDataException("Bounded explicit GUI verification manifest required.");
        var value = JsonSerializer.Deserialize<C65GuiEntryVerifyManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing GUI verification manifest.");
        static bool Digest(string hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);
        if (value.SchemaVersion != 1 || value.OperationId == Guid.Empty || value.DocumentId <= 0 || value.ImageId <= 0 ||
            value.WriterProcessId <= 0 || value.WriterProcessId == Environment.ProcessId || value.ExpectedDocumentCount <= 0 ||
            string.IsNullOrWhiteSpace(value.ExpectedActorLabel) || value.ExpectedActorLabel.Length > 256 ||
            value.EntryRoute is not ("Scanner" or "ExternalFolder" or "DiskPdf") ||
            !Path.IsPathFullyQualified(value.FixtureManifestPath) || new FileInfo(value.FixtureManifestPath).Length is <= 0 or > 16384 ||
            !Digest(value.FixtureManifestSha256) || Native65Runtime.Hash(value.FixtureManifestPath) != value.FixtureManifestSha256 ||
            !Path.IsPathFullyQualified(value.SourcePath) || !File.Exists(value.SourcePath) || Native65Runtime.Hash(value.SourcePath) != value.SourceSha256 ||
            value.ExpectedValues is null || value.ExpectedValues.TypeId <= 0 || value.ExpectedValues.Name.Length > 500 || value.ExpectedValues.Description.Length > 4000 ||
            !(value.ExpectedValues.Name.StartsWith("DOCVIEW-TEST-v1-C65", StringComparison.Ordinal) || value.ExpectedValues.Description.StartsWith("DOCVIEW-TEST-v1-C65", StringComparison.Ordinal)) ||
            value.ExpectedPersons is null || value.ExpectedPersons.Length is < 1 or > 16 || value.ExpectedPersons.Any(person => person.PersonId <= 0) ||
            value.ExpectedPersons.Distinct().Count() != value.ExpectedPersons.Length)
            throw new InvalidDataException("GUI verification must pin actual operation/IDs, separate writer process and exact C65 requisites/persons.");
        using var fixture = JsonDocument.Parse(File.ReadAllText(value.FixtureManifestPath));
        var f = fixture.RootElement;
        string nonce = f.GetProperty("Nonce").GetString() ?? "";
        if (!Guid.TryParseExact(nonce, "N", out _) || f.GetProperty("ProductCommit").GetString() != "35dab9e4a660690ef2eafad7c3e62f6d12396d8f")
            throw new InvalidDataException("Exact C65 own QA product35 fixture required.");
        string qaRoot = Path.Combine(@"C:\Dev\StandRecovery-2026-10-25", "c65-01-gui-" + nonce);
        string scanner = Path.Combine(@"C:\docView_migration\TestScan", "DOCVIEW-TEST-v1-C65-" + nonce);
        string external = Path.Combine(qaRoot, "external");
        if (!Path.GetFullPath(value.FixtureManifestPath).Equals(Path.Combine(qaRoot, "manifest.json"), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(f.GetProperty("ScannerDirectory").GetString(), scanner, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(f.GetProperty("ExternalDirectory").GetString(), external, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only root-authored C65 QA directories are admitted.");
        string[] allowed = [Path.Combine(scanner, "DOCVIEW-TEST-v1-C65-SCANNER.tif"),
            Path.Combine(external, "DOCVIEW-TEST-v1-C65-EXTERNAL.tif"), Path.Combine(external, "DOCVIEW-TEST-v1-C65-DISK.pdf")];
        int index = value.EntryRoute == "Scanner" ? 0 : value.EntryRoute == "ExternalFolder" ? 1 : 2;
        var inputs = f.GetProperty("Inputs").EnumerateArray().ToArray();
        if (inputs.Length != 3 || !Path.GetFullPath(value.SourcePath).Equals(allowed[index], StringComparison.OrdinalIgnoreCase) ||
            !inputs.Any(input => string.Equals(input.GetProperty("Path").GetString(), allowed[index], StringComparison.OrdinalIgnoreCase) &&
                input.GetProperty("Sha256").GetString() == value.SourceSha256))
            throw new InvalidDataException("Source is not the exact approved QA copy for the claimed entry route.");
        foreach (string ownedPath in new[] { value.SourcePath, value.FixtureManifestPath })
            for (FileSystemInfo? item = new FileInfo(ownedPath); item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("QA source/manifest may not traverse a reparse point.");
        return value;
    }
}

internal sealed partial class Native65Runtime
{
    // Separate C65 read fence; no change to the older strict A65 manifest or any save/discovery composition.
    internal static async Task<SqlDatabaseExecutor> OpenGuiEntryReadOnlyAsync(C65GuiEntryVerifyManifest manifest, Native65Telemetry telemetry, CancellationToken token)
    {
        var database = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(
            NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true, management: telemetry);
        RequireLocalConfiguredSource(database);
        var rows = await database.QueryAsync<GuiEntryGuardRow>("Validation.C65.GuiEntryReadOnlyGuard", """
            SELECT CONVERT(nvarchar(128),@@SERVERNAME) ServerName, DB_NAME() DatabaseName,
                CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) Edition, CONVERT(int,SERVERPROPERTY('EngineEdition')) EngineEdition,
                (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorCount,
                (SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorId,
                (SELECT MIN(ФИО) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorLabel,
                (SELECT MIN(CONVERT(nvarchar(512),Примечания)) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorMarker,
                (SELECT COUNT(*) FROM Документы) DocumentCount,
                (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(4000),Описание) LIKE N'DOCVIEW-TEST-v1%' OR НазваниеДокумента LIKE N'DOCVIEW-TEST-v1%') MarkedDocumentCount,
                (SELECT COUNT(*) FROM Документы WHERE КодДокумента=@DocumentId) TargetCount,
                (SELECT COALESCE(НазваниеДокумента,N'') FROM Документы WHERE КодДокумента=@DocumentId) TargetName,
                (SELECT COALESCE(CONVERT(nvarchar(4000),Описание),N'') FROM Документы WHERE КодДокумента=@DocumentId) TargetDescription,
                (SELECT КодТипаДокумента FROM Документы WHERE КодДокумента=@DocumentId) TargetTypeId,
                (SELECT Сервер FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveServer,
                (SELECT ЛокальныйПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) LocalRoot,
                (SELECT СетевойПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) NetworkRoot;
            """, new { manifest.DocumentId }, token);
        var row = rows.Single();
        if (row.ServerName != Server || row.DatabaseName != Database || row.Edition != "Developer Edition (64-bit)" || row.EngineEdition != 3 ||
            row.ActorCount != 1 || row.ActorId != 4 || row.ActorLabel != manifest.ExpectedActorLabel || row.ActorMarker != "DOCVIEW-TEST-v1" ||
            row.DocumentCount != manifest.ExpectedDocumentCount || row.MarkedDocumentCount != row.DocumentCount || row.TargetCount != 1 ||
            row.TargetName != manifest.ExpectedValues.Name || row.TargetDescription != manifest.ExpectedValues.Description || row.TargetTypeId != manifest.ExpectedValues.TypeId ||
            row.ArchiveServer != Server || !SameRoot(row.LocalRoot) || !SameRoot(row.NetworkRoot))
            throw new InvalidDataException("Readonly C65 target/actor/all-marked-documents/archive guard failed before content access.");
        Program.RecordNative65TargetVerified(); return database;
    }
    private sealed class GuiEntryGuardRow
    {
        public string ServerName { get; set; } = "";
        public string DatabaseName { get; set; } = "";
        public string Edition { get; set; } = "";
        public int EngineEdition { get; set; }
        public int ActorCount { get; set; }
        public int ActorId { get; set; }
        public string ActorLabel { get; set; } = "";
        public string ActorMarker { get; set; } = "";
        public int DocumentCount { get; set; }
        public int MarkedDocumentCount { get; set; }
        public int TargetCount { get; set; }
        public string? TargetName { get; set; }
        public string? TargetDescription { get; set; }
        public int? TargetTypeId { get; set; }
        public string? ArchiveServer { get; set; }
        public string? LocalRoot { get; set; }
        public string? NetworkRoot { get; set; }
    }
}

internal static partial class Program
{
    private static async Task RunSave65GuiEntryVerifyAsync(string path)
    {
        var manifest = C65GuiEntryVerifyManifest.Read(path);
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Native GUI-entry verification build required.");
        string bound = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, bound);
        using var fixture = JsonDocument.Parse(File.ReadAllText(manifest.FixtureManifestPath));
        Check(Native65Runtime.Hash(Path.Combine(Path.GetDirectoryName(bound)!, "DocView.Imaging.dll")) == fixture.RootElement.GetProperty("WorkerImagingSha").GetString(),
            "C65GuiEntryVerify:ExactNative35WorkerImagingBinding");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = limit.Token;
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenGuiEntryReadOnlyAsync(manifest, telemetry, token);
        var context = new DocumentNodeContext(manifest.DocumentId);
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var store = new SqlDocumentPropertyStore(database);
        var before = await store.ReadAsync(context, manifest.DocumentId, token);
        var document = await reader.ReadAsync(context, manifest.DocumentId, token) ?? throw new InvalidDataException("GUI-created document content unavailable.");
        var after = await store.ReadAsync(context, manifest.DocumentId, token);
        Check(before is not null && after is not null && before.HasSameRevision(after) && after.ActorId == 4 && after.AllowedFields == DocumentPropertyFields.All &&
            after.Signatures.IsEmpty && after.Values == manifest.ExpectedValues && after.Persons.All(person => !person.SignatureProtected) &&
            after.Persons.Select(person => new C65GuiPerson(person.PersonId, person.Position)).OrderBy(person => person.PersonId).ThenBy(person => person.Position)
                .SequenceEqual(manifest.ExpectedPersons.OrderBy(person => person.PersonId).ThenBy(person => person.Position)),
            "C65GuiEntryVerify:FreshExactRequisitesPersonsPermissionsAndStableMetadata");
        Check(document.Images.Count == 1 && document.MainImageId == manifest.ImageId && document.Images.Single().ImageId == manifest.ImageId,
            "C65GuiEntryVerify:ExactNewDocumentSingleImageAndMainIdentity");
        var image = document.Images.Single();
        var journal = new ProcessDocumentSaveJournal(bound, NullLogger<ProcessDocumentSaveJournal>.Instance);
        var entry = await journal.ReadAsync(manifest.OperationId, token) ?? throw new InvalidDataException("Exact GUI operation receipt unavailable.");
        DocumentSaveJournalRules.Validate(entry);
        Check(entry.OperationId == manifest.OperationId && entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive &&
            entry.Mode == DocumentSaveMode.NewDocument && entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Required == entry.Completed && !entry.CleanupPending &&
            entry.Identities == new DocumentSaveIdentities(manifest.DocumentId, manifest.ImageId) && entry.Artifact is not null && entry.Artifact.Pages == 3 &&
            entry.Artifact.Format == (manifest.IsPdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff),
            "C65GuiEntryVerify:TrustedCompletedNativeJournalAndAllRequiredActionsNoRecovery");
        await Native65RequireOwnedLocationsAsync(reader, context, [image], token);
        string canonical = Native65OwnedCanonicalPath(image);
        Check(image.PrintedFormId is null && image.Format == (manifest.IsPdf ? "PDF" : "TIF") && image.Pages == 3 && image.Bytes == entry.Artifact!.Bytes &&
            new FileInfo(canonical).Length == image.Bytes && Native65Runtime.Hash(canonical) == entry.Artifact.Sha256,
            "C65GuiEntryVerify:ExactArchive1CanonicalMembershipMetadataBytesAndJournalSha");
        if (manifest.RequireWorkRoot)
        {
            var work = await new DocumentWorkService(new SqlDocumentWorkStore(database), NullLogger<DocumentWorkService>.Instance).ReadAsync(image.DocumentId, 4, token);
            Check(work?.Placements.Any(row => row.Folder.EmployeeId == 4 && row.Folder.FolderId is null) == true,
                "C65GuiEntryVerify:ExplicitlyRequiredActorWorkRootPlacement");
        }
        if (manifest.IsPdf)
            Check(Native65PdfTextHashes(manifest.SourcePath).SequenceEqual(Native65PdfTextHashes(canonical)), "C65GuiEntryVerify:AllThreePhysicalPdfTextPagesAndOrderMatchSource");
        else
            for (int index = 0; index < 3; index++)
            {
                var original = Native65CorpusRawTiff(manifest.SourcePath, index, false);
                var saved = Native65CorpusRawTiff(canonical, index, false);
                Check(original == saved && C65TiffMetadata(manifest.SourcePath, index) == C65TiffMetadata(canonical, index),
                    "C65GuiEntryVerify:FullNativeRgba8PixelsAndStoredTiffGeometryDensitySampleMetadataPage" + (index + 1));
            }
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(bound, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        using var display = catalog.RetainDisplayImage(context, image);
        await catalog.PrepareThumbnailsAsync(context, image, token);
        int sqlAfterAdmission = telemetry.CommandCount;
        var frames = new List<object>();
        for (int index = 0; index < 3; index++)
        {
            var physical = manifest.IsPdf ? (Width: 800, Height: 800, Sha256: "") : Native65CorpusRawTiff(manifest.SourcePath, index, false);
            int max = manifest.IsPdf ? 800 : Math.Max(physical.Width, physical.Height);
            var expected = await Native65CorpusDirectAsync(manifest.SourcePath, index, 3, max, 0, token);
            var actual = await catalog.RenderAsync(context, image, index, max, max, 0, token);
            Check(!expected.HasMissingRasterBlocks && !actual.HasMissingRasterBlocks && expected.Width == actual.Width && expected.Height == actual.Height &&
                expected.Pixels.SequenceEqual(actual.Pixels), "C65GuiEntryVerify:FreshOrdinaryPageExactNativePixelsGeometryNoMissingBlocks" + (index + 1));
            frames.Add(new { Page = index + 1, actual.Width, actual.Height, PixelSha256 = Convert.ToHexString(SHA256.HashData(actual.Pixels)), actual.HasMissingRasterBlocks });
        }
        Check(telemetry.CommandCount == sqlAfterAdmission && telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0,
            "C65GuiEntryVerify:AllPagesSql0AfterAdmissionNoNativeRpcAndActive0");
        Check(Native65Runtime.Hash(canonical) == entry.Artifact!.Sha256 && Native65Runtime.Hash(manifest.SourcePath) == manifest.SourceSha256 &&
            Native65Runtime.Hash(manifest.FixtureManifestPath) == manifest.FixtureManifestSha256 &&
            (!Directory.Exists(Path.Combine(root, "pending-metadata-notices")) || !Directory.EnumerateFiles(Path.Combine(root, "pending-metadata-notices"), "*.json").Any()),
            "C65GuiEntryVerify:OriginalQaCanonicalAndManifestUnchangedNoMismatchNotice");
        var receipt = new { Case = "C65GuiEntryVerify", ProcessId = Environment.ProcessId, manifest.WriterProcessId, manifest.EntryRoute,
            manifest.OperationId, manifest.DocumentId, manifest.ImageId, CanonicalSha256 = entry.Artifact.Sha256, image.Pages, image.Bytes,
            SourceSha256 = manifest.SourceSha256, Frames = frames, AllRequiredActionsCompleted = true,
            RealSql = true, DedicatedStand = true, NativeArchiveRpc = false, SaveCalled = false, DiscoverCalled = false, RecoveryCalled = false,
            ActualGuiInputPerformedByVerifier = false, WriterGuiRouteEvidence = "SeparateRootCuaReceipt", TiffPhysicalOracle = "NormalizedRgba8AndExplicitStoredMetadata;NoNewCodecClaim" };
        outputs.Add(receipt);
        File.WriteAllText(Path.Combine(root, "c65-gui-entry-fresh-verification.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "c65-gui-entry-readonly-sql.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
    }

    private sealed record C65TiffPageMetadata(int Width, int Height, int Bits, int Samples, int Photometric, int Planar, int SampleFormat,
        int Orientation, double? XResolution, double? YResolution, int Unit);
    private static C65TiffPageMetadata C65TiffMetadata(string path, int page)
    {
        using var tiff = Tiff.Open(path, "r") ?? throw new InvalidDataException("TIFF independent metadata unavailable.");
        if (tiff.NumberOfDirectories() != 3 || !tiff.SetDirectory((short)page)) throw new InvalidDataException("Expected exactly three TIFF pages.");
        int Field(TiffTag tag) => tiff.GetFieldDefaulted(tag)[0].ToInt();
        double? Density(TiffTag tag) => tiff.GetField(tag) is { } values ? values[0].ToDouble() : null;
        return new(Field(TiffTag.IMAGEWIDTH), Field(TiffTag.IMAGELENGTH), Field(TiffTag.BITSPERSAMPLE), Field(TiffTag.SAMPLESPERPIXEL),
            Field(TiffTag.PHOTOMETRIC), Field(TiffTag.PLANARCONFIG), Field(TiffTag.SAMPLEFORMAT), Field(TiffTag.ORIENTATION),
            Density(TiffTag.XRESOLUTION), Density(TiffTag.YRESOLUTION), Field(TiffTag.RESOLUTIONUNIT));
    }
}
