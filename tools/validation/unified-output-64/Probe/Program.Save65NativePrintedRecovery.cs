using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

internal sealed record Native65PrintedRecoveryManifest
{
    public int SchemaVersion { get; init; }
    public string EvidenceManifestPath { get; init; } = "";
    public bool ApprovePropertiesAndPersons { get; init; }

    internal static Native65PrintedRecoveryManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384)
            throw new InvalidDataException("Explicit bounded recovery manifest required.");
        var value = JsonSerializer.Deserialize<Native65PrintedRecoveryManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false })
            ?? throw new InvalidDataException("Missing recovery manifest.");
        if (value.SchemaVersion != 1 || !Path.IsPathFullyQualified(value.EvidenceManifestPath))
            throw new InvalidDataException("Recovery requires the explicit absolute after-state evidence manifest.");
        return value;
    }
}

internal sealed partial class Native65Runtime
{
    // Existing operation only: deliberately does not call OpenAsync's fresh-operation/prior-image fence.
    internal static async Task<Native65Runtime> OpenPrintedRecoveryAsync(Native65VerifyManifest evidence,
        string worker, string receipts, CancellationToken token)
    {
        if (Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "DocViewTiffBackend").Value != "Native")
            throw new InvalidDataException("Recovery requires the actual Native build.");
        string bound = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        RequireWorkerBinding(worker, bound);
        var telemetry = new Native65Telemetry();
        await OpenReadOnlyPortAsync(evidence.Target, telemetry, token); // Stand/environment admission precedes composition.
        var runtime = await ComposeAsync(evidence.Target, (database, ct) => GuardAsync(database, evidence.Target, ct),
            telemetry, bound, receipts, token);
        try { await runtime.RequirePrintedRecoveryStateAsync(evidence, token); return runtime; }
        catch { await runtime.DisposeAsync(); throw; }
    }

    internal async Task<DocumentSaveJournalEntry> RequirePrintedRecoveryStateAsync(Native65VerifyManifest evidence, CancellationToken token)
    {
        await VerifyEnvironmentAsync(token);
        var target = evidence.Target;
        var origin = new DocumentNodeContext(target.DocumentId);
        var before = await Properties.ReadAsync(origin, target.DocumentId, token);
        var content = await ContentReader.ReadAsync(origin, target.DocumentId, token);
        var after = await Properties.ReadAsync(origin, target.DocumentId, token);
        if (before is null || after is null || content is null || !before.HasSameRevision(after) || after.ActorId != 4 ||
            after.AllowedFields != DocumentPropertyFields.All || !after.Signatures.IsEmpty ||
            after.Values.TypeId != target.DocumentTypeId || after.Values.Description != target.ExpectedDescription ||
            content.MainImageId != evidence.MainImageId ||
            !content.Images.Select(image => image.ImageId).Order().SequenceEqual(evidence.AllImageIds.Order()) ||
            !content.Images.Where(image => image.PrintedFormId == target.PrintedFormId).Select(image => image.ImageId).Order()
                .SequenceEqual(evidence.PrintedImageIds.Order()) || content.Images.Any(image => target.ExpectedPriorPrintedImageIds.Contains(image.ImageId)))
            throw new InvalidDataException("Original operation recovery after-state changed.");
        var image = content.Images.Single(image => image.ImageId == evidence.SavedImageId);
        string canonical = ArchiveImagePath.Resolve(ArchiveRoot, image.ImageId, image.Format);
        var copies = await ((IArchiveLocationProvider)ContentReader).ReadAsync(origin, target.DocumentId, image.ImageId, token);
        if (image.Pages != evidence.Pages || image.Bytes != evidence.Bytes || new FileInfo(canonical).Length != evidence.Bytes ||
            Hash(canonical) != evidence.CanonicalSha256 || copies is null || copies.Count(copy => copy.ArchiveId == 1 &&
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root)).Equals(ArchiveRoot, StringComparison.OrdinalIgnoreCase)) != 1)
            throw new InvalidDataException("Recovery canonical bytes/archive membership changed.");
        var entry = await Journal.ReadAsync(target.OperationId, token) ?? throw new InvalidDataException("Original journal required.");
        DocumentSaveJournalRules.Validate(entry);
        if (entry.OperationId != target.OperationId || entry.ActorId != 4 || entry.Backend != DocumentSaveBackend.NativeArchive ||
            entry.Mode != DocumentSaveMode.PrintedForm || entry.ArchiveId != 1 || entry.TargetDocumentId != target.DocumentId ||
            entry.Identities != new DocumentSaveIdentities(target.DocumentId, evidence.SavedImageId) ||
            entry.ExpectedImage.PrintedFormId != target.PrintedFormId ||
            !entry.ReplacedPrintedImageIds.SequenceEqual(target.ExpectedPriorPrintedImageIds.Order()) ||
            entry.Required != DocumentSaveRequiredSteps.PropertiesAndPersons || entry.Artifact is null ||
            entry.Artifact.Pages != evidence.Pages || entry.Artifact.Bytes != evidence.Bytes || entry.Artifact.Sha256 != evidence.CanonicalSha256)
            throw new InvalidDataException("Recovery does not match the exact original durable printed intent.");
        return entry;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativePrintedRecoveryAsync(string manifestPath)
    {
        var manifest = Native65PrintedRecoveryManifest.Read(manifestPath);
        var evidence = Native65VerifyManifest.Read(manifest.EvidenceManifestPath);
        // This diagnostic is deliberately bound to the one already accepted, uncertain operation.
        if (evidence.Target.OperationId != Guid.Parse("6311bec8-5f0d-4f45-a88c-9fb313dbe696") ||
            evidence.Target.DocumentId != 37318 || evidence.Target.PrintedFormId != 65065 || evidence.MainImageId != 429 ||
            evidence.SavedImageId != 431 || !evidence.Target.ExpectedPriorPrintedImageIds.SequenceEqual([430]) ||
            !evidence.AllImageIds.Order().SequenceEqual([429, 431]) || evidence.Pages != 2 || evidence.Bytes != 2536 ||
            evidence.CanonicalSha256 != "ABEB8A75EB55273186C42326A2524B0CAA42B20BDC01AA155A157375C1E63325")
            throw new InvalidDataException("Only the exact existing printed operation is authorized by this helper.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        await using var runtime = await Native65Runtime.OpenPrintedRecoveryAsync(evidence, worker, root, token);
        var observed = await runtime.Saves.RecoverAsync(evidence.Target.OperationId, token);
        File.WriteAllText(Path.Combine(root, "native65-original-recovery-probe.json"), JsonSerializer.Serialize(observed, Native65Runtime.Json));
        Check(runtime.Telemetry.ImageDispatches == 0, "Save65NativeRecovery:ReadonlyProbeNeverResubmitsImage");
        if (manifest.ApprovePropertiesAndPersons && !observed.IsComplete)
        {
            var approval = await runtime.Saves.ReadCompletionAsync(evidence.Target.OperationId, token);
            if (approval.Missing != DocumentSaveRequiredSteps.PropertiesAndPersons || !approval.RequiredConfirmations.IsEmpty)
                throw new InvalidDataException("Only original missing PropertiesAndPersons without extra warnings may be approved.");
            var owner = new Window { Title = "A65 original printed recovery", Width = 500, Height = 180 };
            owner.Show(); Interlocked.Exchange(ref native65UiShown, 1);
            try
            {
                var pending = (Task<bool>)runtime.Desktop.GetType().GetMethod("ShowRecoveryAsync", Instance)!.Invoke(runtime.Desktop, [owner, token])!;
                var picker = await WaitNative65WindowAsync("Save.Native.RecoveryPicker", pending, token);
                var choice = Visuals(picker).OfType<ComboBox>().Single();
                choice.SelectedItem = choice.Items.Cast<object>().Single(item =>
                    item.GetType().GetProperty("Entry", Instance)!.GetValue(item) is DocumentSaveJournalEntry entry && entry.OperationId == evidence.Target.OperationId);
                await Click(picker, "Save.Native.RecoveryPicker.Accept");
                var review = await WaitNative65WindowAsync("Save.Recovery.Window", pending, token);
                var refresh = Find<Button>(review, "Save.Recovery.Refresh");
                while (!refresh.IsEnabled) { token.ThrowIfCancellationRequested(); await Task.Delay(25, token); }
                await Click(review, "Save.Recovery.Refresh");
                var proceed = Find<Button>(review, "Save.Recovery.Continue");
                while (!proceed.IsEnabled) { token.ThrowIfCancellationRequested(); await Task.Delay(25, token); }
                await Click(review, "Save.Recovery.Continue");
                var confirm = await WaitNative65WindowAsync("Save.Completion.Window", pending, token);
                var model = (DocView.Presentation.Core.DocumentSaveCompletionViewModel)review.GetType().GetField("model", Instance)!.GetValue(review)!;
                if (model.OperationId != evidence.Target.OperationId || model.Review is not { } currentReview ||
                    currentReview.Missing != DocumentSaveRequiredSteps.PropertiesAndPersons ||
                    currentReview.Content.Identities != new DocumentSaveIdentities(evidence.Target.DocumentId, evidence.SavedImageId) ||
                    !currentReview.RequiredConfirmations.IsEmpty)
                    throw new InvalidDataException("Actual approval UI no longer represents the exact original missing group.");
                Capture(confirm, "native65-original-required-completion-approval");
                await Click(confirm, "Save.Completion.Accept");
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = await runtime.Journal.ReadAsync(evidence.Target.OperationId, token);
                    if (entry?.Phase == DocumentSavePhase.Completed) break;
                    await Task.Delay(25, token);
                }
                await Click(review, "Save.Recovery.Close"); await pending;
            }
            finally { owner.Close(); }
        }
        var final = await runtime.RequirePrintedRecoveryStateAsync(evidence, token);
        Check(runtime.Telemetry.ImageDispatches == 0, "Save65NativeRecovery:OriginalOperationOnlyZeroImageRpc");
        Check(manifest.ApprovePropertiesAndPersons ? final.Phase == DocumentSavePhase.Completed && final.Completed == final.Required :
            final.Phase is DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Completed,
            "Save65NativeRecovery:ExactDurableObservedOutcome");
        File.WriteAllText(Path.Combine(root, "native65-original-recovery-journal.json"), JsonSerializer.Serialize(final, Native65Runtime.Json));
        File.WriteAllText(Path.Combine(root, "native65-sql-observations.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
    }
}
