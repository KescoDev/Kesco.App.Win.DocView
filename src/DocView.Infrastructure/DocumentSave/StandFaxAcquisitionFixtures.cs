using System.Diagnostics;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Explicit synthetic fax-file provisioning for one actual standalone runtime, never a user save adapter.</summary>
/// <remarks>Trusted composition supplies absolute TIF/PDF fixture paths. One consumer/sixteen waiting jobs,
/// five-minute deadline including wait. Actual facts/source evidence is private and persistent; repeats verify
/// the sealed source without reopening input. Original files are never deleted. Runtime owns cancel/drain;
/// caller owns each awaited task. No Presentation, native SQL or operational-log path/fingerprint payload.</remarks>
public sealed class StandFaxAcquisitionFixtures : IAsyncDisposable
{
    private readonly SimulatorDocumentContext context;
    private readonly StandDocumentSaveBoundary boundary;
    private readonly ProcessEditingArtifactProvider provider;
    private readonly ILogger logger;
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(16)
    { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    // Protects admission and publication of the single drain task; callbacks/IO never run while held.
    private readonly object lifetimeSync = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private Task? shutdown;

    /// <summary>Borrows the fully initialized runtime's exact namespace/provider/boundary; construction performs no file IO.</summary>
    internal StandFaxAcquisitionFixtures(SimulatorDocumentContext context, StandDocumentSaveBoundary boundary,
        ProcessEditingArtifactProvider provider, ILogger<StandFaxAcquisitionFixtures> logger)
    {
        this.context = context ?? throw new ArgumentNullException(nameof(context));
        this.boundary = boundary ?? throw new ArgumentNullException(nameof(boundary));
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>Queues explicit stand registration; source identity must remain pinned across restart/lost responses.</summary>
    /// <remarks>Repeating an acknowledged source verifies its original descriptor and ignores the input pathname.
    /// Unsealed prior evidence refuses another copy. Success owns no working lease; source stays with the durable store.</remarks>
    public Task<AcquiredFaxDocumentSaveSource> RegisterAsync(Guid sourceId, DocumentFaxSaveFacts facts,
        string fixturePath, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(facts); facts.Validate();
        if (sourceId == Guid.Empty || facts.Origin != context || facts.ActorId != context.ActorId ||
            facts.AssociatedImageId is not null || facts.TransferEndedAt is null ||
            string.IsNullOrWhiteSpace(fixturePath) || !Path.IsPathFullyQualified(fixturePath) || fixturePath.Length > 2048 ||
            Path.GetExtension(fixturePath).ToUpperInvariant() is not (".TIF" or ".TIFF" or ".PDF"))
            throw new ArgumentException("Explicit unassociated TIF/PDF stand fixture is required.");
        var job = new Job(sourceId, facts, fixturePath, token);
        lock (lifetimeSync)
        {
            if (shutdown is not null || token.IsCancellationRequested)
                return Task.FromException<AcquiredFaxDocumentSaveSource>(new DocumentSaveOperationException(DocumentSaveIssue.Cancelled));
            if (!queue.Writer.TryWrite(job))
                return Task.FromException<AcquiredFaxDocumentSaveSource>(new DocumentSaveOperationException(DocumentSaveIssue.Busy));
            return job.Completion.Task;
        }
    }

    /// <summary>Owns all admitted jobs through finite preparation/publication/cleanup, including queue expiry and shutdown.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var elapsed = Stopwatch.GetElapsedTime(job.AcceptedAt);
            var remaining = TimeSpan.FromMinutes(5) - elapsed;
            if (remaining <= TimeSpan.Zero)
            { job.Completion.TrySetException(new DocumentSaveOperationException(DocumentSaveIssue.TimedOut)); continue; }
            using var deadline = new CancellationTokenSource(remaining);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(job.Token, lifetime.Token, deadline.Token);
            string outcome = "Failed";
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                var result = await RegisterCoreAsync(job, linked.Token).ConfigureAwait(false);
                outcome = "Sealed"; job.Completion.TrySetResult(result);
            }
            catch (Exception error)
            {
                var issue = error switch
                {
                    DocumentSaveOperationException value => value.Issue,
                    OperationCanceledException when deadline.IsCancellationRequested => DocumentSaveIssue.TimedOut,
                    OperationCanceledException => DocumentSaveIssue.Cancelled,
                    TimeoutException => DocumentSaveIssue.TimedOut,
                    _ => DocumentSaveIssue.DependencyFailed
                };
                outcome = issue.ToString(); job.Completion.TrySetException(new DocumentSaveOperationException(issue));
            }
            finally
            {
                try
                {
                    logger.LogInformation("Standalone fax fixture: {SourceId}; {Outcome}; {ElapsedMs} ms",
                    job.SourceId, outcome, Stopwatch.GetElapsedTime(job.AcceptedAt).TotalMilliseconds);
                }
                catch { }
            }
        }
    }

    /// <summary>Uses existing fact/source CAS and actual inspected provider ownership; only a genuinely new source owns the copy.</summary>
    private async Task<AcquiredFaxDocumentSaveSource> RegisterCoreAsync(Job job, CancellationToken token)
    {
        var facts = await boundary.RegisterFaxAcquisitionAsync(job.Facts, token).ConfigureAwait(false);
        if (facts.AssociatedImageId is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var prior = await boundary.ReadFaxSourceAsync(context, facts.Fax, token).ConfigureAwait(false);
        if (prior is not null)
        {
            if (prior.SourceId != job.SourceId) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return await boundary.RegisterFaxSourceAsync(prior.SourceId, facts, prior.Artifact, token).ConfigureAwait(false);
        }
        using var selection = provider.RegisterImport(job.Path);
        IEditingArtifactLease? lease = null;
        try
        {
            lease = await provider.OpenImportAsync(selection.Selection, token).ConfigureAwait(false);
            var artifact = new DocumentSaveArtifact(lease.Id, lease.PreferredOutput, lease.NativePages.Length, lease.Bytes, lease.Sha256);
            artifact.Validate();
            return await boundary.RegisterFaxSourceAsync(job.SourceId, facts, artifact, token).ConfigureAwait(false);
        }
        finally
        {
            if (lease is not null)
                try { await lease.DisposeAsync().ConfigureAwait(false); }
                catch
                {
                    // Provider's existing bounded owned cleanup remains responsible. Never replace a durable
                    // source acknowledgment/error with a temporary cleanup failure or delete persistent evidence.
                    try { logger.LogWarning("Standalone fax fixture temporary cleanup incomplete: {SourceId}", job.SourceId); } catch { }
                }
        }
    }

    /// <summary>Closes admission and joins the consumer before runtime closes its borrowed provider; durable evidence is untouched.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;
        lock (lifetimeSync)
        {
            if (shutdown is not null) return new(shutdown);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
            queue.Writer.TryComplete();
        }
        _ = DrainAsync(completion); return new(shutdown);
    }
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try { await lifetime.CancelAsync().ConfigureAwait(false); await consumer.ConfigureAwait(false); lifetime.Dispose(); completion.TrySetResult(); }
        catch (Exception error) { completion.TrySetException(error); }
    }

    /// <summary>Private queued fixture input; paths and fact values never enter record diagnostics.</summary>
    private sealed record Job(Guid SourceId, DocumentFaxSaveFacts Facts, string Path, CancellationToken Token)
    {
        internal long AcceptedAt { get; } = Stopwatch.GetTimestamp();
        internal TaskCompletionSource<AcquiredFaxDocumentSaveSource> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override string ToString() => nameof(Job);
    }
}
