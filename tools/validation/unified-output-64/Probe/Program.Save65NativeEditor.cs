using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;

// A caller-authored manifest admits only one exact local synthetic image. It is never a seeding API.
internal sealed record Native65EditorManifest
{
    public int SchemaVersion { get; init; }
    public Native65Manifest Target { get; init; } = new();
    public DocumentImageMetadata? ExpectedSource { get; init; }
    public DocumentPropertySnapshot? ExpectedProperties { get; init; }
    public DocumentImageMetadata[] ExpectedImages { get; init; } = [];
    public Dictionary<int, string> ExpectedCanonicalHashes { get; init; } = [];
    public string[] ExpectedPageTextHashes { get; init; } = [];
    public int SelectedPageNumber { get; init; } = 2;
    public int ClockwiseQuarterTurns { get; init; } = 1;
    public bool ApproveOrdinaryReplacement { get; init; }
    public bool ApproveSelectedPageNewRenditionThenRemainder { get; init; }
    public string ContinuationPolicy { get; init; } = "";
    public bool DiscardOwnedFixtureDraftAfterConfirmedProof { get; init; }

    internal static Native65EditorManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 131072)
            throw new InvalidDataException("An explicit bounded absolute native editor fixture manifest is required.");
        var value = JsonSerializer.Deserialize<Native65EditorManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing native editor fixture manifest.");
        value.Validate(); return value;
    }

    internal void Validate()
    {
        Target.Validate();
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        if (SchemaVersion != 1 || ExpectedSource is not { ImageId: > 0, Format: "PDF", Pages: >= 2 and <= 8, Bytes: > 0 and <= 33554432 } source ||
            source.DocumentId != Target.DocumentId || source.PrintedFormId is not null ||
            ExpectedProperties is not { AllowedFields: DocumentPropertyFields.All, ActorId: 4 } properties ||
            properties.DocumentId != Target.DocumentId || properties.Values.Description != Target.ExpectedDescription ||
            properties.Values.TypeId != Target.DocumentTypeId || !properties.Signatures.IsEmpty ||
            ExpectedImages is null || ExpectedImages.Length is < 1 or > 16 ||
            ExpectedImages.Any(image => image is null || image.DocumentId != Target.DocumentId || image.ImageId <= 0) ||
            ExpectedImages.Select(image => image.ImageId).Distinct().Count() != ExpectedImages.Length ||
            ExpectedImages.SingleOrDefault(image => image.ImageId == source.ImageId) != source ||
            !ExpectedImages.Any(image => image.ImageId == Target.ExpectedMainImageId) ||
            ExpectedCanonicalHashes is null || ExpectedCanonicalHashes.Count != ExpectedImages.Length ||
            ExpectedImages.Any(image => !ExpectedCanonicalHashes.TryGetValue(image.ImageId, out string? hash) || !Digest(hash)) ||
            ExpectedPageTextHashes is null || ExpectedPageTextHashes.Length != source.Pages || ExpectedPageTextHashes.Any(hash => !Digest(hash)) ||
            SelectedPageNumber < 1 || SelectedPageNumber > source.Pages || ClockwiseQuarterTurns != 1 ||
            !DiscardOwnedFixtureDraftAfterConfirmedProof ||
            (Target.Action == "ReplaceOrdinaryEditorImage"
                ? !ApproveOrdinaryReplacement || ApproveSelectedPageNewRenditionThenRemainder || ContinuationPolicy.Length != 0
                : Target.Action != "ReplaceLiveOwnerRemainder" || ApproveOrdinaryReplacement || !ApproveSelectedPageNewRenditionThenRemainder ||
                    ContinuationPolicy != "ExactlyOneGeneratedByExistingRemainderOwner"))
            throw new InvalidDataException("Native editor manifest must bind exact synthetic baselines, source hashes and one explicit action.");
    }
}

internal sealed record Native65EditorBaselineRequest
{
    public int SchemaVersion { get; init; }
    public Native65Manifest Target { get; init; } = new();
    public int SourceImageId { get; init; }

