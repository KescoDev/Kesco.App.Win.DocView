using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading.Channels;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>One owned save/recovery queue with durable dispatch barriers and exact physical receipts.</summary>
/// <remarks>Presentation awaits each admitted task without a Dispatcher dependency. One consumer preserves
/// phase ordering, sixteen waiting jobs bound admission, and at most128 completed task references support
/// in-process duplicate detection; the durable journal remains authoritative after eviction/restart.
/// Cancellation before dispatch aborts; after dispatch it retains artifacts/journal and reports uncertainty.
/// Startup/user recovery probes known identities only. No server write, finalization or optional action retries
/// automatically. Every adapter must honor the finite caller deadline and own/drain its external work.
/// Dispose closes admission, cancels/drains the accepted queue and awaits its one consumer; no timer/polling.</remarks>
public sealed partial class DocumentSaveCoordinator : IAsyncDisposable
{
    private readonly IDocumentSaveAdmission admission;
    private readonly IDocumentSavePreparation preparation;
    private readonly IDocumentSaveStaging staging;
    private readonly IDocumentSaveJournal journal;
    private readonly IDocumentSaveServer server;
    private readonly IDocumentSaveFinalization finalization;
    private readonly IDocumentSaveFollowUps followUps;
    private readonly ILogger<DocumentSaveCoordinator> logger;
    private readonly IManagementDiagnostics? management;
    private readonly IDocumentSaveContentObserver? contentObserver;
    private readonly HashSet<Guid> contentObserverFailures = [];
    private readonly IDocumentSaveEditorCompletion? editorCompletion;
    private readonly HashSet<Guid> editorCompletionFailures = [];
    private readonly TimeSpan timeout;
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(16)
    { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    // Protects admission, duplicate tasks and shutdown; no dependency calls or awaits occur while held.
    private readonly object admissionSync = new();
    private readonly Dictionary<Guid, Job> known = [];
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private bool closing;

    /// <summary>Creates the application-lifetime queue; composition owns this coordinator and all supplied adapters.</summary>
    public DocumentSaveCoordinator(IDocumentSaveAdmission admission, IDocumentSavePreparation preparation,
        IDocumentSaveStaging staging, IDocumentSaveJournal journal, IDocumentSaveServer server,
        IDocumentSaveFinalization finalization, IDocumentSaveFollowUps followUps,
        ILogger<DocumentSaveCoordinator> logger, TimeSpan? timeout = null, IManagementDiagnostics? management = null,
        IDocumentSaveContentObserver? contentObserver = null, IDocumentSaveEditorCompletion? editorCompletion = null)
    {
        this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.preparation = preparation ?? throw new ArgumentNullException(nameof(preparation));
        this.staging = staging ?? throw new ArgumentNullException(nameof(staging));
        this.journal = journal ?? throw new ArgumentNullException(nameof(journal));
        this.server = server ?? throw new ArgumentNullException(nameof(server));
        this.finalization = finalization ?? throw new ArgumentNullException(nameof(finalization));
        this.followUps = followUps ?? throw new ArgumentNullException(nameof(followUps));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.management = management; this.timeout = timeout ?? TimeSpan.FromMinutes(5);
        this.contentObserver = contentObserver;
        this.editorCompletion = editorCompletion;
        if (this.timeout <= TimeSpan.Zero || this.timeout > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(timeout));
        consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>Admits one immutable action or returns busy/closed without effects; repeated same-ID input shares the original task.</summary>
    /// <remarks>The first caller's cancellation owns the accepted job. A duplicate does not replace that token
    /// or retarget the action; changed same-ID input is rejected. Completion remains observed by this owner.</remarks>
    public Task<DocumentSaveResult> SubmitAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate();
        return Enqueue(new(request.OperationId, request, token));
    }

    /// <summary>Queues explicit exact-ID recovery; never dispatches a file write or replays optional actions.</summary>
    public Task<DocumentSaveResult> RecoverAsync(Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("Recovery requires an exact operation ID.");
        return Enqueue(new(operationId, null, token));
    }

    /// <summary>Recovers only a matching original acquisition through the existing durable B13 authority, including after restart.</summary>
    /// <remarks>Never reopens inputs, reconstructs a save or shares an unvalidated in-flight result.
    /// Missing historical correlation remains unknown and cannot authorize another import.</remarks>
    public Task<DocumentSaveResult> RecoverAcquisitionAsync(AcquisitionRequest capture, DocumentSaveBackend backend, CancellationToken token)
    {
        if (!Enum.IsDefined(backend)) throw new ArgumentException("Invalid acquisition backend.");
        var fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(capture);
        return Enqueue(new(capture.IntentId, null, token) { AcquisitionRecovery = new(capture.ActorId, backend, fingerprint) });
    }

    /// <summary>Whether composition supplies an explicitly reviewed missing-group port; native finalizer currently does not.</summary>
    public bool CanContinueCompletion => finalization is IDocumentSaveCompletionContinuation;

    /// <summary>Queues one explicit approved continuation under the original save identity; never repeats file dispatch.</summary>
    public Task<DocumentSaveResult> ContinueCompletionAsync(DocumentSaveCompletionApproval approval, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(approval); approval.Validate();
        return Enqueue(new(approval.Review.OperationId, null, token) { Continuation = approval });
    }

    /// <summary>Serializes bounded admission and duplicate handling without executing user/dependency callbacks.</summary>
    private Task<DocumentSaveResult> Enqueue(Job job)
    {
        lock (admissionSync)
        {
            if (known.TryGetValue(job.Id, out var previous))
            {
                if (job.Request is not null)
                {
                    if (previous.Request != job.Request) throw new ArgumentException("An operation ID cannot retarget a save.");
                    return previous.Completion.Task;
                }
                if (!previous.Completion.Task.IsCompleted)
                    return job.Continuation is null && job.AcquisitionRecovery is null ? previous.Completion.Task : Task.FromResult(Unobserved(job, DocumentSaveIssue.Busy));
            }
            if (closing || job.Token.IsCancellationRequested)
                return Task.FromResult(Unobserved(job, DocumentSaveIssue.Cancelled));
            // Capture the submitting owner's phase scopes before crossing the consumer's execution context.
            job.Budget = new DatabaseAwareDeadline(timeout, activate: false);
            if (!queue.Writer.TryWrite(job))
            {
                job.Budget.Dispose();
                return Task.FromResult(Unobserved(job, DocumentSaveIssue.Busy));
            }
            known[job.Id] = job;
            foreach (var id in known.Where(pair => pair.Key != job.Id && pair.Value.Completion.Task.IsCompleted)
                .Take(Math.Max(0, known.Count - 128)).Select(pair => pair.Key).ToArray()) known.Remove(id);
            return job.Completion.Task;
        }
    }

    /// <summary>Single consumer owns each finite task/error and completes every admitted caller, including shutdown cancellation.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            using var correlation = DiagnosticOperationScope.Begin(logger, job.Id);
            using var measured = new ManagementOperationSpan(management, "DocumentSave", "SaveWorkflow", job.Id);
            try { management?.PublishOperation(new(Guid.NewGuid(), job.Id, "DocumentSave", "QueueWait", OperationOutcome.Success, Stopwatch.GetElapsedTime(job.AcceptedAt))); } catch { }
            try
            {
                DocumentSaveDiagnosticEvents.Started(logger, job.Id, job.Request is not null ? "Save" :
                job.Continuation is not null ? "ContinueCompletion" : "Recover", job.Request?.Intent.Mode.ToString() ?? "FromJournal");
            }
            catch { }
            using var deadline = job.Budget!;
            using var activation = deadline.Activate();
            if (deadline.IsCancellationRequested)
            {
                var expired = Unobserved(job, DocumentSaveIssue.TimedOut);
                try
                {
                    DocumentSaveDiagnosticEvents.Ended(logger, job.Id, expired.Outcome, expired.Issue,
                    (long)Stopwatch.GetElapsedTime(job.AcceptedAt).TotalMilliseconds);
                }
                catch { }
                measured.End(OperationOutcome.Timeout);
                job.Completion.TrySetResult(expired);
                continue;
            }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(job.Token, lifetime.Token, deadline.Token);
            var watch = Stopwatch.StartNew(); DocumentSaveResult result;
            try
            {
                result = job.Request is { } request ? await SaveAsync(request, linked.Token).ConfigureAwait(false) :
                    job.Continuation is { } continuation ? await ContinueCompletionCoreAsync(continuation, linked.Token).ConfigureAwait(false) :
                        await RecoverCoreAsync(job.Id, linked.Token, job.AcquisitionRecovery).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                var issue = deadline.IsCancellationRequested ? DocumentSaveIssue.TimedOut : DocumentSaveIssue.Cancelled;
                // An unread journal may belong to an earlier dispatched operation. This invocation's
                // lack of a dispatch is not proof that the operation has never had server effects.
                result = Unobserved(job, issue);
            }
            catch (Exception error)
            {
                DiagnosticFailure(job.Id, DocumentSavePhase.Accepted, error);
                // SaveAsync contains all failures after creation of an owned operation, including dispatch uncertainty.
                // This outer failure is admission/recovery read failure and cannot authorize another write.
                result = new(job.Id, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.Accepted, null,
                    job.Request?.Required ?? DocumentSaveRequiredSteps.None, DocumentSaveRequiredSteps.None,
                    DocumentSaveIssue.JournalUnavailable, []);
            }
            if (deadline.IsCancellationRequested && !job.Token.IsCancellationRequested && !lifetime.IsCancellationRequested &&
                result.Issue == DocumentSaveIssue.Cancelled) result = result with { Issue = DocumentSaveIssue.TimedOut };
            try { DocumentSaveDiagnosticEvents.Ended(logger, job.Id, result.Outcome, result.Issue, watch.ElapsedMilliseconds); } catch { }
            measured.End(result.Issue == DocumentSaveIssue.Cancelled ? OperationOutcome.Cancelled : result.Issue == DocumentSaveIssue.TimedOut ? OperationOutcome.Timeout : result.Issue == DocumentSaveIssue.None ? OperationOutcome.Success : OperationOutcome.Error);
            job.Completion.TrySetResult(result);
        }
    }

    /// <summary>Runs the whole phase workflow; only a verified complete receipt allows source/dirty cleanup.</summary>
    private async Task<DocumentSaveResult> SaveAsync(DocumentSaveRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var existing = await journal.ReadAsync(request.OperationId, token).ConfigureAwait(false);
        if (existing is not null)
        {
            DocumentSaveJournalRules.Validate(existing);
            // A reused ID with a fresh draft is not a checkpoint receipt, even when an older save completed.
            // Only the original in-process task or explicit authorized recovery can return completion.
            return FromEntry(existing, DocumentSaveIssue.ReconciliationRequired, DocumentSaveOutcome.OutcomeUnknown);
        }
        var entry = new DocumentSaveJournalEntry(request.OperationId, 0, request.ActorId, request.Intent.Mode,
            request.Intent.ArchiveId, request.Intent.DocumentId, request.Intent.ImageId, DocumentSavePhase.Accepted,
            null, null, null, request.Required, DocumentSaveRequiredSteps.None)
        {
            Backend = DocumentSaveBackend.NativeArchive,
            ReplacedPrintedImageIds = request.PrintedReplacementInventory?.Images.Select(image => image.ImageId).Order().ToImmutableArray() ?? [],
            AcquisitionFingerprint = request.AcquisitionFingerprint,
            AcquisitionRecoveryEnvelope = request.AcquisitionRecoveryEnvelope,
            ExpectedImage = request.Intent.Mode == DocumentSaveMode.ReplaceImage && request.Source.CapturedEditingBaseline() is { } replacement
                ? new(replacement.Image.PrintedFormId, replacement.Image.OriginalStorageId,
                    request.Source is PreparedRemainderDocumentSaveSource { NativeParameters.IsMain: true })
                : new(request.Intent.PrintedFormId, request.Intent.OriginalStorageId ?? 0,
                    request.Intent.MakeMain || request.Intent.Mode == DocumentSaveMode.NewDocument)
        };
        bool owned = false, dispatched = false;
        try
        {
            var admitted = await admission.CheckAsync(request, token).ConfigureAwait(false);
            var check = admitted.Check(request);
            entry = entry with { Backend = admitted.Backend, ReplacementMain = admitted.ReplacementMain };
            if (check != DocumentSaveIssue.None) return FromEntry(entry, check, DocumentSaveOutcome.Rejected);
            if (admitted.Backend == DocumentSaveBackend.NativeArchive && finalization is IDocumentSaveCompletionRetention retention)
                entry = entry with { CompletionRecoveryEnvelope = await retention.RetainCompletionAsync(request, token).ConfigureAwait(false) };
            entry = entry with { CleanupPending = true };
            DocumentSaveJournalRules.Validate(entry);
            await journal.WriteAsync(entry, null, token).ConfigureAwait(false); owned = true;
            var artifact = await ManagementOperationSpan.RunAsync(management, "DocumentSave", "Preparation", () => preparation.PrepareAsync(request, token)).ConfigureAwait(false); artifact.Validate();
            int selectedCount = request.Selection.EditingPages.Length + request.Selection.ClientPageIndices.Length;
            if (artifact.Format != request.Selection.Format || selectedCount != 0 && artifact.Pages != selectedCount)
                throw new InvalidDataException("Prepared output differs from its captured selection.");
            entry = await AdvanceAsync(entry, entry with { Artifact = artifact, Phase = DocumentSavePhase.Prepared }, token).ConfigureAwait(false);
            var stage = await ManagementOperationSpan.RunAsync(management, "DocumentSave", "FileStaging", () => staging.StageAsync(request.OperationId, request.Intent.ArchiveId, artifact, token)).ConfigureAwait(false);
            if (stage.Token == Guid.Empty || stage.ArchiveId != entry.ArchiveId || stage.Artifact != artifact)
                throw new InvalidDataException("Staging differs from inspected output.");
            entry = await AdvanceAsync(entry, entry with { StageToken = stage.Token, Phase = DocumentSavePhase.Staged }, token).ConfigureAwait(false);
            admitted = await admission.CheckAsync(request, token).ConfigureAwait(false);
            check = admitted.Backend == entry.Backend && admitted.ReplacementMain == entry.ReplacementMain
                ? admitted.Check(request) : DocumentSaveIssue.Conflict;
            if (check != DocumentSaveIssue.None) return await AbortAsync(entry, check, DocumentSaveOutcome.Rejected).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.DispatchIntent }, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            dispatched = true;
            var returned = await ManagementOperationSpan.RunAsync(management, "DocumentSave", "ServerDispatch", () => server.DispatchAsync(request, stage, entry, token)).ConfigureAwait(false);
            if (returned.ProvenNoEffects)
            {
                if (returned.Identities is not null) throw new InvalidDataException("Rejection cannot include effect identities.");
                return await AbortAsync(entry, DocumentSaveIssue.DependencyFailed, DocumentSaveOutcome.Rejected).ConfigureAwait(false);
            }
            if (returned.Identities is null) return FromEntry(entry, DocumentSaveIssue.ReconciliationRequired);
            returned.Identities.Validate();
            // Preserve actual IDs after a response even if the caller cancelled while it was delivered.
            using (var recordDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10)))
                entry = await AdvanceAsync(entry, entry with { Identities = returned.Identities, Phase = DocumentSavePhase.ServerReturned },
                    recordDeadline.Token).ConfigureAwait(false);
            var probe = await server.ProbeAsync(entry, token).ConfigureAwait(false);
            if (!DocumentSaveJournalRules.ConfirmsContent(entry, probe)) return FromEntry(entry, DocumentSaveIssue.InvalidReceipt);
            entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.ContentConfirmed, Completed = probe!.Completed }, token).ConfigureAwait(false);
            await NotifyContentAsync(entry).ConfigureAwait(false);
            DocumentSaveRequiredSteps completed;
            var finalizationIssue = DocumentSaveIssue.None;
            try { completed = await finalization.CompleteAsync(request, probe!, token).ConfigureAwait(false); }
            catch (DocumentSaveFinalizationException partial)
            { completed = partial.Completed; finalizationIssue = partial.Issue; }
            if (finalization is IDocumentSaveCompletionRetention)
            {
                using var observation = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
                entry = await RefreshCompletionFenceAsync(entry, observation.Token).ConfigureAwait(false);
            }
            if ((completed & ~entry.Required) != 0 || (completed & entry.Completed) != entry.Completed)
                throw new InvalidDataException("Finalization returned inconsistent completed steps.");
            if (completed != entry.Required || finalizationIssue != DocumentSaveIssue.None)
            {
                // Original persons/link/fax operations can commit separately. Persist known progress without
                // claiming rollback, checkpointing the draft or automatically replaying any server operation.
                if (completed != entry.Completed)
                {
                    try
                    {
                        using var partialDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
                        entry = await AdvanceAsync(entry, entry with { Completed = completed }, partialDeadline.Token).ConfigureAwait(false);
                    }
                    catch (Exception recordError)
                    {
                        DiagnosticFailure(entry.OperationId, entry.Phase, recordError);
                        // This is in-memory observed evidence only: keep the durable revision unchanged and
                        // report journal uncertainty rather than discarding confirmed server operations.
                        return FromEntry(entry with { Completed = completed }, DocumentSaveIssue.JournalUnavailable,
                            DocumentSaveOutcome.OutcomeUnknown);
                    }
                }
                return FromEntry(entry, finalizationIssue == DocumentSaveIssue.None ?
                    DocumentSaveIssue.FinalizationIncomplete : finalizationIssue, DocumentSaveOutcome.OutcomeUnknown);
            }
            try
            {
                using var recordDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
                entry = await AdvanceAsync(entry, entry with { Completed = completed, Phase = DocumentSavePhase.Finalized }, recordDeadline.Token).ConfigureAwait(false);
                entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.Completed }, recordDeadline.Token).ConfigureAwait(false);
            }
            catch (Exception recordError)
            {
                DiagnosticFailure(entry.OperationId, entry.Phase, recordError);
                return FromEntry(entry with { Completed = completed }, DocumentSaveIssue.JournalUnavailable,
                    DocumentSaveOutcome.OutcomeUnknown);
            }
            await CompleteEditorAsync(entry).ConfigureAwait(false);
            (entry, bool cleanupRequired) = await ReleaseAndRecordAsync(entry).ConfigureAwait(false);
            ImmutableArray<DocumentSaveIssue> optional;
            try
            {
                optional = await followUps.RunAsync(request, FromEntry(entry, DocumentSaveIssue.None), token).ConfigureAwait(false);
                if (optional.IsDefault || optional.Length > 64 || optional.Any(issue => !Enum.IsDefined(issue)))
                    throw new InvalidDataException("Invalid optional action outcomes.");
            }
            catch (Exception error)
            {
                DiagnosticFailure(entry.OperationId, entry.Phase, error);
                optional = [error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed];
            }
            return FromEntry(entry, DocumentSaveIssue.None) with
            { FollowUpIssues = HasCompletionFollowUpFailure(entry.OperationId) ? optional.Add(DocumentSaveIssue.DependencyFailed).Distinct().ToImmutableArray() : optional,
                CleanupRequired = cleanupRequired };
        }
        catch (Exception error)
        {
            DiagnosticFailure(entry.OperationId, entry.Phase, error);
            if (dispatched && entry.Phase == DocumentSavePhase.DispatchIntent && error is DocumentSaveDispatchException failed)
            {
                // Original RPC failure can follow committed metadata and still return positive IDs. Observe
                // them without auto-finalization, success, cleanup or a second dispatch, even if recording fails.
                try
                {
                    using var recordDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
                    entry = await AdvanceAsync(entry, entry with { Identities = failed.Identities, Phase = DocumentSavePhase.ServerReturned },
                        recordDeadline.Token).ConfigureAwait(false);
                }
                catch (Exception journalError) { DiagnosticFailure(entry.OperationId, entry.Phase, journalError); }
                return FromEntry(entry, DocumentSaveIssue.ReconciliationRequired, DocumentSaveOutcome.OutcomeUnknown)
                    with
                { Identities = failed.Identities };
            }
            var issue = error switch
            {
                OperationCanceledException => DocumentSaveIssue.Cancelled,
                DocumentSaveOperationException applicationError => applicationError.Issue,
                _ => DocumentSaveIssue.DependencyFailed
            };
            if (dispatched) return FromEntry(entry, issue);
            if (owned) return await AbortAsync(entry, issue, DocumentSaveOutcome.NotStarted).ConfigureAwait(false);
            return FromEntry(entry, DocumentSaveIssue.JournalUnavailable, DocumentSaveOutcome.NotStarted);
        }
    }

    /// <summary>Conditionally records one complete durable observation before publishing its phase to callers/logs.</summary>
    private async Task<DocumentSaveJournalEntry> AdvanceAsync(DocumentSaveJournalEntry before,
        DocumentSaveJournalEntry next, CancellationToken token)
    {
        next = next with { Revision = checked(before.Revision + 1) }; DocumentSaveJournalRules.ValidateTransition(before, next);
        await journal.WriteAsync(next, before.Revision, token).ConfigureAwait(false);
        try
        {
            DocumentSaveDiagnosticEvents.Phase(logger, next.OperationId, next.Phase);
            DocumentSaveDiagnosticEvents.Receipt(logger, next.OperationId, next.Phase, next.ArchiveId,
                next.Identities?.DocumentId ?? 0, next.Identities?.ImageId ?? 0, (int)next.Completed, (int)next.Required);
        }
        catch { }
        return next;
    }

    /// <summary>Records known no-effects completion before deleting any own evidence; failed persistence retains resources.</summary>
    private async Task<DocumentSaveResult> AbortAsync(DocumentSaveJournalEntry entry, DocumentSaveIssue issue, DocumentSaveOutcome outcome)
    {
        bool cleanupRequired = true;
        try
        {
            using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
            var durable = await journal.ReadAsync(entry.OperationId, deadline.Token).ConfigureAwait(false);
            if (durable is null) throw new InvalidDataException("Owned save journal disappeared.");
            DocumentSaveJournalRules.Validate(durable);
            if (durable.ActorId != entry.ActorId || durable.Mode != entry.Mode || durable.ArchiveId != entry.ArchiveId ||
                durable.Identities is not null) throw new InvalidDataException("Owned save journal changed.");
            entry = await AdvanceAsync(durable, durable with { Phase = DocumentSavePhase.Aborted, AbortIssue = issue }, deadline.Token).ConfigureAwait(false);
            (entry, cleanupRequired) = await ReleaseAndRecordAsync(entry).ConfigureAwait(false);
        }
        catch (Exception error) { DiagnosticFailure(entry.OperationId, entry.Phase, error); issue = DocumentSaveIssue.JournalUnavailable; }
        return FromEntry(entry, issue, outcome) with { CleanupRequired = cleanupRequired };
    }

    /// <summary>Separately drains/deletes each adapter's own registered files; cleanup failure cannot revoke a confirmed save.</summary>
    private async Task<bool> ReleaseOwnedAsync(Guid operationId)
    {
        bool released = true;
        foreach (var release in new Func<CancellationToken, Task>[]
            { token => staging.ReleaseAsync(operationId, token), token => preparation.ReleaseAsync(operationId, token) })
        {
            try { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await release(deadline.Token).ConfigureAwait(false); }
            catch (Exception error) { released = false; DiagnosticFailure(operationId, DocumentSavePhase.Completed, error); }
        }
        return released;
    }

    /// <summary>Reports only fixed phase/type diagnostics; sink failure cannot change save ownership or its original result.</summary>
    private void DiagnosticFailure(Guid id, DocumentSavePhase phase, Exception error)
    {
        try
        {
            if (error is OperationCanceledException or DocumentSaveOperationException)
                DocumentSaveDiagnosticEvents.Failure(logger, id, phase, error.GetType().Name, error);
            else DocumentSaveDiagnosticEvents.Unexpected(logger, id, phase, error.GetType().Name, error);
        }
        catch { }
    }

    /// <summary>Maps recorded evidence without inventing IDs or completing missing required steps.</summary>
    private DocumentSaveResult FromEntry(DocumentSaveJournalEntry entry, DocumentSaveIssue issue, DocumentSaveOutcome? outcome = null) =>
        new(entry.OperationId, outcome ?? (entry.Phase is DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed
            ? DocumentSaveOutcome.Committed : entry.Phase == DocumentSavePhase.Aborted ? DocumentSaveOutcome.NotStarted : DocumentSaveOutcome.OutcomeUnknown),
            entry.Phase, entry.Identities, entry.Required, entry.Completed, issue,
            HasCompletionFollowUpFailure(entry.OperationId) ? [DocumentSaveIssue.DependencyFailed] : [])
        { Backend = entry.Backend, CleanupRequired = entry.CleanupPending };

    private bool HasCompletionFollowUpFailure(Guid operationId) => contentObserverFailures.Contains(operationId) || editorCompletionFailures.Contains(operationId);

    private async Task CompleteEditorAsync(DocumentSaveJournalEntry entry)
    {
        if (editorCompletion is null) return;
        try
        {
            DocumentSaveJournalRules.Validate(entry);
            if (entry.Phase != DocumentSavePhase.Completed) throw new InvalidDataException("Editor completion requires a durable completed receipt.");
            using var deadline = new DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, lifetime.Token);
            await editorCompletion.CompleteAsync(entry, linked.Token).ConfigureAwait(false);
            editorCompletionFailures.Remove(entry.OperationId);
        }
        catch (Exception error)
        {
            DiagnosticFailure(entry.OperationId, entry.Phase, error);
            if (editorCompletionFailures.Count == 128) editorCompletionFailures.Remove(editorCompletionFailures.First());
            editorCompletionFailures.Add(entry.OperationId);
        }
    }

    private async Task NotifyContentAsync(DocumentSaveJournalEntry entry)
    {
        if (contentObserver is null) return;
        try
        {
            using var deadline = new DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, lifetime.Token);
            await contentObserver.InvalidateAsync(new(entry.OperationId, entry.Backend, entry.Mode, entry.Identities!,
                entry.ReplacedPrintedImageIds), linked.Token).ConfigureAwait(false);
            contentObserverFailures.Remove(entry.OperationId);
        }
        catch (Exception error)
        {
            DiagnosticFailure(entry.OperationId, entry.Phase, error);
            if (contentObserverFailures.Count == 128) contentObserverFailures.Remove(contentObserverFailures.First());
            contentObserverFailures.Add(entry.OperationId);
        }
    }

    /// <summary>Reports an absent recovery journal without inferring that a previous operation never dispatched.</summary>
    private static DocumentSaveResult MissingJournal(Guid id) =>
        new(id, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.Accepted, null, DocumentSaveRequiredSteps.None,
            DocumentSaveRequiredSteps.None, DocumentSaveIssue.ReconciliationRequired, []);

    /// <summary>Keeps cancellation/queue expiry before durable observation uncertain, including a reused historical operation ID.</summary>
    private static DocumentSaveResult Unobserved(Job job, DocumentSaveIssue issue) =>
        new(job.Id, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.Accepted, null,
            job.Request?.Required ?? job.Continuation?.Review.Required ?? DocumentSaveRequiredSteps.None,
            DocumentSaveRequiredSteps.None, issue, [])
        {
            // Scope hint for the uncertain caller observation only. It is never persisted as admission
            // evidence or used to grant a complete/checkpoint receipt; the real provider pins journal provenance.
            Backend = job.Continuation?.Review.Content.Backend ?? (job.Request?.DestinationOrigin is SimulatorDocumentContext ||
                job.Request?.Source is EditingDocumentSaveSource { Baseline.Origin: SimulatorDocumentContext }
                ? DocumentSaveBackend.SimulatorArchive : DocumentSaveBackend.NativeArchive)
        };

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        bool cancel;
        lock (admissionSync) { cancel = !closing; if (cancel) { closing = true; queue.Writer.TryComplete(); } }
        // External cancellation callbacks must not run under the admission invariant or on the caller's UI context.
        if (cancel) await lifetime.CancelAsync().ConfigureAwait(false);
        await consumer.ConfigureAwait(false);
        lifetime.Dispose();
    }

    /// <summary>One bounded queue item; the coordinator owns completion and the caller supplies cancellation only.</summary>
    private sealed record Job(Guid Id, DocumentSaveRequest? Request, CancellationToken Token)
    {
        /// <summary>Admission owns this budget until the consumer disposes it, including expired queued jobs.</summary>
        internal DatabaseAwareDeadline? Budget { get; set; }
        internal AcquisitionRecoveryCapture? AcquisitionRecovery { get; init; }
        /// <summary>Explicit user-approved missing-group action; recovery jobs leave this null.</summary>
        internal DocumentSaveCompletionApproval? Continuation { get; init; }
        /// <summary>Monotonic admission instant includes waiting time in the operation deadline.</summary>
        internal long AcceptedAt { get; } = Stopwatch.GetTimestamp();
        /// <summary>Owned asynchronous completion; producers cannot execute continuations inside admission/consumer state.</summary>
        internal TaskCompletionSource<DocumentSaveResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private sealed record AcquisitionRecoveryCapture(int ActorId, DocumentSaveBackend Backend, string Fingerprint);
}
