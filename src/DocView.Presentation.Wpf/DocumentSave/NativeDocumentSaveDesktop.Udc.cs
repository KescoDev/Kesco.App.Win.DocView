using System.Windows;
using System.IO;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    private FileUdcJobStore.UdcReturnLease? udcLease;
    private InspectedUdcOutput? udcOutput;
    private HeldUdcSaveRequestFactory? udcFactory;
    private UdcReturnWorkflow? udcReturn;

    /// <summary>Private per-actor original UDC metadata; no printer/profile or SQL mutation.</summary>
    internal static async Task<FileUdcJobStore> OpenUdcStoreAsync(int actor, CancellationToken token)
    {
        if (actor <= 0) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DocView", "NativeUdc", actor.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await Task.Run(() => { token.ThrowIfCancellationRequested(); Directory.CreateDirectory(path); return new FileUdcJobStore(path); }, token);
    }

    /// <summary>Owns one actual callback/Return; duplicate/restart paths perform only exact original B13 recovery.</summary>
    internal Task<DocumentSaveResult> ReturnUdcAsync(Window owner, Guid intent, string? callbackPath, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        if (entry is { IsCompleted: false } || udcLease is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = ReturnOwnedAsync(entryCancellation.Token); entry = pending; return pending;
        async Task<DocumentSaveResult> ReturnOwnedAsync(CancellationToken ct)
        {
            var logger = logging.CreateLogger<NativeDocumentSaveDesktop>();
            using var scope = DiagnosticOperationScope.Begin(logger, intent);
            DocumentSaveResult? observed = null;
            Exception? stopped = null;
            try
            {
                logger.LogInformation(new EventId(2435, "UdcReturnPhase"), "UDC return {Step} ended with {Outcome}", "Admission", "Started");
                int actor = await ReadActorAsync(ct);
                var store = await OpenUdcStoreAsync(actor, ct);
                udcLease = await store.AcquireReturnAsync(intent, actor, ct);
                var capture = udcLease.Capture;
                if (!capture.Target.CallbackExecutable.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ||
                    capture.Printer != Environment.GetEnvironmentVariable("DOCVIEW_NATIVE_PRINTER"))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
                string expected = Path.Combine(Path.GetTempPath(), "Documents", capture.Pending.FileName);
                if (callbackPath is not null && (!Path.IsPathFullyQualified(callbackPath) || !Path.GetFullPath(callbackPath).Equals(expected, StringComparison.OrdinalIgnoreCase)))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                var journalEntry = await journal!.ReadAsync(intent, ct);
                if (capture.ReturnStarted)
                {
                    logger.LogInformation(new EventId(2435, "UdcReturnPhase"), "UDC return {Step} ended with {Outcome}", "RecoverOriginal", "Started");
                    if (journalEntry is null) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                    if (journalEntry.ActorId != actor || journalEntry.Backend != DocumentSaveBackend.NativeArchive ||
                        journalEntry.TargetDocumentId != capture.Target.DocumentId || journalEntry.ExpectedImage.PrintedFormId != (capture.Target.PrintedFormId == 0 ? null : (int?)capture.Target.PrintedFormId) ||
                        journalEntry.Mode != (capture.Target.PrintedFormId == 0 ? DocumentSaveMode.NewImage : DocumentSaveMode.PrintedForm))
                        throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                    observed = await saves!.RecoverAsync(intent, ct);
                }
                else
                {
                    if (journalEntry is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                    var worker = new NativePrintProcess(Environment.ProcessPath!, logging.CreateLogger<NativePrintProcess>());
                    var inspector = new UdcCallbackInspector(worker, editing.Artifacts, Environment.ProcessPath!, logging.CreateLogger<UdcCallbackInspector>());
                    udcOutput = await inspector.InspectAsync(capture.Pending, expected, ct);
                    udcFactory = new HeldUdcSaveRequestFactory(editing.Artifacts, udcOutput.Request, udcOutput.Original,
                        DocumentSaveBackend.NativeArchive, (callback, source, cancellation) => ReviewUdcAsync(owner, callback, source, cancellation),
                        logging.CreateLogger<HeldUdcSaveRequestFactory>());
                    udcReturn = new(new UdcReturnAdmissionFactory(udcFactory, udcLease), saves!);
                    observed = await udcReturn.ReturnAsync(udcOutput.Request, ct);
                }
            }
            catch (Exception error)
            {
                stopped = error;
                logger.Log(error is DocumentSaveOperationException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                    new EventId(2434, "UdcReturnStopped"), error, "UDC return {Step} ended with {Outcome}", "Return", "Unconfirmed");
            }
            finally
            {
                try
                {
                    await ReleaseUdcAsync();
                    logger.LogInformation(new EventId(2435, "UdcReturnPhase"), "UDC return {Step} ended with {Outcome}", "ReleaseCapture", "Released");
                }
                catch (Exception error)
                {
                    logger.LogError(new EventId(2436, "UdcReturnCleanupRequired"), error,
                        "UDC return {Step} ended with {Outcome}", "ReleaseCapture", "CleanupRequired");
                    // Cleanup cannot erase an actual Save/recovery receipt or authorize a second dispatch.
                    // Failed owners remain in their original fields for observed shutdown/retry.
                    if (observed is not null) observed = observed with { CleanupRequired = true };
                    else stopped ??= error;
                }
            }
            if (stopped is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(stopped).Throw();
            return observed!;
        }
    }

    private async Task<DocumentSaveRequest?> ReviewUdcAsync(Window owner, UdcReturnRequest callback, LocalDocumentSaveSource source, CancellationToken token)
    {
        if (!owner.Dispatcher.CheckAccess())
            return await owner.Dispatcher.InvokeAsync(() => ReviewUdcAsync(owner, callback, source, token)).Task.Unwrap();
        if (await ReadActorAsync(token) != callback.ActorId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        // Explicit original document lookup; neither current selection nor a newly guessed Work membership is authority.
        var context = new DocumentNodeContext(callback.DocumentId);
        var facts = await ReadAcquisitionTargetAsync(context, callback.DocumentId, callback.ActorId, token);
        if (!facts.Properties.Signatures.IsEmpty) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var chooser = new NativeSaveArchiveWindow(await repository.DiscoverArchivesAsync(callback.ActorId, token)) { Owner = owner };
        try { await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), token); }
        finally { await chooser.CloseOwnedAsync(); }
        if (chooser.Selected is not { } archive) return null;
        var properties = facts.Properties;
        var draft = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
            string.IsNullOrEmpty(properties.Values.Number), [.. properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId)]);
        var previousPrintedImages = facts.Images.Where(image => callback.TypeId != 0 && image.PrintedFormId == callback.TypeId)
            .OrderBy(image => image.ImageId).ToArray();
        var request = new DocumentSaveRequest(callback.IntentId, callback.ActorId, context, properties, source,
            new(callback.TypeId == 0 ? DocumentSaveMode.NewImage : DocumentSaveMode.PrintedForm, archive.ArchiveId, callback.DocumentId, null,
                callback.TypeId == 0 ? null : callback.TypeId, false, null, draft), new(EditingOutputFormat.Tiff, [], []), [], null, [])
        {
            PrintedReplacementInventory = previousPrintedImages.Length == 0 ? null : new(facts.MainImageId, [.. previousPrintedImages])
        };
        DocumentRenditionSaveWindow? window = null;
        var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
        var model = new DocumentRenditionSaveViewModel(request, DocumentSaveBackend.NativeArchive, boundary!, saves!, interaction,
            logging.CreateLogger<DocumentRenditionSaveViewModel>(), captureOnly: true);
        try
        {
            var rows = await directories.ResolveSelectedAsync(properties.Values.TypeId,
                [.. properties.Persons.Select(person => person.PersonId)], token);
            window = new(model, facts, logging, rows.Types, rows.Persons, nativeDirectories: true,
                directories: directories) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            if (model.CapturedRequest is null) return null;
            if (!facts.HasSameRevision(await ReadAcquisitionTargetAsync(context, callback.DocumentId, callback.ActorId, token)))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return model.CapturedRequest;
        }
        finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
    }

    /// <summary>Resource-only close/retry: original TIFF/capture remain, and failures retain their actual owners.</summary>
    private async Task ReleaseUdcAsync()
    {
        if (udcReturn is not null) { await udcReturn.DisposeAsync(); udcReturn = null; }
        if (udcFactory is not null) { await udcFactory.DisposeAsync(); udcFactory = null; }
        if (udcOutput is not null) { await udcOutput.DisposeAsync(); udcOutput = null; }
        if (udcLease is not null) { await udcLease.DisposeAsync(); udcLease = null; }
    }
}
