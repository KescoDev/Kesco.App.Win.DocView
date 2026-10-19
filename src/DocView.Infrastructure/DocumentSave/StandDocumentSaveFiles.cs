using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Standalone B13 server file owner; publishes immutable canonical content without any SQL/archive call.</summary>
/// <remarks>The simulator catalog must record dispatch intent before PublishAsync and bind its own identities
/// before reporting a document receipt. One active/sixteen waiting calls; five-minute overall publication,
/// two-minute observation, three-minute native inspection and twenty-second explicit removal deadlines include queue wait. Workers own
/// streams, hashing, durable records and cross-process locks. Caller owns tasks; no replay or expiry cleanup.</remarks>
public sealed class StandDocumentSaveFiles
{
    private readonly EditingWorkerTransport transport;
    private readonly string privateRoot;
    private readonly string standRoot;
    private readonly int archiveId;
    // Preserves this owner's finite file-operation order; durable worker lock coordinates other owners/processes.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Pins a trusted marked stand/archive and private artifact scope without filesystem or SQL IO.</summary>
    public StandDocumentSaveFiles(ProcessDocumentSaveArtifactStore artifacts, string workerExecutable,
        ILogger<StandDocumentSaveFiles> logger, int archiveId, string standRoot)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        if (archiveId <= 0) throw new ArgumentOutOfRangeException(nameof(archiveId));
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        this.archiveId = archiveId; this.standRoot = PrivateArchiveStageProtocol.ValidateStandRoot(standRoot);
        privateRoot = artifacts.PrivateRoot;
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Publishes exactly the already sealed stage; a prior incomplete file attempt is never continued.</summary>
    /// <remarks>Success means only canonical bytes/hash match. It is not a document/image identity,
    /// permission, finalization receipt or permission to reset native dirty state.</remarks>
    public Task PublishAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) =>
        RunAsync(Request(operationId, stage, "Copy"), TimeSpan.FromMinutes(5), token);

    /// <summary>Observes exact persisted canonical content after restart without opening/replaying a dispatch.</summary>
    public Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) =>
        RunAsync(Request(operationId, stage, "Read"), TimeSpan.FromMinutes(2), token);

    /// <summary>Checks exact sealed ownership, bytes/hash and every native PDF/TIFF page before content confirmation.</summary>
    /// <remarks>Uses a separate read-only worker under this owner's file queue. No prepared copy, raster,
    /// SQL access or catalog publication; caller must still verify current catalog references and authorization.</remarks>
    internal Task<StoredDocumentInspection> InspectAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token)
    {
        var request = Request(operationId, stage, "Read");
        return RunOwnedAsync(ct => transport.ArchiveProbeAsync(request, ct), TimeSpan.FromMinutes(3), token);
    }

    /// <summary>Removes only exact operation-owned canonical content after the simulator proves it is unreferenced.</summary>
    /// <remarks>Never use for unknown dispatch, while a catalog pointer still refers to it, or for stage cleanup.
    /// Missing ownership cannot grant permission to delete a file. Preparation/stage release is independent.</remarks>
    public Task RemoveUnreferencedAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) =>
        RunAsync(Request(operationId, stage, "Delete"), TimeSpan.FromSeconds(20), token);

    /// <summary>Resolves a trusted simulator-only canonical path for independent native reopening after verification.</summary>
    /// <remarks>No borrowed stream is returned. A path alone grants no ownership or rights and must not escape
    /// Infrastructure into the Application, Presentation or operational logging.</remarks>
    internal string ResolveForReopen(Guid operationId, DocumentSaveStage stage)
    {
        var request = Request(operationId, stage, "Read");
        return PrivateArchiveCommitProtocol.Resolve(standRoot, operationId, request.Artifact);
    }

    /// <summary>Maps only captured validated immutable evidence, never a client pathname or native database identity.</summary>
    private PrivateArchiveCommitRequest Request(Guid operationId, DocumentSaveStage stage, string action)
    {
        ArgumentNullException.ThrowIfNull(stage); stage.Artifact.Validate();
        if (stage.ArchiveId != archiveId || stage.Token == Guid.Empty || operationId == Guid.Empty)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var artifact = stage.Artifact;
        var descriptor = new PrivateSaveArtifactDescriptor(artifact.Token,
            artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.Pages, artifact.Bytes, artifact.Sha256);
        var request = new PrivateArchiveCommitRequest(privateRoot, standRoot, archiveId, action, operationId, stage.Token, descriptor);
        PrivateArchiveCommitProtocol.Validate(request); return request;
    }

    /// <summary>Owns queue admission, timeout and observed completion; uncertainty retains every durable record/file.</summary>
    private Task RunAsync(PrivateArchiveCommitRequest request, TimeSpan timeout, CancellationToken token) =>
        RunOwnedAsync(ct => transport.ArchiveCommitAsync(request, ct), timeout, token);

    /// <summary>Serializes file owners with bounded admission; owns timeout and observes the entire worker task.</summary>
    private async Task<T> RunOwnedAsync<T>(Func<CancellationToken, Task<T>> operation, TimeSpan timeout, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false;
        using var limit = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            return await operation(linked.Token).ConfigureAwait(false);
        }
        catch (PrivateArchiveProbeException error)
        {
            throw new DocumentSaveOperationException(error.Code switch
            {
                "Conflict" => DocumentSaveIssue.Conflict,
                "Incomplete" => DocumentSaveIssue.ReconciliationRequired,
                "AccessDenied" => DocumentSaveIssue.Denied,
                "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
                "Unsupported" => DocumentSaveIssue.CapabilityUnavailable,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }
        catch (PrivateArchiveCommitException error)
        {
            throw new DocumentSaveOperationException(error.Code switch
            {
                "Conflict" => DocumentSaveIssue.Conflict,
                "Incomplete" => DocumentSaveIssue.ReconciliationRequired,
                "Capacity" => DocumentSaveIssue.Busy,
                "AccessDenied" => DocumentSaveIssue.Denied,
                "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }
        catch (TimeoutException) { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && limit.IsCancellationRequested)
        { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (InvalidDataException) { throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt); }
        catch (IOException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
