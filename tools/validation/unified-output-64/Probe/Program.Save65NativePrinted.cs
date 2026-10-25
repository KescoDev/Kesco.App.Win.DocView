using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    // Root wires this explicit suite only after reviewing its manifest and native stand approval.
    // It never invokes a printer or invents profile/spooler/job completion evidence.
    private static async Task RunSave65NativePrintedAsync(string manifestPath)
    {
        var manifest = Native65Manifest.Read(manifestPath);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        string callbackName = UdcPendingJob.CreateFileName(manifest.OperationId, manifest.DocumentId, manifest.PrintedFormId);
        string input = Path.Combine(root, callbackName);
        if (File.Exists(input)) throw new InvalidDataException("Use a new output directory and an explicit unused callback operation.");
        FixtureCorpus.WriteTiff(input, 64, 96, manifest.CallbackPages);
        string originalHash = Hash(input);
        File.WriteAllText(Path.Combine(root, "native65-fixture-admission.json"), JsonSerializer.Serialize(new
        {
            Manifest = manifest, ProcessId = Environment.ProcessId, Input = input, OriginalHash = originalHash, Admission = "AuthoredSyntheticCompletedCallback",
            PrinterDispatch = false, HardwareProfile = "NOT_RUN", SpoolerJob = "NOT_RUN", FileUdcJobStore = "NOT_USED",
            NativeComponentSubstitution = false, SqlSubstitution = false,
            Scope = "Actual HeldUdc factory / ordinary native review UI / UdcReturnWorkflow / native coordinator / original SQL-master-COM-file"
        }, Native65Runtime.Json));
        await using var runtime = await Native65Runtime.OpenAsync(manifest, worker, root, token);
        var before = await runtime.RequireFreshTargetAsync(token);
        var prior = before.Images.Where(image => image.PrintedFormId == manifest.PrintedFormId).ToArray();
        var unaffected = before.Images.Where(image => image.PrintedFormId != manifest.PrintedFormId).OrderBy(image => image.ImageId).ToArray();
        if (!unaffected.Any(image => image.ImageId == manifest.ExpectedMainImageId))
            throw new InvalidDataException("Fixture requires an unaffected ordinary main image.");
        var unaffectedHashes = unaffected.ToDictionary(image => image.ImageId,
            image => Hash(ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, image.ImageId, image.Format)));
        var owner = new Window { Title = "A65 native printed callback fixture", Width = 500, Height = 220,
            Content = new TextBlock { Text = "Synthetic callback admission. Actual native archive review and save.", Margin = new Thickness(12) } };
        owner.Show();
        Interlocked.Exchange(ref native65UiShown, 1);
        DocumentSaveRequest? captured = null;
        byte[] identity = SHA256.HashData(Encoding.UTF8.GetBytes(manifest.OperationId.ToString("N") + ":" + originalHash));
        var callback = new UdcReturnRequest(manifest.OperationId, 4, new Guid(identity.AsSpan(0, 16)), callbackName,
            manifest.DocumentId, manifest.PrintedFormId, manifest.CallbackPages);
        CryptographicOperations.ZeroMemory(identity);
        using var original = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var factory = new HeldUdcSaveRequestFactory(runtime.Artifacts, callback, original, DocumentSaveBackend.NativeArchive,
            async (actual, source, ct) =>
            {
                await runtime.RequireFreshTargetAsync(ct);
                var reviewed = await runtime.ReviewAsync(owner, actual, source, ct);
                if (reviewed is null) return null;
                reviewed.Validate();
                if (reviewed.OperationId != manifest.OperationId || reviewed.ActorId != 4 || reviewed.Source != source ||
                    reviewed.Intent.Mode != DocumentSaveMode.PrintedForm || reviewed.Intent.DocumentId != manifest.DocumentId ||
                    reviewed.Intent.ArchiveId != 1 || reviewed.Intent.PrintedFormId != manifest.PrintedFormId || reviewed.Intent.MakeMain ||
                    reviewed.Intent.OriginalStorageId is not null || reviewed.Intent.Properties.Values.Description != manifest.ExpectedDescription ||
                    reviewed.Intent.Properties.Values.TypeId != manifest.DocumentTypeId || reviewed.PostSave is not null ||
                    reviewed.Confirmations.Any(warning => warning != DocumentPropertyIssue.SinglePerson || !manifest.ApproveSinglePerson) ||
                    reviewed.Fax is not null || !reviewed.Links.IsEmpty || reviewed.Selection.RetainPageRemainder)
                    throw new InvalidDataException("Reviewed native request differs from the exact approved fixture.");
                var expectedInventory = prior.Select(image => image.ImageId).Order().ToArray();
                if (prior.Length == 0 ? reviewed.PrintedReplacementInventory is not null :
                    reviewed.PrintedReplacementInventory is not { } inventory || inventory.MainImageId != before.MainImageId ||
                    !inventory.Images.OrderBy(image => image.ImageId).SequenceEqual(prior.OrderBy(image => image.ImageId)))
                    throw new InvalidDataException("Actual UI request lacks the reviewed complete prior form inventory.");
                await runtime.RequireFreshTargetAsync(ct); // Last helper fence before releasing the normal producer to the coordinator.
                captured = reviewed;
                File.WriteAllText(Path.Combine(root, "native65-reviewed-request.json"), JsonSerializer.Serialize(new
                { reviewed.OperationId, reviewed.ActorId, reviewed.Intent.Mode, reviewed.Intent.DocumentId, reviewed.Intent.PrintedFormId,
                    reviewed.Intent.ArchiveId, PriorImageIds = expectedInventory, MainImageId = before.MainImageId,
                    Confirmations = reviewed.Confirmations.Select(value => value.ToString()).ToArray(),
                    Source = "ActualHeldUdcRegisteredImmutableSnapshot", Backend = "NativeArchive", HardwareAdmission = "SyntheticFixtureOnly" }, Native65Runtime.Json));
                return reviewed;
            }, NullLogger<HeldUdcSaveRequestFactory>.Instance);
        await using var returned = new UdcReturnWorkflow(factory, runtime.Saves);
        Task? driver = null;
        try
        {
            int dispatchesBefore = runtime.Telemetry.ImageDispatches;
            Task<DocumentSaveResult> pending = returned.ReturnAsync(callback, token);
            driver = DriveNative65PrintedUiAsync(pending, runtime, manifest, prior.Length, token);
            var result = await pending;
            await driver;
            File.WriteAllText(Path.Combine(root, "native65-save-result.json"), JsonSerializer.Serialize(result, Native65Runtime.Json));
            Check(result.IsComplete && result.Backend == DocumentSaveBackend.NativeArchive && result.Identities is not null,
                "Save65NativePrinted:ActualNativeCompletedReceipt");
            Check(result.Identities!.DocumentId == manifest.DocumentId && !manifest.ExpectedPriorPrintedImageIds.Contains(result.Identities.ImageId),
                "Save65NativePrinted:OriginalDocumentAndNewPrintedImageIdentity");
            Check(captured is not null && runtime.Telemetry.ImageDispatches - dispatchesBefore == 1,
                "Save65NativePrinted:ExactlyOneOriginalImageRpc");
            Check(ReferenceEquals(pending, returned.ReturnAsync(callback, token)), "Save65NativePrinted:DuplicateCallbackSharesOriginalTask");
            var entry = await runtime.Journal.ReadAsync(manifest.OperationId, token) ?? throw new InvalidDataException("Missing completed native journal.");
            DocumentSaveJournalRules.Validate(entry);
            Check(entry.Phase == DocumentSavePhase.Completed && entry.Backend == DocumentSaveBackend.NativeArchive && entry.Artifact is not null &&
                entry.Identities == result.Identities && entry.ReplacedPrintedImageIds.SequenceEqual(manifest.ExpectedPriorPrintedImageIds.Order()),
                "Save65NativePrinted:DurableCompletedExactPriorSetAndArtifact");
            await runtime.VerifyEnvironmentAsync(token);
            var after = await runtime.ContentReader.ReadAsync(before.Origin, manifest.DocumentId, token) ?? throw new InvalidDataException("Missing ordinary native content.");
            var actualImage = after.Images.Single(image => image.ImageId == result.Identities.ImageId);
            Check(after.MainImageId == manifest.ExpectedMainImageId && after.Images.Count(image => image.PrintedFormId == manifest.PrintedFormId) == 1 &&
                actualImage.PrintedFormId == manifest.PrintedFormId && actualImage.Pages == manifest.CallbackPages && actualImage.Format == "TIF" &&
                !after.Images.Any(image => manifest.ExpectedPriorPrintedImageIds.Contains(image.ImageId)),
                "Save65NativePrinted:WholePriorSetRemovedAndOrdinaryMainPreserved");
            Check(after.Images.Where(image => image.PrintedFormId != manifest.PrintedFormId).OrderBy(image => image.ImageId).SequenceEqual(unaffected) &&
                unaffected.All(image => Hash(ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, image.ImageId, image.Format)) == unaffectedHashes[image.ImageId]),
                "Save65NativePrinted:UnaffectedImageMetadataAndCanonicalBytesPreserved");
            var locations = await ((IArchiveLocationProvider)runtime.ContentReader).ReadAsync(before.Origin, manifest.DocumentId, actualImage.ImageId, token);
            Check(locations?.Any(copy => copy.ArchiveId == 1 && Path.GetFullPath(copy.Root).TrimEnd('\\').Equals(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase)) == true,
                "Save65NativePrinted:ActualArchiveMembership");
            string canonical = ArchiveImagePath.Resolve(Native65Runtime.ArchiveRoot, actualImage.ImageId, actualImage.Format);
            Check(Hash(canonical) == entry.Artifact!.Sha256 && new FileInfo(canonical).Length == entry.Artifact.Bytes && actualImage.Bytes == entry.Artifact.Bytes,
                "Save65NativePrinted:ActualCanonicalFileMatchesPreparedPhysicalDigest");
            using var display = runtime.Content.RetainDisplayImage(before.Origin, actualImage);
            await runtime.Content.PrepareThumbnailsAsync(before.Origin, actualImage, token);
            using var registration = runtime.Artifacts.RegisterHeldImport(original, "TIF");
            await using var expected = await runtime.Artifacts.OpenImportAsync(registration.Selection, token);
            int sqlBeforePages = runtime.Telemetry.CommandCount;
            for (int index = 0; index < manifest.CallbackPages; index++)
            {
                var geometry = expected.NativePages[index];
                var page = new EditingPage(Guid.NewGuid(), expected.Id, index, geometry, new(0), geometry.Bounds);
                var expectedFrame = await runtime.Artifacts.RenderAsync(expected, page, null, new(), 96, 96, token);
                var actualFrame = await runtime.Content.RenderAsync(before.Origin, actualImage, index, 96, 96, 0, token);
                Check(actualFrame.Width == expectedFrame.Width && actualFrame.Height == expectedFrame.Height && actualFrame.Pixels.SequenceEqual(expectedFrame.Pixels),
                    $"Save65NativePrinted:OrdinaryNativeReopenPage{index + 1}ExactPixelsGeometryAndOrder");
            }
            Check(runtime.Telemetry.CommandCount == sqlBeforePages, "Save65NativePrinted:PageRenderingSql0AfterAdmission");
            Check(!Directory.Exists(Path.Combine(root, "pending-metadata-notices")) ||
                !Directory.EnumerateFiles(Path.Combine(root, "pending-metadata-notices"), "*.json").Any(),
                "Save65NativePrinted:NoMetadataMismatchAndNoSmtpConnector");
            var recovered = await runtime.Saves.RecoverAsync(manifest.OperationId, token);
            Check(recovered.IsComplete && recovered.Identities == result.Identities && runtime.Telemetry.ImageDispatches - dispatchesBefore == 1,
                "Save65NativePrinted:ReadonlyRecoveryWithoutRedispatch");
            Check(Hash(input) == originalHash && DatabaseActivity.ActiveCount == 0, "Save65NativePrinted:OriginalCallbackUnchangedAndActiveCount0");
            outputs.Add(new { Case = "Save65NativePrinted", manifest.Action, Admission = "AuthoredSyntheticCompletedCallback",
                ProcessId = Environment.ProcessId,
                ActualNativeSql = true, ActualOriginalMasterCom = true, HardwareProfile = "NOT_RUN", SpoolerJob = "NOT_RUN", PrinterDispatch = false,
                result.OperationId, result.Identities, PriorImageIds = manifest.ExpectedPriorPrintedImageIds, MainImageId = after.MainImageId,
                AllImageIds = after.Images.Select(image => image.ImageId).Order().ToArray(),
                PrintedImageIds = after.Images.Where(image => image.PrintedFormId == manifest.PrintedFormId).Select(image => image.ImageId).Order().ToArray(),
                actualImage.Pages, actualImage.Bytes, actualImage.Format,
                Canonical = canonical, CanonicalSha256 = Hash(canonical), OriginalCallbackPath = input, OriginalCallbackSha256 = originalHash });
        }
        finally
        {
            await deadline.CancelAsync();
            if (driver is not null) try { await driver; } catch { /* Original workflow/driver result remains authoritative. */ }
            File.WriteAllText(Path.Combine(root, "native65-sql-observations.json"), JsonSerializer.Serialize(runtime.Telemetry.Snapshot(), Native65Runtime.Json));
            foreach (Window window in System.Windows.Application.Current.Windows.Cast<Window>().Where(window => window.Owner == owner).ToArray())
                if (window.GetType().GetMethod("CloseOwnedAsync", Instance) is { } close) await (Task)close.Invoke(window, null)!;
                else window.Close();
            owner.Close();
        }
    }

    private static async Task DriveNative65PrintedUiAsync(Task owned, Native65Runtime runtime, Native65Manifest manifest, int priorCount, CancellationToken token)
    {
        var archive = await WaitNative65WindowAsync("Save.Native.Archive.Window", owned, token);
        var selection = Find<ComboBox>(archive, "Save.Native.Archive.Selection");
        selection.SelectedItem = selection.Items.Cast<object>().Single(item =>
            item.GetType().GetProperty("Archive", Instance)!.GetValue(item) is NativeDocumentSaveArchive { ArchiveId: 1 });
        Capture(archive, "native65-printed-archive");
        await Click(archive, "Save.Native.Archive.Accept");
        var review = await WaitNative65WindowAsync("Save.Rendition.Window", owned, token);
        var model = (DocView.Presentation.Core.DocumentRenditionSaveViewModel)review.GetType().GetField("model", Instance)!.GetValue(review)!;
        Check(model.Captured.Intent.DocumentId == manifest.DocumentId && model.Captured.Intent.PrintedFormId == manifest.PrintedFormId && !model.IsSimulator,
            "Save65NativePrinted:ActualNativeUiUsesOriginalCallbackDocumentAndForm");
        if (priorCount > 0)
            Check(Visuals(review).OfType<TextBlock>().Any(value => value.Text.Contains($"замена всех изображений ({priorCount})", StringComparison.Ordinal)),
                "Save65NativePrinted:ActualUiAdvertisesWholeMatchingFormReplacement");
        Find<CheckBox>(review, "Save.Rendition.Main").IsChecked = false;
        var admission = (IDocumentSaveAdmission)runtime.Desktop.GetType().GetField("boundary", Instance)!.GetValue(runtime.Desktop)!;
        var current = await admission.CheckAsync(model.Captured, token);
        if (current.Issue != DocumentSaveIssue.None || current.RequiredConfirmations.Any(warning =>
            warning != DocumentPropertyIssue.SinglePerson || !manifest.ApproveSinglePerson))
            throw new InvalidDataException("Fixture author must explicitly approve SinglePerson; other warnings are unsupported by this helper.");
        Capture(review, "native65-printed-review");
        string statusBeforeSave = model.Status;
        await Click(review, "Save.Rendition.Accept");
        bool warningAccepted = false;
        while (review.IsVisible)
        {
            token.ThrowIfCancellationRequested();
            var warning = System.Windows.Application.Current.Windows.Cast<Window>().SingleOrDefault(window =>
                window.Owner == review && AutomationProperties.GetAutomationId(window) == "Save.Warnings.Window");
            if (warning is not null)
            {
                var labels = Visuals(warning).OfType<TextBlock>().Select(value => value.Text).Where(value => !string.IsNullOrEmpty(value)).ToArray();
                if (!manifest.ApproveSinglePerson || warningAccepted || !current.RequiredConfirmations.SequenceEqual([DocumentPropertyIssue.SinglePerson]) ||
                    !labels.SequenceEqual(["Выбрано только одно лицо.", "Продолжить сохранение?"]))
                    throw new InvalidDataException("Unexpected warning cannot be automatically approved.");
                Capture(warning, "native65-printed-single-person-warning");
                await Click(warning, "Save.Warnings.Accept"); warningAccepted = true;
                Check(true, "Save65NativePrinted:ExplicitManifestSinglePersonApprovalThroughActualWarningUi");
            }
            if (owned.IsCompleted) { await owned; break; }
            if (!model.IsBusy && model.CapturedRequest is null && model.State == DocView.Presentation.Core.DocumentSaveDialogState.Editing && model.Status != statusBeforeSave)
                throw new InvalidDataException("Actual native review refused the fixture before capture.");
            await Task.Delay(25, token);
        }
    }

    private static async Task<Window> WaitNative65WindowAsync(string id, Task owned, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var window = System.Windows.Application.Current.Windows.Cast<Window>().SingleOrDefault(value => AutomationProperties.GetAutomationId(value) == id);
            if (window is not null) return window;
            if (owned.IsCompleted) { await owned; throw new InvalidOperationException("Native fixture finished before its expected actual UI."); }
            await Task.Delay(25, token);
        }
    }
}
