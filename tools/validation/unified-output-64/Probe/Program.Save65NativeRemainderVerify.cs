using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record Native65RemainderVerifyManifest
{
    public int SchemaVersion { get; init; }
    public Native65Manifest Target { get; init; } = new();
    public Guid FirstOperationId { get; init; }
    public int FirstSavedImageId { get; init; }
    public int SourceImageId { get; init; }
    public string OriginalManifestPath { get; init; } = "";
    public string OriginalManifestSha256 { get; init; } = "";
    public string WriterReceiptPath { get; init; } = "";
    public string WriterReceiptSha256 { get; init; } = "";
    public string WriterSupervisorPath { get; init; } = "";
    public string WriterSupervisorSha256 { get; init; } = "";
    public string WriterLane { get; init; } = "RestoredOwnerFree";
    public string WriterContinuationPath { get; init; } = "";
    public string WriterContinuationSha256 { get; init; } = "";
    public string WriterFirstResultPath { get; init; } = "";
    public string WriterFirstResultSha256 { get; init; } = "";
    public string WriterSecondResultPath { get; init; } = "";
    public string WriterSecondResultSha256 { get; init; } = "";

    internal static Native65RemainderVerifyManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384)
            throw new InvalidDataException("Explicit bounded readonly remainder verification manifest required.");
        var value = JsonSerializer.Deserialize<Native65RemainderVerifyManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing remainder verification manifest.");
        value.Target.Validate(false);
        static bool Bound(string path, string hash, long maximum) => Path.IsPathFullyQualified(path) &&
            hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit) && new FileInfo(path).Length is > 0 &&
            new FileInfo(path).Length <= maximum && Native65Runtime.Hash(path).Equals(hash, StringComparison.OrdinalIgnoreCase);
        if (value.SchemaVersion != 1 || value.Target.NativeWritesApproved || value.Target.Action != "ReplaceLiveOwnerRemainder" ||
            value.FirstOperationId == Guid.Empty || value.FirstOperationId == value.Target.OperationId ||
            value.FirstSavedImageId <= 0 || value.SourceImageId <= 0 || value.FirstSavedImageId == value.SourceImageId ||
            !Bound(value.OriginalManifestPath, value.OriginalManifestSha256, 131072) ||
            !Bound(value.WriterReceiptPath, value.WriterReceiptSha256, 131072) ||
            !Bound(value.WriterSupervisorPath, value.WriterSupervisorSha256, 16384) ||
            value.WriterLane is not ("RestoredOwnerFree" or "LiveOwner") ||
            (value.WriterLane == "LiveOwner" ?
                !Bound(value.WriterContinuationPath, value.WriterContinuationSha256, 16384) ||
                !Bound(value.WriterFirstResultPath, value.WriterFirstResultSha256, 16384) ||
                !Bound(value.WriterSecondResultPath, value.WriterSecondResultSha256, 16384) :
                value.WriterContinuationPath.Length != 0 || value.WriterContinuationSha256.Length != 0 ||
                value.WriterFirstResultPath.Length != 0 || value.WriterFirstResultSha256.Length != 0 ||
                value.WriterSecondResultPath.Length != 0 || value.WriterSecondResultSha256.Length != 0))
            throw new InvalidDataException("Readonly verification must bind both existing operations and immutable writer evidence.");
        return value;
    }
}