    internal static Native65EditorBaselineRequest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384)
            throw new InvalidDataException("Explicit bounded readonly baseline request required.");
        var request = JsonSerializer.Deserialize<Native65EditorBaselineRequest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing readonly baseline request.");
        request.Target.Validate(requireNativeWritesApproval: false);
        if (request.SchemaVersion != 1 || request.SourceImageId <= 0 || request.Target.NativeWritesApproved ||
            request.Target.Action is not ("ReplaceOrdinaryEditorImage" or "ReplaceLiveOwnerRemainder"))
            throw new InvalidDataException("Baseline capture requires a marked exact document/image and NO native write approval.");
        return request;
    }
}

internal static partial class Program
{
    // Captures actual SELECT-only metadata and canonical hashes; its output deliberately cannot authorize a save.
    private static async Task RunSave65NativeEditorBaselineAsync(string manifestPath)
    {
        var input = Native65EditorBaselineRequest.Read(manifestPath);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var token = deadline.Token;
        var telemetry = new Native65Telemetry();
        var database = await Native65Runtime.OpenReadOnlyPortAsync(input.Target, telemetry, token); // Every environment/marker guard precedes content.
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var properties = new DocumentPropertyService(new SqlDocumentPropertyStore(database), NullLogger<DocumentPropertyService>.Instance);
        var context = new DocumentNodeContext(input.Target.DocumentId);
        var before = await properties.ReadAsync(context, input.Target.DocumentId, token);
        var content = await reader.ReadAsync(context, input.Target.DocumentId, token);
        var after = await properties.ReadAsync(context, input.Target.DocumentId, token);
        if (before is null || after is null || content is null || !before.HasSameRevision(after) ||
            after.ActorId != 4 || after.AllowedFields != DocumentPropertyFields.All || !after.Signatures.IsEmpty ||
            after.Values.Description != input.Target.ExpectedDescription || after.Values.TypeId != input.Target.DocumentTypeId ||
            content.MainImageId != input.Target.ExpectedMainImageId || content.Images.Count is < 1 or > 16)
            throw new InvalidDataException("Readonly source admission differs from the exact marked baseline request.");
        var source = content.Images.SingleOrDefault(image => image.ImageId == input.SourceImageId);
        if (source is not { Format: "PDF", Pages: >= 2 and <= 8, Bytes: > 0 and <= 33554432, PrintedFormId: null })
            throw new InvalidDataException("The explicitly selected ordinary PDF fixture image is unavailable or out of bounds.");
        await Native65RequireOwnedLocationsAsync(reader, context, content.Images, token);
        var hashes = new Dictionary<int, string>();
        foreach (var image in content.Images)
        {
            string canonical = Native65OwnedCanonicalPath(image);
            if (new FileInfo(canonical).Length != image.Bytes) throw new InvalidDataException("Readonly image metadata differs from physical bytes.");
            hashes.Add(image.ImageId, Native65Runtime.Hash(canonical));
        }
        string[] text = Native65PdfTextHashes(Native65OwnedCanonicalPath(source));
        if (text.Length != source.Pages) throw new InvalidDataException("Readonly physical source page count differs from metadata.");
        var template = new Native65EditorManifest
        {
            SchemaVersion = 1,
            Target = input.Target with { NativeWritesApproved = false, OperationId = Guid.Empty },
            ExpectedSource = source, ExpectedProperties = after, ExpectedImages = content.Images.ToArray(),
            ExpectedCanonicalHashes = hashes, ExpectedPageTextHashes = text,
            SelectedPageNumber = 2, ClockwiseQuarterTurns = 1,
            ApproveOrdinaryReplacement = false, ApproveSelectedPageNewRenditionThenRemainder = false,
            ContinuationPolicy = input.Target.Action == "ReplaceLiveOwnerRemainder" ? "ExactlyOneGeneratedByExistingRemainderOwner" : "",
            DiscardOwnedFixtureDraftAfterConfirmedProof = false
        };
        string output = Path.Combine(root, "native65-editor-baseline-template.json");
        File.WriteAllText(output, JsonSerializer.Serialize(template, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "native65-editor-baseline-sql-observations.json"), JsonSerializer.Serialize(telemetry.Snapshot(), Native65Runtime.Json));
        Check(telemetry.ImageDispatches == 0 && DatabaseActivity.ActiveCount == 0, "Native65EditorBaseline:ReadonlyNoImageRpcAndActiveCount0");
        Check(!template.Target.NativeWritesApproved && template.Target.OperationId == Guid.Empty &&
            !template.ApproveOrdinaryReplacement && !template.ApproveSelectedPageNewRenditionThenRemainder && !template.DiscardOwnedFixtureDraftAfterConfirmedProof,
            "Native65EditorBaseline:GeneratedTemplateCannotAuthorizeAnyNativeWrite");
        outputs.Add(new { Case = "Save65NativeEditorBaseline", ReadOnly = true, ActualGui = false, ActualImageRpc = false,
            input.Target.DocumentId, source.ImageId, SourceCanonicalSha256 = hashes[source.ImageId], source.Pages, source.Bytes,
            TemplatePath = output, TemplateSha256 = Native65Runtime.Hash(output), Approval = "RootReviewAndFreshOperationRequired" });
    }

