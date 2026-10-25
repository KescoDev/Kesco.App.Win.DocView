using System.Collections;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed record Native65ExistingRemainderReviewManifest
{
    public int SchemaVersion { get; init; }
    public Native65Manifest Target { get; init; } = new();
    public Guid ExistingFirstOperationId { get; init; }
    public int ExpectedFirstSavedImageId { get; init; }
    public int ExpectedSourceImageId { get; init; }
    public string ExpectedSourceCanonicalSha256 { get; init; } = "";
    public int[] ExpectedAllImageIds { get; init; } = [];
    public Dictionary<int, string> ExpectedUnchangedCanonicalHashes { get; init; } = [];
    public bool SubmitSecondAfterReview { get; init; }
    public string ContinuationPolicy { get; init; } = "";
    public string OriginalFirstManifestPath { get; init; } = "";
    public string OriginalFirstManifestSha256 { get; init; } = "";

    internal static Native65ExistingRemainderReviewManifest Read(string path, bool submitSecond)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 32768)
            throw new InvalidDataException("Exact bounded existing-first readonly remainder manifest required.");
        var value = JsonSerializer.Deserialize<Native65ExistingRemainderReviewManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing existing-first readonly manifest.");
        value.Target.Validate(requireNativeWritesApproval: submitSecond);
        static bool Hash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        if (value.SchemaVersion != 1 || value.SubmitSecondAfterReview != submitSecond || value.Target.NativeWritesApproved != submitSecond || value.Target.Action != "ReplaceLiveOwnerRemainder" ||
            value.ExistingFirstOperationId == Guid.Empty || value.ExistingFirstOperationId == value.Target.OperationId ||
            value.ExpectedFirstSavedImageId <= 0 || value.ExpectedSourceImageId <= 0 || value.ExpectedSourceImageId == value.ExpectedFirstSavedImageId ||
            !Hash(value.ExpectedSourceCanonicalSha256) || value.ExpectedAllImageIds is null || value.ExpectedAllImageIds.Length is < 2 or > 16 ||
            value.ExpectedAllImageIds.Distinct().Count() != value.ExpectedAllImageIds.Length ||
            !value.ExpectedAllImageIds.Contains(value.ExpectedSourceImageId) || !value.ExpectedAllImageIds.Contains(value.ExpectedFirstSavedImageId) ||
            value.ExpectedUnchangedCanonicalHashes is null || value.ExpectedUnchangedCanonicalHashes.Count != value.ExpectedAllImageIds.Length - 1 ||
            value.ExpectedAllImageIds.Where(id => id != value.ExpectedFirstSavedImageId)
                .Any(id => !value.ExpectedUnchangedCanonicalHashes.TryGetValue(id, out string? hash) || !Hash(hash)) ||
            !value.ExpectedUnchangedCanonicalHashes[value.ExpectedSourceImageId].Equals(value.ExpectedSourceCanonicalSha256, StringComparison.OrdinalIgnoreCase) ||
            (submitSecond ? value.ContinuationPolicy != "ExactlyOneGeneratedByExistingRemainderOwner" ||
                !Path.IsPathFullyQualified(value.OriginalFirstManifestPath) || !File.Exists(value.OriginalFirstManifestPath) ||
                !Hash(value.OriginalFirstManifestSha256) || !Native65Runtime.Hash(value.OriginalFirstManifestPath).Equals(value.OriginalFirstManifestSha256, StringComparison.OrdinalIgnoreCase)
                : value.ContinuationPolicy.Length != 0 || value.OriginalFirstManifestPath.Length != 0 || value.OriginalFirstManifestSha256.Length != 0))
            throw new InvalidDataException("Readonly remainder review must bind one existing completed first save and exact unchanged sources.");
        return value;
    }
}

internal static partial class Program
{
    private static Task RunSave65NativeRemainderReviewAsync(string manifestPath) => RunSave65ExistingRemainderAsync(manifestPath, submitSecond: false);
    private static Task RunSave65NativeRemainderResumeAsync(string manifestPath) => RunSave65ExistingRemainderAsync(manifestPath, submitSecond: true);