internal static partial class Program
{
    // A separate process reads completed receipts and ordinary content only; no save runtime, recovery or owner is constructed.
    private static async Task RunSave65NativeRemainderVerifyAsync(string manifestPath)
    {
        var manifest = Native65RemainderVerifyManifest.Read(manifestPath);
        var original = Native65EditorManifest.Read(manifest.OriginalManifestPath);
        using var writer = JsonDocument.Parse(File.ReadAllText(manifest.WriterReceiptPath));
        using var supervisor = JsonDocument.Parse(File.ReadAllText(manifest.WriterSupervisorPath));
        int writerPid = supervisor.RootElement.GetProperty("Pid").GetInt32();
        bool liveOwner = manifest.WriterLane == "LiveOwner";
        var receipt = liveOwner ? Native65ReadLiveOwnerWriter(manifest, original, writer.RootElement, writerPid) :
            writer.RootElement.GetProperty("Outputs").EnumerateArray()
                .Single(value => value.GetProperty("Case").GetString() == "Save65NativeRemainderResume");
        int[] surviving = receipt.GetProperty("OriginalSurvivingPages").EnumerateArray().Select(value => value.GetInt32()).ToArray();
        int[] expectedIds = original.ExpectedImages.Select(image => image.ImageId).Append(manifest.FirstSavedImageId).Order().ToArray();
        Check(writerPid > 0 && writerPid != Environment.ProcessId && !supervisor.RootElement.GetProperty("TimedOut").GetBoolean() &&
            supervisor.RootElement.GetProperty("ExitCode").GetInt32() == 0 && writer.RootElement.GetProperty("Passed").GetBoolean() &&
            writer.RootElement.GetProperty("ActiveCount").GetInt32() == 0 &&
            receipt.GetProperty("FirstOperationId").GetGuid() == manifest.FirstOperationId &&
            receipt.GetProperty("SecondOperationId").GetGuid() == manifest.Target.OperationId &&
            receipt.GetProperty("FirstSavedImageId").GetInt32() == manifest.FirstSavedImageId &&
            receipt.GetProperty("Identities").GetProperty("DocumentId").GetInt32() == manifest.Target.DocumentId &&
            receipt.GetProperty("Identities").GetProperty("ImageId").GetInt32() == manifest.SourceImageId &&
            receipt.GetProperty("MainImageId").GetInt32() == manifest.Target.ExpectedMainImageId &&
            receipt.GetProperty("NativeImageRpcs").GetInt32() == (liveOwner ? 2 : 1) && !receipt.GetProperty("FirstReplayed").GetBoolean() &&
            (liveOwner || !receipt.GetProperty("NewOwnerOpened").GetBoolean()) && original.Target.OperationId == manifest.FirstOperationId &&
            original.Target.DocumentId == manifest.Target.DocumentId && original.ExpectedSource!.ImageId == manifest.SourceImageId &&
            original.Target.ExpectedMainImageId == manifest.Target.ExpectedMainImageId &&
            original.Target.ExpectedDescription == manifest.Target.ExpectedDescription &&
            surviving.SequenceEqual(Enumerable.Range(1, original.ExpectedSource.Pages).Where(page => page != original.SelectedPageNumber)),
            "Native65RemainderVerify:PinnedSuccessfulWriterInDifferentProcessAndExactOriginalPageOrder");
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Native decoder build required.");
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, boundWorker);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenReadOnlyPortAsync(manifest.Target, telemetry, token);
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var properties = new SqlDocumentPropertyStore(database);
        var context = new DocumentNodeContext(manifest.Target.DocumentId);
        var before = await properties.ReadAsync(context, manifest.Target.DocumentId, token);
        var images = await reader.ReadAsync(context, manifest.Target.DocumentId, token);
        var after = await properties.ReadAsync(context, manifest.Target.DocumentId, token);
        Check(before is not null && after is not null && before.HasSameRevision(after) && after.ActorId == 4 &&
            after.AllowedFields == DocumentPropertyFields.All && after.Values.Description == manifest.Target.ExpectedDescription &&
            images is not null && images.MainImageId == manifest.Target.ExpectedMainImageId &&
            images.Images.Select(image => image.ImageId).Order().SequenceEqual(expectedIds),
            "Native65RemainderVerify:FreshAuthorizedStablePropertiesMainAndExactImageSet");
        var journal = new ProcessDocumentSaveJournal(boundWorker, NullLogger<ProcessDocumentSaveJournal>.Instance);
        var first = await journal.ReadAsync(manifest.FirstOperationId, token) ?? throw new InvalidDataException("Missing first completed receipt.");
        var second = await journal.ReadAsync(manifest.Target.OperationId, token) ?? throw new InvalidDataException("Missing second completed receipt.");
        DocumentSaveJournalRules.Validate(first); DocumentSaveJournalRules.Validate(second);
        foreach (var pair in new[] { (Entry: first, Image: manifest.FirstSavedImageId, Mode: DocumentSaveMode.NewImage),
                     (Entry: second, Image: manifest.SourceImageId, Mode: DocumentSaveMode.ReplaceImage) })
        {
            var entry = pair.Entry;
            Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive &&
                entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Mode == pair.Mode && entry.Completed == entry.Required &&
                !entry.CleanupPending && entry.Artifact is not null && entry.Identities == new DocumentSaveIdentities(manifest.Target.DocumentId, pair.Image),
                "Native65RemainderVerify:ExactHistoricalCompletedReceipt" + pair.Image);
        }
        await Native65RequireOwnedLocationsAsync(reader, context, images!.Images, token);
        foreach (var image in images.Images)
        {
            string canonical = Native65OwnedCanonicalPath(image);
            var artifact = image.ImageId == manifest.SourceImageId ? second.Artifact : image.ImageId == manifest.FirstSavedImageId ? first.Artifact : null;
            string hash = artifact?.Sha256 ?? original.ExpectedCanonicalHashes[image.ImageId];
            Check(Native65Runtime.Hash(canonical).Equals(hash, StringComparison.OrdinalIgnoreCase) && new FileInfo(canonical).Length == image.Bytes &&
                (artifact is null ? original.ExpectedImages.Single(value => value.ImageId == image.ImageId) == image :
                    image.Bytes == artifact.Bytes && image.Pages == artifact.Pages && image.Format == "PDF" && artifact.Format == EditingOutputFormat.Pdf),
                "Native65RemainderVerify:CanonicalMetadataAndUnchangedOtherImage" + image.ImageId);
        }
        var source = images.Images.Single(image => image.ImageId == manifest.SourceImageId);
        string sourcePath = Native65OwnedCanonicalPath(source);
        Check(source.Format == "PDF" && source.Pages == surviving.Length && source.Pages == receipt.GetProperty("Pages").GetInt32() &&
            source.Bytes == receipt.GetProperty("Bytes").GetInt64() && second.Artifact!.Sha256 == receipt.GetProperty("CanonicalSha256").GetString() &&
            Native65PdfTextHashes(sourcePath).SequenceEqual(surviving.Select(page => original.ExpectedPageTextHashes[page - 1])),
            "Native65RemainderVerify:PhysicalPdfTextPageOrderAndWriterCanonicalReceipt");
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(boundWorker, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var content = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        using var retained = content.RetainDisplayImage(context, source);
        await content.PrepareThumbnailsAsync(context, source, token);
        int sqlAfterAdmission = telemetry.CommandCount;
        for (int page = 0; page < surviving.Length; page++)
        {
            var golden = writer.RootElement.GetProperty("Renderings").EnumerateArray().Single(value =>
                value.GetProperty("Case").GetString() == "Native65Editor" && value.GetProperty("ImageId").GetInt32() == source.ImageId &&
                value.GetProperty("Page").GetInt32() == page + 1);
            var frame = await content.RenderAsync(context, source, page, 800, 800, 0, token);
            Check(golden.GetProperty("OriginalPage").GetInt32() == surviving[page] && frame.Width == golden.GetProperty("Width").GetInt32() &&
                frame.Height == golden.GetProperty("Height").GetInt32() && Convert.ToHexString(SHA256.HashData(frame.Pixels)) == golden.GetProperty("Sha256").GetString(),
                "Native65RemainderVerify:FreshOrdinaryPageExactPixelsGeometryOrder" + (page + 1));
        }
        bool sourcePageSql0 = telemetry.CommandCount == sqlAfterAdmission;
        Check(sourcePageSql0, "Native65RemainderVerify:SurvivingPagesSql0BeforeAnotherImageAdmission");
        if (liveOwner)
        {
            var selected = images.Images.Single(image => image.ImageId == manifest.FirstSavedImageId);
            var golden = writer.RootElement.GetProperty("Renderings").EnumerateArray().Single(value =>
                value.GetProperty("Case").GetString() == "Native65Editor" && value.GetProperty("ImageId").GetInt32() == selected.ImageId &&
                value.GetProperty("Page").GetInt32() == 1);
            Check(selected.Format == "PDF" && selected.Pages == 1 && first.Artifact!.Pages == 1 &&
                golden.GetProperty("OriginalPage").GetInt32() == original.SelectedPageNumber &&
                Native65PdfTextHashes(Native65OwnedCanonicalPath(selected)).SequenceEqual([original.ExpectedPageTextHashes[original.SelectedPageNumber - 1]]),
                "Native65RemainderVerify:FirstSelectedRenditionIndependentTextAndOnePage");
            using var selectedDisplay = content.RetainDisplayImage(context, selected);
            await content.PrepareThumbnailsAsync(context, selected, token);
            int selectedAdmission = telemetry.CommandCount;
            var frame = await content.RenderAsync(context, selected, 0, 800, 800, 0, token);
            Check(frame.Width == golden.GetProperty("Width").GetInt32() && frame.Height == golden.GetProperty("Height").GetInt32() &&
                Convert.ToHexString(SHA256.HashData(frame.Pixels)) == golden.GetProperty("Sha256").GetString() && selectedAdmission == telemetry.CommandCount,
                "Native65RemainderVerify:FreshFirstSelectedPageExactPixelsRotationAndPageSql0");
        }
        Check(sourcePageSql0 && telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0 &&
            (!Directory.Exists(Path.Combine(root, "pending-metadata-notices")) || !Directory.EnumerateFiles(Path.Combine(root, "pending-metadata-notices"), "*.json").Any()),
            "Native65RemainderVerify:PageSql0NoSaveRpcNoMismatchAndActive0");
        Check(Native65Runtime.Hash(sourcePath) == second.Artifact!.Sha256 &&
            Native65Runtime.Hash(manifest.WriterReceiptPath) == manifest.WriterReceiptSha256 &&
            Native65Runtime.Hash(manifest.OriginalManifestPath) == manifest.OriginalManifestSha256,
            "Native65RemainderVerify:ReadonlyInputsAndCanonicalStillUnchanged");
        var result = new { Case = "Save65NativeRemainderVerify", ProcessId = Environment.ProcessId, WriterProcessId = writerPid,
            manifest.FirstOperationId, SecondOperationId = manifest.Target.OperationId, manifest.FirstSavedImageId, manifest.SourceImageId,
            source.Pages, source.Bytes, CanonicalSha256 = second.Artifact.Sha256, OriginalSurvivingPages = surviving,
            NativeImageRpcs = telemetry.ImageDispatches, SubmitCalled = false, RecoveryCalled = false, EditorOwnerOpened = false,
            RealSql = true, DedicatedTestStand = true, FreshRam = true, manifest.WriterLane, ActualWpfCommands = false,
            LiveOriginalOwnerAcceptance = liveOwner ? "PinnedWriterPublicQueueProof;UiGateSeparate" : "SeparateGate" };
        outputs.Add(result);
        File.WriteAllText(Path.Combine(root, "native65-remainder-fresh-verification.json"), JsonSerializer.Serialize(result, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "native65-readonly-sql-observations.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
    }

    // Adapts only hash-bound actual writer receipts to the shared readonly physical checks.
    // Live-owner and restored-owner-free proofs remain separate, including their different RPC counts.
    private static JsonElement Native65ReadLiveOwnerWriter(Native65RemainderVerifyManifest manifest, Native65EditorManifest original,
        JsonElement writer, int writerPid)
    {
        using var continuation = JsonDocument.Parse(File.ReadAllText(manifest.WriterContinuationPath));
        using var first = JsonDocument.Parse(File.ReadAllText(manifest.WriterFirstResultPath));
        using var second = JsonDocument.Parse(File.ReadAllText(manifest.WriterSecondResultPath));
        var owner = writer.GetProperty("Outputs").EnumerateArray().Single(value => value.GetProperty("Case").GetString() == "Save65NativeEditor");
        var pin = continuation.RootElement;
        bool Result(JsonElement value, Guid operation, int image) => value.GetProperty("OperationId").GetGuid() == operation &&
            value.GetProperty("Backend").GetInt32() == (int)DocumentSaveBackend.NativeArchive &&
            value.GetProperty("Phase").GetInt32() == (int)DocumentSavePhase.Completed && value.GetProperty("IsComplete").GetBoolean() &&
            value.GetProperty("Required").GetInt32() == value.GetProperty("Completed").GetInt32() &&
            value.GetProperty("Identities").GetProperty("DocumentId").GetInt32() == manifest.Target.DocumentId &&
            value.GetProperty("Identities").GetProperty("ImageId").GetInt32() == image;
        string[] requiredChecks = ["Native65Editor:SelectedPageSaveDoesNotCheckpointOrCloseLiveSourceOwner",
            "Native65Editor:ConfirmedRemainderRetainsWholeDirtyGraphAsStaleWithoutCheckpoint",
            "Native65Editor:FirstCompletedRenditionIndependentAndUnchangedAfterSecondWrite",
            "Native65Editor:ExactlyOneFirstAndOneRemainderOriginalRpc"];
        Check(owner.GetProperty("Action").GetString() == "ReplaceLiveOwnerRemainder" && owner.GetProperty("ProcessId").GetInt32() == writerPid &&
            owner.GetProperty("ActualNativeSql").GetBoolean() && owner.GetProperty("ActualOriginalMasterCom").GetBoolean() &&
            !owner.GetProperty("ActualWpfCommands").GetBoolean() && owner.GetProperty("SourceDocumentId").GetInt32() == manifest.Target.DocumentId &&
            owner.GetProperty("SourceImageId").GetInt32() == manifest.SourceImageId && owner.GetProperty("FirstOperationId").GetGuid() == manifest.FirstOperationId &&
            owner.GetProperty("SourceCanonicalBefore").GetString() == original.ExpectedCanonicalHashes[manifest.SourceImageId] &&
            pin.GetProperty("FirstOperationId").GetGuid() == manifest.FirstOperationId && pin.GetProperty("SecondOperationId").GetGuid() == manifest.Target.OperationId &&
            pin.GetProperty("SourceImageId").GetInt32() == manifest.SourceImageId && pin.GetProperty("SourceDraftId").GetGuid() != Guid.Empty &&
            pin.GetProperty("SourceRevision").GetInt64() > 0 && pin.GetProperty("Policy").GetString() == "ExactlyOneGeneratedByExistingRemainderOwner" &&
            Result(first.RootElement, manifest.FirstOperationId, manifest.FirstSavedImageId) && Result(second.RootElement, manifest.Target.OperationId, manifest.SourceImageId) &&
            requiredChecks.All(check => writer.GetProperty("Checks").EnumerateArray().Any(value => value.GetString() == check)),
            "Native65RemainderVerify:HashBoundActualLiveOwnerSameDraftTwoReceiptsAndDirtyConflictProof");
        var artifact = pin.GetProperty("Artifact");
        return JsonSerializer.SerializeToElement(new { FirstOperationId = manifest.FirstOperationId, SecondOperationId = manifest.Target.OperationId,
            FirstSavedImageId = manifest.FirstSavedImageId, Identities = second.RootElement.GetProperty("Identities").Clone(),
            MainImageId = original.Target.ExpectedMainImageId, NativeImageRpcs = 2, FirstReplayed = false, NewOwnerOpened = true,
            Pages = artifact.GetProperty("Pages").GetInt32(), Bytes = artifact.GetProperty("Bytes").GetInt64(),
            CanonicalSha256 = artifact.GetProperty("Sha256").GetString(),
            OriginalSurvivingPages = writer.GetProperty("Renderings").EnumerateArray().Where(value =>
                value.GetProperty("Case").GetString() == "Native65Editor" && value.GetProperty("ImageId").GetInt32() == manifest.SourceImageId)
                .OrderBy(value => value.GetProperty("Page").GetInt32()).Select(value => value.GetProperty("OriginalPage").GetInt32()).ToArray() });
    }
}
