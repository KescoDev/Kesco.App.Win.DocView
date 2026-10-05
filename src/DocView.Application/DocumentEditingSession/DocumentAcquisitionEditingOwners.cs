using System.Diagnostics;
using System.Collections.Immutable;
using System.Threading.Channels;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Borrowed common editor owner for an actual unarchived fax; no archive OwnerKey/DocId/ImageId exists.</summary>
public sealed class DocumentAcquisitionEditingOwner : IDocumentEditingDraftOwner
{
    internal DocumentEditingSession Session { get; }
    /// <summary>Original immutable source facts/descriptor, distinct from later prepared edited output.</summary>
    public AcquiredFaxDocumentSaveSource Source { get; }
    /// <summary>Exact private draft identity shared by main/separate acquisition views.</summary>
    public Guid DraftId => Session.DraftId;
    /// <summary>Owner lifetime; views link it but never cancel or dispose the shared session themselves.</summary>
    public CancellationToken Lifetime => Session.Lifetime;
    internal DocumentAcquisitionEditingOwner(AcquiredFaxDocumentSaveSource source, DocumentEditingSession session)
    { Source = source; Session = session; }
    /// <summary>Runs a typed page action in the established source-authority checked editing queue.</summary>
    public Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token) => Session.ExecuteAsync(request, token);
    /// <summary>Lends a coalesced snapshot subscription; caller owns only its registration.</summary>
    public DocumentEditingSubscription Subscribe() => Session.Subscribe();
}

/// <summary>Only Available returns a borrowed registered acquisition owner; denial grants no private source lease.</summary>
public sealed record DocumentAcquisitionEditingOpenResult(DocumentEditingAvailability Availability, DocumentAcquisitionEditingOwner? Owner = null);