    // Backend/editor-contract acceptance, deliberately separate from root's actual WPF menu acceptance.
    private static async Task RunSave65NativeEditorAsync(string manifestPath)
    {
        var manifest = Native65EditorManifest.Read(manifestPath); // Validate entirely before any SQL/worker admission.
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4)); var token = deadline.Token;
        var runtime = await Native65Runtime.OpenAsync(manifest.Target, worker, root, token);
        Exception? originalFailure = null;
        try
        {
        var owners = runtime.Owners; var boundary = runtime.Boundary; var remainders = runtime.Remainders;
        var before = await runtime.RequireFreshTargetAsync(token);
        RequireNative65EditorBaseline(manifest, before);
        await Native65RequireOwnedLocationsAsync(runtime.ContentReader, before.Origin, before.Images, token);
        string sourcePath = Native65OwnedCanonicalPath(manifest.ExpectedSource!);
        RequireNative65EditorCanonicalHashes(manifest, before.Images);
        string[] sourceText = Native65PdfTextHashes(sourcePath);
        Check(sourceText.SequenceEqual(manifest.ExpectedPageTextHashes, StringComparer.OrdinalIgnoreCase), "Native65Editor:ExactIndependentSourcePdfTextBaseline");
        var expectedFrames = new PageFrame[manifest.ExpectedSource!.Pages];
        for (int index = 0; index < expectedFrames.Length; index++)
            expectedFrames[index] = await Native65EditorDirectPdfAsync(sourcePath, index, expectedFrames.Length,
                index == manifest.SelectedPageNumber - 1 ? manifest.ClockwiseQuarterTurns : 0, token);

        var opened = await owners.GetOrOpenAsync(new(before.Origin, manifest.ExpectedSource), token);
        var owner = opened.Owner ?? throw new InvalidDataException("The actual native editor owner was not admitted.");
        bool confirmedProof = false;
        try
        {
            var initial = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            Check(initial.Pages.Length == expectedFrames.Length && !initial.IsDirty, "Native65Editor:ActualArchiveOwnerStartsFromExactSource");
            Guid chosen = initial.Pages[manifest.SelectedPageNumber - 1].Id;
            var rotated = await owner.ExecuteAsync(new RotateEditingPages([chosen], manifest.ClockwiseQuarterTurns), token);
            Check(rotated.Outcome == EditingRequestOutcome.Applied && rotated.State!.Graph.IsDirty, "Native65Editor:ActualQueueRotatesOnlyCapturedPage");
            var graph = rotated.State!.Graph;
            var access = new DocumentEditingAccessService(runtime.Properties, runtime.ContentReader, NullLogger<DocumentEditingAccessService>.Instance);
            var baseline = (await access.ReadAsync(before.Origin, manifest.ExpectedSource, token)).Access
                ?? throw new InvalidDataException("The exact native baseline is no longer editable.");
            var source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, baseline);
            // Cancellation of the actual live-owner reservation performs no save and preserves caller state.
            await using (var cancelled = await owners.ReserveCapturedRemainderReplacementAsync(source, baseline, token))
                await cancelled.FinishAsync(EditingRemainderReplacementOutcome.ProvenNoWrite, token);
            Check((await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph == graph &&
                Native65Runtime.Hash(sourcePath).Equals(manifest.ExpectedCanonicalHashes[manifest.ExpectedSource.ImageId], StringComparison.OrdinalIgnoreCase) &&
                runtime.Telemetry.ImageDispatches == 0,
                "Native65Editor:CancelledLiveOwnerFencePreservesDirtyGraphAndCanonicalSource");
            await runtime.RequireFreshTargetAsync(token);
            await Native65RequireOwnedLocationsAsync(runtime.ContentReader, before.Origin, before.Images, token);
            RequireNative65EditorCanonicalHashes(manifest, before.Images);
            int dispatches = runtime.Telemetry.ImageDispatches;
            if (manifest.Target.Action == "ReplaceOrdinaryEditorImage")
            {
                var capture = new EditorArchiveSaveIntent(source, new(graph.Format, [], []));
                var request = capture.CreateReplacementRequest(manifest.Target.OperationId, 4, 1, before);
                var result = await runtime.Saves.SubmitAsync(request, token);
                Native65WriteReceipt("ordinary-result", result);
                Check(result.IsComplete && result.Backend == DocumentSaveBackend.NativeArchive &&
                    result.Identities == new DocumentSaveIdentities(before.Properties.DocumentId, manifest.ExpectedSource.ImageId),
                    "Native65Editor:OrdinaryReplacementActualNativeCompletedSameIdentity");
                var entry = await Native65RequireCompletedAsync(runtime, request.OperationId, result, token);
                var after = await runtime.RequireFreshTargetAsync(token);
                var saved = after.Images.Single(image => image.ImageId == manifest.ExpectedSource.ImageId);
                RequireNative65UnchangedOtherImages(manifest, after, [saved.ImageId]);
                await Native65EditorReopenAsync(runtime, before.Origin, saved, entry, expectedFrames,
                    Enumerable.Range(0, expectedFrames.Length).ToArray(), sourceText, token);
                var state = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!;
                Check(!state.Graph.IsDirty && state.Graph.CanUndo && state.Availability == DocumentEditingAvailability.Available &&
                    owner.Key.Image == saved && state.Graph.Pages.Select(page => page.ArtifactId).SequenceEqual(initial.Pages.Select(page => page.ArtifactId)),
                    "Native65Editor:VerifiedNativeCompletionRebasesExactOwnerWithoutDroppingHistoryOrSourceArtifacts");
                Check(runtime.Telemetry.ImageDispatches - dispatches == 1, "Native65Editor:ExactlyOneOrdinaryOriginalImageRpc");
                confirmedProof = true;
            }
            else
            {
                var properties = before.Properties;
                var people = properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray();
                if (people.IsEmpty) throw new InvalidDataException("Actual fixture requisites need their existing editable persons for a new rendition.");
                var first = new DocumentSaveRequest(manifest.Target.OperationId, 4, before.Origin, properties, source,
                    new(DocumentSaveMode.NewImage, 1, properties.DocumentId, null, null, false, null,
                        new(properties.Values, !string.IsNullOrEmpty(properties.Values.Name), string.IsNullOrEmpty(properties.Values.Number), people)),
                    new(graph.Format, [chosen], []) { RetainPageRemainder = true }, [], null, []);
                first.Validate();
                var selected = await runtime.Saves.SubmitAsync(first, token);
                Native65WriteReceipt("selected-result", selected);
                Check(selected.IsComplete && selected.Backend == DocumentSaveBackend.NativeArchive && selected.Identities is { } firstIds &&
                    firstIds.DocumentId == properties.DocumentId && !manifest.ExpectedImages.Any(image => image.ImageId == firstIds.ImageId),
                    "Native65Editor:SavePartSelectedPageCompletesAsDistinctNativeRendition");
                var firstEntry = await Native65RequireCompletedAsync(runtime, first.OperationId, selected, token);
                var middle = await runtime.RequireFreshTargetAsync(token);
                Check(middle.Images.Length == before.Images.Length + 1 && middle.Images.Single(image => image.ImageId == manifest.ExpectedSource.ImageId) == manifest.ExpectedSource,
                    "Native65Editor:FirstSaveLeavesOriginalSourceMetadataUnchanged");
                RequireNative65EditorCanonicalHashes(manifest, before.Images);
                var selectedImage = middle.Images.Single(image => image.ImageId == selected.Identities!.ImageId);
                await Native65EditorReopenAsync(runtime, before.Origin, selectedImage, firstEntry, [expectedFrames[manifest.SelectedPageNumber - 1]],
                    [manifest.SelectedPageNumber - 1], sourceText, token);
                string selectedHash = Native65Runtime.Hash(Native65OwnedCanonicalPath(selectedImage));
                var actualSource = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
                Check(actualSource.Revision == graph.Revision && actualSource.IsDirty && actualSource.Pages.SequenceEqual(graph.Pages),
                    "Native65Editor:SelectedPageSaveDoesNotCheckpointOrCloseLiveSourceOwner");
                var replacement = new DocumentSaveRemainderReplacement(before.Origin, remainders, access, boundary, runtime.Saves, owners, runtime.ContentReader);
                var review = await replacement.ReviewAsync(first.OperationId, token);
                Check(review.Remainder.Source.DraftId == owner.DraftId && review.Remainder.Source.GraphRevision == graph.Revision &&
                    review.Request.OperationId != first.OperationId && review.Request.Source is PreparedRemainderDocumentSaveSource { NativeParameters: not null } captured &&
                    captured.FirstOperationId == first.OperationId && review.Request.Intent.DocumentId == properties.DocumentId &&
                    review.Request.Intent.ImageId == manifest.ExpectedSource.ImageId && !replacement.HasSubmitted(first.OperationId),
                    "Native65Editor:RealRemainderOwnerGeneratesOnePinnedFullProtocolContinuation");
                if (await runtime.Journal.ReadAsync(review.Request.OperationId, token) is not null)
                    throw new InvalidDataException("Generated continuation identity is already durable; only explicit recovery is permitted.");
                // A changed review may result only from our own first native insert; private requisites remain identical.
                var current = ((PreparedRemainderDocumentSaveSource)review.Request.Source).Baseline;
                Check(current.Properties.Values == properties.Values &&
                    current.Properties.Persons.Select(person => (person.PersonId, person.Position, person.SignatureProtected)).Order()
                        .SequenceEqual(properties.Persons.Select(person => (person.PersonId, person.Position, person.SignatureProtected)).Order()) &&
                    current.Properties.Signatures.IsEmpty && current.Image == manifest.ExpectedSource,
                    "Native65Editor:ContinuationReviewPreservesRequisitesAndOriginalImageBaseline");
                File.WriteAllText(Path.Combine(root, "native65-editor-accepted-continuation.json"), JsonSerializer.Serialize(new
                { FirstOperationId = first.OperationId, SecondOperationId = review.Request.OperationId, SourceDraftId = owner.DraftId,
                    SourceRevision = graph.Revision, SourceImageId = manifest.ExpectedSource.ImageId,
                    Artifact = ((PreparedRemainderDocumentSaveSource)review.Request.Source).Artifact,
                    Policy = manifest.ContinuationPolicy, ChangedRequisites = review.ChangedRequisites }, Native65Runtime.Json));
                var remaining = await replacement.SubmitAsync(review, token);
                Native65WriteReceipt("remainder-result", remaining);
                Check(remaining.IsComplete && remaining.Backend == DocumentSaveBackend.NativeArchive &&
                    remaining.Identities == new DocumentSaveIdentities(properties.DocumentId, manifest.ExpectedSource.ImageId),
                    "Native65Editor:LiveOwnerRemainderActualNativeCompletedSameSourceIdentity");
                var secondEntry = await Native65RequireCompletedAsync(runtime, review.Request.OperationId, remaining, token);
                var after = await runtime.RequireFreshTargetAsync(token);
                Check(after.Images.Length == before.Images.Length + 1 && after.MainImageId == before.MainImageId,
                    "Native65Editor:RemainderKeepsCapturedMainAndExactlyOneAdditionalSelectedRendition");
                RequireNative65UnchangedOtherImages(manifest, after, [manifest.ExpectedSource.ImageId]);
                Check(after.Images.Single(image => image.ImageId == selectedImage.ImageId) == selectedImage &&
                    Native65Runtime.Hash(Native65OwnedCanonicalPath(selectedImage)) == selectedHash,
                    "Native65Editor:FirstCompletedRenditionIndependentAndUnchangedAfterSecondWrite");
                int[] remainingIndices = Enumerable.Range(0, expectedFrames.Length).Where(index => index != manifest.SelectedPageNumber - 1).ToArray();
                var remainderImage = after.Images.Single(image => image.ImageId == manifest.ExpectedSource.ImageId);
                await Native65EditorReopenAsync(runtime, before.Origin, remainderImage, secondEntry,
                    remainingIndices.Select(index => expectedFrames[index]).ToArray(), remainingIndices, sourceText, token);
                var stale = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!;
                Check(stale.Graph.IsDirty && stale.Graph.Revision == graph.Revision && stale.Graph.Pages.SequenceEqual(graph.Pages) &&
                    stale.Availability == DocumentEditingAvailability.Conflict,
                    "Native65Editor:ConfirmedRemainderRetainsWholeDirtyGraphAsStaleWithoutCheckpoint");
                Check((await owner.ExecuteAsync(new RotateEditingPages([chosen], 1), token)).Outcome == EditingRequestOutcome.Unavailable,
                    "Native65Editor:StaleRemainderOwnerCannotResumeMutation");
                Check(runtime.Telemetry.ImageDispatches - dispatches == 2, "Native65Editor:ExactlyOneFirstAndOneRemainderOriginalRpc");
                await remainders.DiscardAsync(first.OperationId, token); // Explicit manifest-authorized private fixture teardown after both receipts.
                confirmedProof = true;
            }
            Check(DatabaseActivity.ActiveCount == 0, "Native65Editor:ActiveDatabaseCount0AfterOwnedOperations");
            outputs.Add(new { Case = "Save65NativeEditor", manifest.Target.Action, ProcessId = Environment.ProcessId,
                ActualNativeSql = true, ActualOriginalMasterCom = true, ActualWpfCommands = false, ProductionDatabase = false,
                SourceDocumentId = manifest.Target.DocumentId, SourceImageId = manifest.ExpectedSource.ImageId,
                FirstOperationId = manifest.Target.OperationId, SourceCanonicalBefore = manifest.ExpectedCanonicalHashes[manifest.ExpectedSource.ImageId],
                Backend = "NativeArchive", Capability = "RealCoordinatorAndArchiveEditorQueue", LegacyMenuAcceptance = "SeparateRootGate" });
        }
        finally
        {
            File.WriteAllText(Path.Combine(root, "native65-editor-sql-observations.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
            // Only this helper's synthetic graph, and only after every requested native receipt/proof succeeded.
            // Unknown/partial outcomes are never explicitly discarded here. Normal durable operation/remainder
            // evidence remains for exact recovery; this does not claim that RAM drafts survive process exit.
            if (confirmedProof && manifest.DiscardOwnedFixtureDraftAfterConfirmedProof)
            {
                var state = (await owner.ExecuteAsync(new ReadEditingState(), CancellationToken.None)).State!;
                var closed = await owners.CloseAsync(owner.Key, state.Graph.Revision, state.Graph.IsDirty, CancellationToken.None);
                Check(closed.Outcome == EditingRequestOutcome.Closed, "Native65Editor:ExplicitOwnedFixtureDraftTeardownAfterEvidence");
            }
        }
        }
        catch (Exception error)
        {
            originalFailure = error;
            Native65RecordFailure("original-failure", error, manifest.Target.OperationId);
            throw;
        }
        finally
        {
            try { await runtime.DisposeAsync(); }
            catch (Exception cleanup)
            {
                Native65RecordFailure("cleanup-failure", cleanup, manifest.Target.OperationId);
                if (originalFailure is null) throw;
            }
        }
    }

    private static void Native65RecordFailure(string label, Exception error, Guid firstOperation)
    {
        try
        {
            File.WriteAllText(Path.Combine(root, "native65-editor-" + label + ".json"), JsonSerializer.Serialize(new
            {
                FirstOperationId = firstOperation, ExceptionType = error.GetType().FullName,
                Issue = error is DocumentSaveOperationException save ? save.Issue.ToString() : null,
                error.Message, error.StackTrace, InnerExceptionType = error.InnerException?.GetType().FullName,
                Scope = "PrivateSyntheticFixtureDiagnostic", NoAutomaticDiscard = true
            }, Native65Runtime.Json));
        }
        catch { /* An evidence-write failure must not replace the original workflow exception. */ }
    }

    private static void RequireNative65EditorBaseline(Native65EditorManifest manifest, DocumentMergeFacts actual)
    {
        Check(manifest.ExpectedProperties!.HasSameRevision(actual.Properties) && actual.Properties.ActorId == 4 &&
            actual.Images.OrderBy(image => image.ImageId).SequenceEqual(manifest.ExpectedImages.OrderBy(image => image.ImageId)),
            "Native65Editor:ExactManifestDocumentAndAllImageBaselines");
    }

    private static string Native65OwnedCanonicalPath(DocumentImageMetadata image)
    {
        string path = ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, image.ImageId, image.Format);
        if (!Path.GetFullPath(path).StartsWith(Native65Runtime.ArchiveRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            throw new InvalidDataException("The exact owned fixture canonical file is missing.");
        for (FileSystemInfo? item = new FileInfo(path); item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Fixture canonical paths cannot contain reparse points.");
            if (item.FullName.Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase)) break;
        }
        return path;
    }

    private static async Task Native65RequireOwnedLocationsAsync(IArchiveLocationProvider locations, DocumentReadContext context,
        IEnumerable<DocumentImageMetadata> images, CancellationToken token)
    {
        foreach (var image in images)
        {
            var actual = await locations.ReadAsync(context, image.DocumentId, image.ImageId, token);
            Check(actual is { Count: 1 } && actual[0].ArchiveId == 1 && Path.IsPathFullyQualified(actual[0].Root) &&
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(actual[0].Root)).Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase),
                "Native65Editor:ExactOwnedArchiveMembershipBeforeSourceRead" + image.ImageId);
        }
    }

    private static void RequireNative65EditorCanonicalHashes(Native65EditorManifest manifest, IEnumerable<DocumentImageMetadata> images)
    {
        foreach (var image in images)
            Check(manifest.ExpectedCanonicalHashes.TryGetValue(image.ImageId, out string? expected) &&
                Native65Runtime.Hash(Native65OwnedCanonicalPath(image)).Equals(expected, StringComparison.OrdinalIgnoreCase),
                "Native65Editor:ExactPreDispatchCanonicalImage" + image.ImageId);
    }

    private static void RequireNative65UnchangedOtherImages(Native65EditorManifest manifest, DocumentMergeFacts actual, int[] changed)
    {
        foreach (var original in manifest.ExpectedImages.Where(image => !changed.Contains(image.ImageId)))
            Check(actual.Images.SingleOrDefault(image => image.ImageId == original.ImageId) == original &&
                Native65Runtime.Hash(Native65OwnedCanonicalPath(original)).Equals(manifest.ExpectedCanonicalHashes[original.ImageId], StringComparison.OrdinalIgnoreCase),
                "Native65Editor:UnrelatedMetadataAndCanonicalBytesPreserved" + original.ImageId);
    }

    private static async Task<DocumentSaveJournalEntry> Native65RequireCompletedAsync(Native65Runtime runtime, Guid operation,
        DocumentSaveResult result, CancellationToken token)
    {
        var entry = await runtime.Journal.ReadAsync(operation, token) ?? throw new InvalidDataException("Missing exact native operation journal.");
        DocumentSaveJournalRules.Validate(entry);
        Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive &&
            entry.Identities == result.Identities && entry.Artifact is not null && entry.Completed == entry.Required &&
            !entry.CleanupPending && !result.CleanupRequired && result.FollowUpIssues.IsEmpty,
            "Native65Editor:DurableExactNativeCompletedReceipt" + operation.ToString("N"));
        return entry;
    }

    private static void Native65WriteReceipt(string label, DocumentSaveResult result) =>
        File.WriteAllText(Path.Combine(root, "native65-editor-" + label + ".json"), JsonSerializer.Serialize(result, Native65Runtime.Json));

    private static string[] Native65PdfTextHashes(string path)
    {
        using var pdf = PdfDocument.Open(path);
        return pdf.GetPages().Select(page => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(page.Text)))).ToArray();
    }

    private static async Task<PageFrame> Native65EditorDirectPdfAsync(string path, int page, int pages, int turns, CancellationToken token)
    {
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(type, Instance, null, [worker, NullLogger.Instance], null)!;
        try
        {
            var request = new DocView.Imaging.Contracts.PageRequest(path, page, 800, 800, turns, ExpectedPages: pages);
            return await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport, [request, token])!;
        }
        finally { await (ValueTask)type.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
    }

    private static async Task Native65EditorReopenAsync(Native65Runtime runtime, DocumentReadContext context, DocumentImageMetadata image,
        DocumentSaveJournalEntry receipt, PageFrame[] expected, int[] originalIndices, string[] sourceText, CancellationToken token)
    {
        string canonical = Native65OwnedCanonicalPath(image);
        await Native65RequireOwnedLocationsAsync(runtime.ContentReader, context, [image], token);
        Check(image.Pages == expected.Length && receipt.Artifact!.Pages == expected.Length &&
            image.Bytes == receipt.Artifact.Bytes && new FileInfo(canonical).Length == receipt.Artifact.Bytes &&
            Native65Runtime.Hash(canonical).Equals(receipt.Artifact.Sha256, StringComparison.OrdinalIgnoreCase),
            "Native65Editor:CanonicalBytesMatchIndependentlyConfirmedArtifact" + image.ImageId);
        Check(Native65PdfTextHashes(canonical).SequenceEqual(originalIndices.Select(index => sourceText[index])),
            "Native65Editor:PhysicalPdfTextAndPageOrderPreserved" + image.ImageId);
        runtime.Content.InvalidateDisplay(context, image.DocumentId, "NativeEditorFixtureExplicitReopen", image.ImageId);
        using var retained = runtime.Content.RetainDisplayImage(context, image);
        await runtime.Content.PrepareThumbnailsAsync(context, image, token);
        int commands = runtime.Telemetry.CommandCount;
        for (int page = 0; page < expected.Length; page++)
        {
            var actual = await runtime.Content.RenderAsync(context, image, page, 800, 800, 0, token);
            Check(actual.Width == expected[page].Width && actual.Height == expected[page].Height && actual.Pixels.SequenceEqual(expected[page].Pixels),
                $"Native65Editor:OrdinaryReopenExactNativePagePixelsGeometryAndRotation{image.ImageId}-{page + 1}");
            renderings.Add(new { Case = "Native65Editor", image.ImageId, Page = page + 1, OriginalPage = originalIndices[page] + 1,
                actual.Width, actual.Height, Sha256 = Convert.ToHexString(SHA256.HashData(actual.Pixels)) });
        }
        Check(commands == runtime.Telemetry.CommandCount, "Native65Editor:OrdinaryPageRenderingSql0AfterAdmission" + image.ImageId);
    }
}
