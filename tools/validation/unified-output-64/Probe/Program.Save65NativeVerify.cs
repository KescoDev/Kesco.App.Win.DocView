using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record Native65VerifyManifest
{
    public int SchemaVersion { get; init; }
    public Native65Manifest Target { get; init; } = new();
    public int WriterProcessId { get; init; }
    public int SavedImageId { get; init; }
    public int MainImageId { get; init; }
    public int[] AllImageIds { get; init; } = [];
    public int[] PrintedImageIds { get; init; } = [];
    public int Pages { get; init; }
    public long Bytes { get; init; }
    public string CanonicalSha256 { get; init; } = "";
    public string AuthoredCallbackPath { get; init; } = "";
    public string AuthoredCallbackSha256 { get; init; } = "";

    internal static Native65VerifyManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384)
            throw new InvalidDataException("Explicit bounded readonly verification manifest required.");
        var value = JsonSerializer.Deserialize<Native65VerifyManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing readonly native verification manifest.");
        value.Target.Validate();
        static bool ValidHash(string hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);
        if (value.SchemaVersion != 1 || value.Target.Action != "ReplaceExistingPrintedForm" || value.WriterProcessId <= 0 ||
            value.WriterProcessId == Environment.ProcessId || value.SavedImageId <= 0 || value.MainImageId != value.Target.ExpectedMainImageId ||
            value.AllImageIds is null || value.AllImageIds.Length is < 2 or > 1024 || value.AllImageIds.Any(id => id <= 0) ||
            value.AllImageIds.Distinct().Count() != value.AllImageIds.Length || !value.AllImageIds.Contains(value.MainImageId) ||
            !value.AllImageIds.Contains(value.SavedImageId) || value.PrintedImageIds is null ||
            !value.PrintedImageIds.SequenceEqual([value.SavedImageId]) || value.Pages != value.Target.CallbackPages ||
            value.Bytes is <= 0 or > 1024L * 1024 * 1024 || !ValidHash(value.CanonicalSha256) || !ValidHash(value.AuthoredCallbackSha256) ||
            !Path.IsPathFullyQualified(value.AuthoredCallbackPath) || !File.Exists(value.AuthoredCallbackPath) ||
            Path.GetFullPath(value.AuthoredCallbackPath).StartsWith(Native65Runtime.ArchiveRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(value.AuthoredCallbackPath) != UdcPendingJob.CreateFileName(value.Target.OperationId, value.Target.DocumentId, value.Target.PrintedFormId) ||
            Native65Runtime.Hash(value.AuthoredCallbackPath) != value.AuthoredCallbackSha256)
            throw new InvalidDataException("Readonly manifest must bind the actual preceding replacement receipt and a different process.");
        return value;
    }
}