    // Readonly and write entry points enforce opposite approval flags. Neither entry ever resubmits
    // the first operation or opens a substitute editor owner; only the existing remainder producer may submit second.
    private static async Task RunSave65ExistingRemainderAsync(string manifestPath, bool submitSecond)
    {
        var manifest = Native65ExistingRemainderReviewManifest.Read(manifestPath, submitSecond);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        var runtime = submitSecond
            ? await Native65Runtime.OpenAsync(manifest.Target, worker, root, token)
            : await Native65Runtime.OpenExistingRemainderReadOnlyAsync(manifest.Target, worker, root, token);
        Exception? originalFailure = null;
        try
        {
            var target = await runtime.RequireFreshTargetAsync(token);
            Check(target.Images.Select(image => image.ImageId).Order().SequenceEqual(manifest.ExpectedAllImageIds.Order()),
                "Native65RemainderReview:ExactExistingImageSetBeforeAnyReview");
            await Native65RequireOwnedLocationsAsync(runtime.ContentReader, target.Origin, target.Images, token);
            foreach (var image in target.Images.Where(image => image.ImageId != manifest.ExpectedFirstSavedImageId))
                Check(Native65Runtime.Hash(Native65OwnedCanonicalPath(image)).Equals(manifest.ExpectedUnchangedCanonicalHashes[image.ImageId], StringComparison.OrdinalIgnoreCase),
                    "Native65RemainderReview:UnchangedCanonicalBaseline" + image.ImageId);
            var first = await runtime.Journal.ReadAsync(manifest.ExistingFirstOperationId, token)
                ?? throw new InvalidDataException("The exact first operation does not exist.");
            DocumentSaveJournalRules.Validate(first);
            Check(first.Backend == DocumentSaveBackend.NativeArchive && first.Phase == DocumentSavePhase.Completed &&
                first.ActorId == 4 && first.Mode == DocumentSaveMode.NewImage && first.Identities == new DocumentSaveIdentities(manifest.Target.DocumentId, manifest.ExpectedFirstSavedImageId) &&
                first.Artifact is not null && first.Completed == first.Required && !first.CleanupPending,
                "Native65RemainderReview:ExistingFirstDurableCompletedNeverResubmitted");
            var saved = target.Images.Single(image => image.ImageId == manifest.ExpectedFirstSavedImageId);
            string firstCanonical = Native65OwnedCanonicalPath(saved);
            Check(Native65Runtime.Hash(firstCanonical).Equals(first.Artifact!.Sha256, StringComparison.OrdinalIgnoreCase) &&
                new FileInfo(firstCanonical).Length == first.Artifact.Bytes && saved.Bytes == first.Artifact.Bytes && saved.Pages == first.Artifact.Pages,
                "Native65RemainderReview:ExistingFirstCanonicalMatchesItsOriginalReceipt");
            var remainder = await runtime.Remainders.ReadConfirmedAsync(first.OperationId, token);
            Check(remainder.Source.Baseline.Image.ImageId == manifest.ExpectedSourceImageId && remainder.Source.Baseline.Image.DocumentId == manifest.Target.DocumentId &&
                target.Images.Single(image => image.ImageId == manifest.ExpectedSourceImageId) == remainder.Source.Baseline.Image,
                "Native65RemainderReview:RestoredOriginalSourceIdentityAndPhysicalBaselineUnchanged");
            Native65EditorManifest? original = null;
            int[]? remainingIndices = null;
            DocView.Imaging.Contracts.PageFrame[]? expectedFrames = null;
            string[]? originalText = null;
            if (submitSecond)
            {
                original = Native65EditorManifest.Read(manifest.OriginalFirstManifestPath);
                Check(original.Target.OperationId == first.OperationId && original.Target.Action == "ReplaceLiveOwnerRemainder" &&
                    original.ExpectedSource == remainder.Source.Baseline.Image && original.Target.DocumentId == manifest.Target.DocumentId &&
                    original.ExpectedCanonicalHashes[manifest.ExpectedSourceImageId].Equals(manifest.ExpectedSourceCanonicalSha256, StringComparison.OrdinalIgnoreCase),
                    "Native65RemainderResume:ExactOriginalFirstManifestAndSourceGoldenBound");
                string sourcePath = Native65OwnedCanonicalPath(remainder.Source.Baseline.Image);
                originalText = Native65PdfTextHashes(sourcePath);
                Check(originalText.SequenceEqual(original.ExpectedPageTextHashes, StringComparer.OrdinalIgnoreCase),
                    "Native65RemainderResume:OriginalSourceTextStillMatchesPreFirstGolden");
                remainingIndices = Enumerable.Range(0, original.ExpectedSource!.Pages).Where(index => index != original.SelectedPageNumber - 1).ToArray();
                expectedFrames = new DocView.Imaging.Contracts.PageFrame[remainingIndices.Length];
                for (int index = 0; index < remainingIndices.Length; index++)
                    expectedFrames[index] = await Native65EditorDirectPdfAsync(sourcePath, remainingIndices[index], original.ExpectedSource.Pages, 0, token);
            }
            var access = new DocumentEditingAccessService(runtime.Properties, runtime.ContentReader, NullLogger<DocumentEditingAccessService>.Instance);
            var replacement = new DocumentSaveRemainderReplacement(target.Origin, runtime.Remainders, access,
                runtime.Boundary, runtime.Saves, runtime.Owners, runtime.ContentReader);
            try
            {
                var review = await replacement.ReviewAsync(first.OperationId, token);
                Check(!replacement.HasSubmitted(first.OperationId) && review.Request.OperationId != first.OperationId &&
                    review.Request.Source is PreparedRemainderDocumentSaveSource { NativeParameters: not null },
                    "Native65RemainderReview:NormalReviewWithoutSecondSubmitOrNewOwner");
                File.WriteAllText(Path.Combine(root, "native65-existing-remainder-review.json"), JsonSerializer.Serialize(new
                {
                    FirstOperationId = first.OperationId, ReviewOperationId = review.Request.OperationId,
                    SourceImageId = review.Request.Intent.ImageId, FirstSavedImageId = saved.ImageId,
                    review.ChangedRequisites, UseCustomName = review.Request.Intent.Properties.UseCustomName,
                    CurrentNameNonempty = !string.IsNullOrEmpty(review.Request.Intent.Properties.Values.Name),
                    SourceDraftId = review.Remainder.Source.DraftId, SourceRevision = review.Remainder.Source.GraphRevision,
                    NativeWritesApproved = submitSecond, FirstReplay = false, NewOwnerOpened = false, SecondSubmitted = false
                }, Native65Runtime.Json));
                if (submitSecond)
                {
                    if (review.Request.Source is not PreparedRemainderDocumentSaveSource captured || captured.Artifact.Pages != expectedFrames!.Length ||
                        review.Request.Intent.DocumentId != manifest.Target.DocumentId || review.Request.Intent.ImageId != manifest.ExpectedSourceImageId ||
                        await runtime.Journal.ReadAsync(review.Request.OperationId, token) is not null)
                        throw new InvalidDataException("The actual generated continuation does not match the approved original remainder.");
                    File.WriteAllText(Path.Combine(root, "native65-existing-remainder-accepted-continuation.json"), JsonSerializer.Serialize(new
                    {
                        FirstOperationId = first.OperationId, SecondOperationId = review.Request.OperationId,
                        captured.Artifact, captured.NativeParameters, SourceImageId = manifest.ExpectedSourceImageId,
                        ExpectedSurvivingOriginalPages = remainingIndices!.Select(index => index + 1).ToArray(),
                        manifest.ContinuationPolicy, NewOwnerOpened = false, FirstReplay = false
                    }, Native65Runtime.Json));
                    var result = await replacement.SubmitAsync(review, token);
                    Native65WriteReceipt("existing-remainder-result", result);
                    Check(result.IsComplete && result.Backend == DocumentSaveBackend.NativeArchive &&
                        result.Identities == new DocumentSaveIdentities(manifest.Target.DocumentId, manifest.ExpectedSourceImageId),
                        "Native65RemainderResume:ExactExistingSourceCompletedOneSecondOperation");
                    var second = await Native65RequireCompletedAsync(runtime, review.Request.OperationId, result, token);
                    var after = await runtime.RequireFreshTargetAsync(token);
                    Check(after.Images.Select(image => image.ImageId).Order().SequenceEqual(manifest.ExpectedAllImageIds.Order()) &&
                        after.Properties.Values == target.Properties.Values,
                        "Native65RemainderResume:ImageSetMainAndCurrentRequisitesPreserved");
                    foreach (var previous in target.Images.Where(image => image.ImageId != manifest.ExpectedSourceImageId))
                        Check(after.Images.Single(image => image.ImageId == previous.ImageId) == previous &&
                            Native65Runtime.Hash(Native65OwnedCanonicalPath(previous)).Equals(previous.ImageId == saved.ImageId ? first.Artifact.Sha256 :
                                manifest.ExpectedUnchangedCanonicalHashes[previous.ImageId], StringComparison.OrdinalIgnoreCase),
                            "Native65RemainderResume:ExistingFirstAndUnrelatedCanonicalPreserved" + previous.ImageId);
                    var sourceAfter = after.Images.Single(image => image.ImageId == manifest.ExpectedSourceImageId);
                    await Native65EditorReopenAsync(runtime, target.Origin, sourceAfter, second, expectedFrames!, remainingIndices!, originalText!, token);
                    var recovered = await replacement.RecoverAsync(first.OperationId, token);
                    Check(recovered.IsComplete && recovered.OperationId == result.OperationId && recovered.Identities == result.Identities &&
                        runtime.Telemetry.ImageDispatches == 1,
                        "Native65RemainderResume:OneSecondRpcAndReadonlyRecoveryNoFirstReplay");
                    await runtime.Remainders.DiscardAsync(first.OperationId, token); // Only the now-confirmed private companion is released.
                    outputs.Add(new { Case = "Save65NativeRemainderResume", FirstOperationId = first.OperationId, FirstSavedImageId = saved.ImageId,
                        SecondOperationId = result.OperationId, result.Identities, MainImageId = after.MainImageId,
                        sourceAfter.Pages, sourceAfter.Bytes, CanonicalSha256 = Native65Runtime.Hash(Native65OwnedCanonicalPath(sourceAfter)),
                        OriginalSurvivingPages = remainingIndices!.Select(index => index + 1).ToArray(),
                        NativeImageRpcs = runtime.Telemetry.ImageDispatches, FirstReplayed = false, NewOwnerOpened = false, LiveOriginalOwnerAcceptance = "SeparateGate" });
                }
            }
            catch (Exception reviewError)
            {
                Native65RecordFailure("existing-remainder-original-failure", reviewError, manifest.ExistingFirstOperationId);
                try
                {
                // Read the request created by the actual owner for diagnostics only; do not replace its
                // operation ID, requisites, source, confirmations or private durable capture.
                var slots = (IDictionary)typeof(DocumentSaveRemainders).GetField("slots", Instance)!.GetValue(runtime.Remainders)!;
                var slot = slots[first.OperationId];
                if (slot?.GetType().GetProperty("ReplacementRequest", Instance)!.GetValue(slot) is DocumentSaveRequest request)
                {
                    var admitted = await runtime.Boundary.CheckAsync(request, token);
                    var facts = await new SqlDocumentCreationFactsReader(runtime.DatabasePort).ReadAsync(4, request.Intent.Properties, token);
                    var normalized = facts is null ? null : DocumentCreationRules.Review(request.Intent.Properties, facts, DateOnly.FromDateTime(DateTime.Now));
                    File.WriteAllText(Path.Combine(root, "native65-existing-remainder-admission-diagnostic.json"), JsonSerializer.Serialize(new
                    {
                        FirstOperationId = first.OperationId, ReviewOperationId = request.OperationId,
                        AdmissionIssue = admitted.Issue.ToString(), CheckIssue = admitted.Check(request).ToString(),
                        RequiredConfirmations = admitted.RequiredConfirmations.Select(issue => issue.ToString()).ToArray(),
                        request.Intent.Properties.UseCustomName, CurrentNameNonempty = !string.IsNullOrEmpty(request.Intent.Properties.Values.Name),
                        CandidateValuesUnchanged = normalized?.Candidate.Values == request.Intent.Properties.Values,
                        CandidateNameWouldChange = normalized is not null && normalized.Candidate.Values.Name != request.Intent.Properties.Values.Name,
                        NativeWrites = runtime.Telemetry.ImageDispatches != 0, FirstReplay = false, SecondSubmitted = replacement.HasSubmitted(first.OperationId)
                    }, Native65Runtime.Json));
                }
                }
                catch (Exception diagnosticError)
                { Native65RecordFailure("existing-remainder-secondary-diagnostic-failure", diagnosticError, manifest.ExistingFirstOperationId); }
                throw;
            }
            Check(runtime.Telemetry.ImageDispatches == (submitSecond ? 1 : 0) && DatabaseActivity.ActiveCount == 0,
                submitSecond ? "Native65RemainderResume:ExactlyOneSecondRpcNoFirstReplayAndActiveCount0" : "Native65RemainderReview:ZeroImageRpcNoFirstReplayAndActiveCount0");
        }
        catch (Exception error)
        {
            originalFailure = error; Native65RecordFailure("existing-remainder-original-failure", error, manifest.ExistingFirstOperationId); throw;
        }
        finally
        {
            File.WriteAllText(Path.Combine(root, "native65-existing-remainder-sql-observations.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
            try { await runtime.DisposeAsync(); }
            catch (Exception cleanup)
            { Native65RecordFailure("existing-remainder-cleanup-failure", cleanup, manifest.ExistingFirstOperationId); if (originalFailure is null) throw; }
        }
    }
}
