using DocView.Domain;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Separate durable-file owner for B13 staging/recovery; temporary editing-provider shutdown cannot erase it.</summary>
/// <remarks>Composition supplies a trusted worker/root/provider. One active operation and sixteen waiting calls
/// bound processes; a two-minute queue/operation deadline includes source reader reservation. The caller owns
/// the returned task. No automatic replay, source deletion, SQL/archive completion or dirty reset is performed.
/// Files stay until explicit ReleaseAsync after the coordinator records proven abort/required completion.</remarks>
public sealed class ProcessDocumentSaveArtifactStore : IDurableDocumentSaveArtifactVerifier
{
    private readonly Func<ProcessEditingArtifactProvider> source;
    private readonly string root;
    private readonly EditingWorkerTransport transport;
    // Serializes this store's copy/read/delete admission; the worker separately locks the root across processes.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Trusted filesystem scope shared only with stand staging; never a Presentation/Application path.</summary>
    internal string PrivateRoot => root;

    /// <summary>Validates trusted configuration without creating folders or touching a source on the caller's context.</summary>
    public ProcessDocumentSaveArtifactStore(ProcessEditingArtifactProvider source, string workerExecutable,
        ILogger<ProcessDocumentSaveArtifactStore> logger, string? root = null)
        : this(() => source, workerExecutable, logger, root)
    { ArgumentNullException.ThrowIfNull(source); }

    /// <summary>Breaks only the private stand composition cycle; runtime binds the provider before exposing any task.</summary>
    /// <remarks>Read/verify/delete depend solely on persisted private ownership and never call the accessor.
    /// The accessor is stable after synchronous composition, not a mutable dependency or native fallback.</remarks>
    internal static ProcessDocumentSaveArtifactStore CreateDeferred(Func<ProcessEditingArtifactProvider> source,
        string workerExecutable, ILogger<ProcessDocumentSaveArtifactStore> logger, string? root = null) =>
        new(source, workerExecutable, logger, root);

    private ProcessDocumentSaveArtifactStore(Func<ProcessEditingArtifactProvider> source, string workerExecutable,
        ILogger<ProcessDocumentSaveArtifactStore> logger, string? root)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        this.root = PrivateSaveArtifactProtocol.ValidateRoot(root ?? PrivateSaveArtifactProtocol.DefaultRoot);
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Copies this provider's exact prepared artifact to durable private storage; uncertainty retains partial evidence.</summary>
    public Task RetainAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token) => RunAsync(async ct =>
    {
        _ = Descriptor(operationId, artifact);
        await source().RetainSaveArtifactAsync(root, operationId, artifact, ct).ConfigureAwait(false);
    }, token);

    /// <summary>Independently verifies an exact persisted artifact, including after the temporary source provider has closed.</summary>
    public Task VerifyAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token) => RunAsync(async ct =>
    {
        await transport.SaveArtifactAsync(new(root, "Read", operationId, Descriptor(operationId, artifact)), ct).ConfigureAwait(false);
    }, token);

    /// <summary>Independently verifies then copies an exact durable companion to this provider's new guarded working lease.</summary>
    /// <remarks>The store gate excludes local deletion during the bounded preparation. Cross-process loss or
    /// replacement fails the provider's bytes/pages/hash checks; the caller receives no partial or foreign lease.
    /// Caller owns the returned lease. Durable file ownership never transfers to the temporary provider.</remarks>
    internal async Task<DocView.Application.IEditingArtifactLease> OpenCompanionAsync(Guid operationId,
        DocumentSaveArtifact artifact, CancellationToken token)
    {
        DocView.Application.IEditingArtifactLease? result = null;
        await RunAsync(async ct =>
        {
            var descriptor = Descriptor(operationId, artifact);
            await transport.SaveArtifactAsync(new(root, "Read", operationId, descriptor), ct).ConfigureAwait(false);
            result = await source().OpenSaveCompanionAsync(PrivateSaveArtifactProtocol.Resolve(root, operationId, descriptor), artifact, ct).ConfigureAwait(false);
        }, token).ConfigureAwait(false);
        return result ?? throw new InvalidDataException("Companion copy did not transfer its lease.");
    }

    /// <summary>Removes only this operation's proven owned durable file/record; unknown dispatch must not call this.</summary>
    /// <remarks>Missing file is idempotent cleanup only with validated ownership; incomplete creation evidence
    /// or malformed ownership refuses deletion. There is no automatic dispose/expiry cleanup of unresolved saves.</remarks>
    public Task ReleaseAsync(Guid operationId, CancellationToken token) => RunAsync(async ct =>
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An owned save operation is required.");
        await transport.SaveArtifactAsync(new(root, "Delete", operationId), ct).ConfigureAwait(false);
    }, token);

    /// <summary>Supplies a trusted staging adapter with a derived private target, never a UI/Application filepath.</summary>
    /// <remarks>The consumer must await VerifyAsync and retain its physical source through its own bounded copy job.
    /// A derived path alone is not an open handle, ownership transfer, physical receipt or permission to delete.</remarks>
    internal string ResolveForStaging(Guid operationId, DocumentSaveArtifact artifact) =>
        PrivateSaveArtifactProtocol.Resolve(root, operationId, Descriptor(operationId, artifact));

    /// <summary>Maps only inspected immutable scalar evidence; SHA/token stay private and never enter logs.</summary>
    private static PrivateSaveArtifactDescriptor Descriptor(Guid operationId, DocumentSaveArtifact artifact)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An owned save operation is required.");
        ArgumentNullException.ThrowIfNull(artifact); artifact.Validate();
        return new(artifact.Token, artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.Pages, artifact.Bytes, artifact.Sha256);
    }

    /// <summary>Bounds waiting callers and owns a finite deadline before the first process/dependency starts.</summary>
    private async Task RunAsync(Func<CancellationToken, Task> operation, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new IOException("Private artifact queue is full."); }
        bool entered = false;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        try { await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true; await operation(linked.Token).ConfigureAwait(false); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