/// <summary>Shared source-GUID acquisition drafts under the root editing lifetime, independent of archived image keys.</summary>
/// <remarks>One consumer/sixteen waiting jobs, at most eight drafts. Open/conditional close includes wait in a
/// five-minute deadline; page work remains on each existing session queue. Parent close admission fences new
/// opens, then requests clean group closure before marking the combined registry disposed. A refused close
/// leaves this queue/dependencies usable. Only successful runtime shutdown disposes the empty queue. Caller
/// owns awaited tasks; source/canonical evidence is never deleted or checkpointed by registry close.</remarks>
public sealed class DocumentAcquisitionEditingOwners : IAsyncDisposable
{
    internal DocumentEditingOwnerRegistry Parent { get; }
    private readonly DocumentAcquisitionEditingSessionFactory factory;
    private readonly ILogger logger;
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(16)
    { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    // Only the consumer changes this source map; actual sessions serialize their own page graph independently.
    private readonly Dictionary<Guid, DocumentAcquisitionEditingOwner> owners = [];
    private ImmutableHashSet<Guid> occupiedSources = ImmutableHashSet<Guid>.Empty;
    // Protects admission/drain publication, never callbacks, source preparation or session queue awaits.
    private readonly object admissionSync = new();
    private readonly Task consumer;
    private bool stopping, disposed;
    private Task? shutdown;

    /// <summary>Starts one observed consumer; root must bind this group once before exposing acquisition views.</summary>
    public DocumentAcquisitionEditingOwners(DocumentEditingOwnerRegistry parent, DocumentAcquisitionEditingSessionFactory factory,
        ILogger<DocumentAcquisitionEditingOwners> logger)
    {
        Parent = parent ?? throw new ArgumentNullException(nameof(parent)); this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>Composition-only identity check for the actual root; this grants no archive/database permission.</summary>
    public bool BelongsTo(DocumentEditingOwnerRegistry parent) => ReferenceEquals(Parent, parent);
    /// <summary>Bounded local opening/published/closing hint; read without awaiting this queue from a boundary gate.</summary>
    /// <remarks>Only denies a conflicting unmodified source save. It is not authority or a cross-process claim.</remarks>
    public bool IsSourceOccupied(Guid sourceId) => Volatile.Read(ref occupiedSources).Contains(sourceId);

    /// <summary>Gets one exact shared source draft or opens its independently inspected working copy once.</summary>
    public Task<DocumentAcquisitionEditingOpenResult> GetOrOpenAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate();
        return Enqueue<DocumentAcquisitionEditingOpenResult>("Open", source.SourceId, async ct =>
        {
            if (owners.TryGetValue(source.SourceId, out var prior))
            {
                if (!SameSource(prior.Source, source)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                return new(DocumentEditingAvailability.Available, prior);
            }
            if (owners.Count >= 8) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            Volatile.Write(ref occupiedSources, occupiedSources.Add(source.SourceId));
            try
            {
                var opened = await factory.OpenAsync(source, ct).ConfigureAwait(false);
                if (opened.Availability != DocumentEditingAvailability.Available)
                {
                    if (opened.Session is not null) throw new InvalidDataException("Unavailable acquisition opening returned a session.");
                    return new(opened.Availability);
                }
                var session = opened.Session ?? throw new InvalidDataException("Acquisition opening omitted its owner.");
                var owner = new DocumentAcquisitionEditingOwner(source, session);
                // Transfer is recorded before any handle publication. Late cancellation cannot orphan this running session.
                owners.Add(source.SourceId, owner);
                return new(DocumentEditingAvailability.Available, owner);
            }
            finally { if (!owners.ContainsKey(source.SourceId)) Volatile.Write(ref occupiedSources, occupiedSources.Remove(source.SourceId)); }
        }, token, allowParentClose: false);
    }

    /// <summary>Conditionally closes exact current revision; dirty/stale/unknown state requires an explicit new decision.</summary>
    public Task<EditingRequestResult> CloseAsync(AcquiredFaxDocumentSaveSource source, long expectedRevision,
        bool discardDraft, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate(); ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        return Enqueue("Close", source.SourceId, ct => CloseCoreAsync(source, expectedRevision, discardDraft, ct), token, allowParentClose: true);
    }

    /// <summary>Registry-only exact draft transfer serialized with open/close; receiver owns new output before validation.</summary>
    /// <remarks>Called by B13 preparation. The session's page queue serializes actual graph/revision and owns source
    /// borrowing through codec exit. This registry queue keeps close behind transfer; no draft reopen or checkpoint.</remarks>
    internal Task<IEditingArtifactLease> PrepareSaveOutputAsync(DocumentSaveRequest request, IDocumentSaveArtifactReceiver receiver, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(receiver);
        if (request.Source is not EditedAcquiredFaxDocumentSaveSource source)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        return Enqueue<IEditingArtifactLease>("PrepareSave", source.Acquisition.SourceId, async ct =>
        {
            if (!owners.TryGetValue(source.Acquisition.SourceId, out var owner) || owner.DraftId != source.DraftId ||
                !SameSource(owner.Source, source.Acquisition)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var result = await owner.Session.ExecuteAsync(new PrepareEditingSave(request, receiver), ct).ConfigureAwait(false);
            if (result.SavePrepared is { } output && result.Outcome == EditingRequestOutcome.Unchanged) return output;
            throw new DocumentSaveOperationException(result.SaveIssue ?? result.Outcome switch
            {
                EditingRequestOutcome.Busy => DocumentSaveIssue.Busy,
                EditingRequestOutcome.Cancelled => DocumentSaveIssue.Cancelled,
                EditingRequestOutcome.TimedOut => DocumentSaveIssue.TimedOut,
                EditingRequestOutcome.Unavailable or EditingRequestOutcome.StateChanged or EditingRequestOutcome.Closed => DocumentSaveIssue.Conflict,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }, token, allowParentClose: false);
    }

    /// <summary>Parent-only clean closure behind accepted openings; queue stays alive after refusal or successful group closure.</summary>
    internal Task CloseCleanDraftsAsync(CancellationToken token)
    {
        lock (admissionSync) if (disposed) return Task.CompletedTask;
        return PublishControlAsync(token);
    }

    /// <summary>Root control waits for a bounded queue slot while normal producer admission uses immediate Busy.</summary>
    private async Task PublishControlAsync(CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var job = new Job<bool>("CloseCleanGroup", Guid.Empty, async ct => { await CloseCleanCoreAsync(ct).ConfigureAwait(false); return true; }, linked.Token);
        await queue.Writer.WriteAsync(job, linked.Token).ConfigureAwait(false);
        await job.Completion.Task.ConfigureAwait(false);
    }

    /// <summary>All accepted callers observe completion; no dependency or cancellation callback runs under admission lock.</summary>
    private Task<T> Enqueue<T>(string operation, Guid sourceId, Func<CancellationToken, Task<T>> action,
        CancellationToken token, bool allowParentClose)
    {
        var job = new Job<T>(operation, sourceId, action, token);
        lock (admissionSync)
        {
            if (disposed || stopping || !allowParentClose && (Parent.AcquisitionAdmissionClosed || !Parent.IsAcquisitionGroupBound(this)) || token.IsCancellationRequested)
                return Task.FromException<T>(new DocumentSaveOperationException(DocumentSaveIssue.Cancelled));
            if (!queue.Writer.TryWrite(job)) return Task.FromException<T>(new DocumentSaveOperationException(DocumentSaveIssue.Busy));
            return job.Completion.Task;
        }
    }

    /// <summary>Single consumer owns finite queue work/error/logging; no private source data is emitted.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var remaining = TimeSpan.FromMinutes(5) - Stopwatch.GetElapsedTime(job.AcceptedAt); string outcome = "Observed";
            if (remaining <= TimeSpan.Zero) { job.Fail(new DocumentSaveOperationException(DocumentSaveIssue.TimedOut)); continue; }
            using var deadline = new CancellationTokenSource(remaining);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(job.Token, deadline.Token);
            try { linked.Token.ThrowIfCancellationRequested(); await job.RunAsync(linked.Token).ConfigureAwait(false); }
            catch (Exception error)
            {
                outcome = error is DocumentSaveOperationException failure ? failure.Issue.ToString() :
                    deadline.IsCancellationRequested ? "TimedOut" : error is OperationCanceledException ? "Cancelled" : "Failed";
                job.Fail(error);
                try
                {
                    logger.LogWarning("Acquisition owner {Operation}: {SourceId}; {Outcome}; {ExceptionType}",
                    job.Operation, job.SourceId, outcome, error.GetType().Name);
                }
                catch { }
            }
            finally
            {
                try
                {
                    logger.LogInformation("Acquisition owner {Operation}: {SourceId}; {Outcome}; {ElapsedMs} ms",
                    job.Operation, job.SourceId, outcome, Stopwatch.GetElapsedTime(job.AcceptedAt).TotalMilliseconds);
                }
                catch { }
            }
        }
    }

    /// <summary>Session close comparison is serialized with edits; removal follows actual session/resource drain.</summary>
    private async Task<EditingRequestResult> CloseCoreAsync(AcquiredFaxDocumentSaveSource source, long revision, bool discard, CancellationToken token)
    {
        if (!owners.TryGetValue(source.SourceId, out var owner)) return new(EditingRequestOutcome.Closed);
        if (!SameSource(source, owner.Source)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var result = await owner.Session.ExecuteAsync(new CloseEditingOwner(revision, discard), token).ConfigureAwait(false);
        if (result.Outcome != EditingRequestOutcome.Closed) return result;
        if (result.State is null && !discard) return new(EditingRequestOutcome.DraftDecisionRequired,
            Error: "Состояние входного черновика неизвестно. Требуется явное решение о закрытии.");
        await owner.Session.DisposeAsync().ConfigureAwait(false);
        owners.Remove(source.SourceId);
        Volatile.Write(ref occupiedSources, occupiedSources.Remove(source.SourceId)); return result;
    }

    /// <summary>Never silently discards dirty/unknown state; changed revision refuses the compound root close.</summary>
    private async Task CloseCleanCoreAsync(CancellationToken token)
    {
        foreach (var owner in owners.Values.ToArray())
        {
            var observed = await owner.Session.ExecuteAsync(new ReadEditingState(), token).ConfigureAwait(false);
            if (observed.State is null || observed.State.Graph.IsDirty)
                throw new DocumentContentException("Перед закрытием сохраните или явно отклоните черновик входного документа.");
            var result = await CloseCoreAsync(owner.Source, observed.State.Graph.Revision, false, token).ConfigureAwait(false);
            if (result.Outcome != EditingRequestOutcome.Closed)
                throw new DocumentContentException("Входной черновик изменился во время закрытия. Повторите решение о сохранении.");
        }
    }

    /// <summary>Compares stable business capture; incidental reread correlation GUID does not fork an existing draft.</summary>
    internal static bool SameSource(AcquiredFaxDocumentSaveSource first, AcquiredFaxDocumentSaveSource second) =>
        first.SourceId == second.SourceId && first.Artifact == second.Artifact && first.Capture.Facts == second.Capture.Facts;

    /// <summary>Closes admission/drains clean owners then stops consumer; dirty refusal keeps queue usable for explicit decisions.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;
        lock (admissionSync)
        {
            if (shutdown is { IsCompleted: true } && !disposed) shutdown = null;
            if (shutdown is not null) return new(shutdown);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task; stopping = true;
        }
        _ = DrainAsync(completion); return new(shutdown);
    }
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            await PublishControlAsync(CancellationToken.None).ConfigureAwait(false);
            queue.Writer.TryComplete(); await consumer.ConfigureAwait(false);
            lock (admissionSync) disposed = true;
            completion.TrySetResult();
        }
        catch (Exception error) { lock (admissionSync) stopping = false; completion.TrySetException(error); }
    }

    /// <summary>Private typed task ownership; captured source data stays in closures, not diagnostics.</summary>
    private abstract class Job(string operation, Guid sourceId, CancellationToken token)
    {
        internal string Operation { get; } = operation;
        internal Guid SourceId { get; } = sourceId;
        internal CancellationToken Token { get; } = token;
        internal long AcceptedAt { get; } = Stopwatch.GetTimestamp();
        internal abstract Task RunAsync(CancellationToken token);
        internal abstract void Fail(Exception error);
    }
    private sealed class Job<T>(string operation, Guid sourceId, Func<CancellationToken, Task<T>> action, CancellationToken token) : Job(operation, sourceId, token)
    {
        internal TaskCompletionSource<T> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal override async Task RunAsync(CancellationToken token) => Completion.TrySetResult(await action(token).ConfigureAwait(false));
        internal override void Fail(Exception error) => Completion.TrySetException(error);
    }
}