internal static partial class Program
{
    // Separate executable invocation only. This path never constructs save/discovery/UDC admission services.
    private static async Task RunSave65NativeVerifyAsync(string manifestPath)
    {
        var manifest = Native65VerifyManifest.Read(manifestPath);
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Fresh native verification requires the Native decoder build.");
        string boundWorker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        Native65Runtime.RequireWorkerBinding(worker, boundWorker);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenReadOnlyPortAsync(manifest.Target, telemetry, token);
        var contentReader = new SqlDocumentContentReader(database, Environment.MachineName);
        var properties = new SqlDocumentPropertyStore(database);
        var context = new DocumentNodeContext(manifest.Target.DocumentId);
        var before = await properties.ReadAsync(context, manifest.Target.DocumentId, token);
        var images = await contentReader.ReadAsync(context, manifest.Target.DocumentId, token);
        var after = await properties.ReadAsync(context, manifest.Target.DocumentId, token);
        Check(before is not null && after is not null && images is not null && before.HasSameRevision(after) && after.ActorId == 4 &&
            after.AllowedFields == DocumentPropertyFields.All && after.Values.Description == manifest.Target.ExpectedDescription,
            "Save65NativeVerify:FreshReadonlyAuthorizedMetadata");
        Check(images!.MainImageId == manifest.MainImageId && images.Images.Select(image => image.ImageId).Order().SequenceEqual(manifest.AllImageIds.Order()) &&
            images.Images.Where(image => image.PrintedFormId == manifest.Target.PrintedFormId).Select(image => image.ImageId).Order().SequenceEqual(manifest.PrintedImageIds.Order()) &&
            !images.Images.Any(image => manifest.Target.ExpectedPriorPrintedImageIds.Contains(image.ImageId)),
            "Save65NativeVerify:FreshMainFullImageSetAndMatchingPrintedSet");
        var image = images.Images.Single(image => image.ImageId == manifest.SavedImageId);
        var journal = new ProcessDocumentSaveJournal(boundWorker, NullLogger<ProcessDocumentSaveJournal>.Instance);
        var entry = await journal.ReadAsync(manifest.Target.OperationId, token) ?? throw new InvalidDataException("Missing exact completed operation.");
        DocumentSaveJournalRules.Validate(entry);
        Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive && entry.Mode == DocumentSaveMode.PrintedForm &&
            entry.ActorId == 4 && entry.ArchiveId == 1 && entry.Identities == new DocumentSaveIdentities(manifest.Target.DocumentId, manifest.SavedImageId) &&
            entry.Completed == entry.Required && entry.ExpectedImage.PrintedFormId == manifest.Target.PrintedFormId && entry.Artifact is not null &&
            entry.Artifact.Sha256 == manifest.CanonicalSha256 && entry.Artifact.Pages == manifest.Pages && entry.Artifact.Bytes == manifest.Bytes &&
            entry.ReplacedPrintedImageIds.SequenceEqual(manifest.Target.ExpectedPriorPrintedImageIds.Order()),
            "Save65NativeVerify:ActualHistoricalCompletedJournalMatchesExactReplacementReceipt");
        string canonical = ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, manifest.SavedImageId, image.Format);
        var copies = await ((IArchiveLocationProvider)contentReader).ReadAsync(context, manifest.Target.DocumentId, manifest.SavedImageId, token);
        Check(copies?.Any(copy => copy.ArchiveId == 1 && Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root))
                .Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase)) == true &&
            image.Format == "TIF" && image.Pages == manifest.Pages && image.Bytes == manifest.Bytes &&
            new FileInfo(canonical).Length == manifest.Bytes && Hash(canonical) == manifest.CanonicalSha256,
            "Save65NativeVerify:FreshCanonicalMembershipMetadataAndExactBytes");
        await using var notices = new FilePageCountMismatchOutbox(Path.Combine(root, "pending-metadata-notices"));
        await using var renderer = new ProcessPageRenderer(boundWorker, NullLogger<ProcessPageRenderer>.Instance, 1251, telemetry, notices);
        var content = new DocumentContentCatalog(contentReader, contentReader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "verify-input-work"), boundWorker, contentReader,
            NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        using var original = new FileStream(manifest.AuthoredCallbackPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var registration = provider.RegisterHeldImport(original, "TIF");
        await using var expected = await provider.OpenImportAsync(registration.Selection, token);
        Check(expected.NativePages.Length == manifest.Pages, "Save65NativeVerify:IndependentlyInspectedAuthoredCallbackPageCount");
        using var display = content.RetainDisplayImage(context, image);
        await content.PrepareThumbnailsAsync(context, image, token);
        int sqlBeforePages = telemetry.CommandCount;
        for (int index = 0; index < manifest.Pages; index++)
        {
            var geometry = expected.NativePages[index];
            var page = new EditingPage(Guid.NewGuid(), expected.Id, index, geometry, new(0), geometry.Bounds);
            var expectedFrame = await provider.RenderAsync(expected, page, null, new(), 96, 96, token);
            var actualFrame = await content.RenderAsync(context, image, index, 96, 96, 0, token);
            Check(expectedFrame.Width == actualFrame.Width && expectedFrame.Height == actualFrame.Height && expectedFrame.Pixels.SequenceEqual(actualFrame.Pixels),
                $"Save65NativeVerify:FreshProcessNativePage{index + 1}ExactPixelsGeometryAndOrder");
        }
        Check(telemetry.CommandCount == sqlBeforePages && telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0,
            "Save65NativeVerify:NoSaveRpcAndPageSql0AndActiveCount0");
        Check(!Directory.Exists(Path.Combine(root, "pending-metadata-notices")) || !Directory.EnumerateFiles(Path.Combine(root, "pending-metadata-notices"), "*.json").Any(),
            "Save65NativeVerify:NoMetadataMismatchAndNoSmtpConnector");
        Check(Hash(manifest.AuthoredCallbackPath) == manifest.AuthoredCallbackSha256 && Hash(canonical) == manifest.CanonicalSha256,
            "Save65NativeVerify:ReadonlyOriginalAndCanonicalRemainUnchanged");
        var receipt = new { Case = "Save65NativeVerify", ProcessId = Environment.ProcessId, manifest.WriterProcessId,
            NativeArchiveRpc = false, RealSql = true, DedicatedTestStand = true, ProductionDataAccess = false,
            DiscoverCalled = false, SaveCalled = false, PrinterDispatch = false, UdcAdmission = false, FreshRam = true,
            manifest.Target.OperationId, manifest.Target.DocumentId, manifest.SavedImageId, manifest.MainImageId, manifest.AllImageIds,
            manifest.PrintedImageIds, manifest.Pages, manifest.Bytes, manifest.CanonicalSha256, manifest.AuthoredCallbackSha256 };
        File.WriteAllText(Path.Combine(root, "native65-fresh-process-verification.json"), JsonSerializer.Serialize(receipt, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "native65-readonly-sql-observations.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
        outputs.Add(receipt);
    }
}
