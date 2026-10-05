using System.Text;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Private opaque metadata port for the forthcoming standalone save boundary, isolated from operational journals and SQL.</summary>
/// <remarks>The business owner must validate stand binding, identities, rights and transitions before/after this port.
/// One active/32waiting jobs, thirty-second overall queue/process deadline; worker has ten seconds plus observed
/// teardown. Full-record digest closes cross-process publication races. Unknown completion never retries writes.
/// No production save/checkpoint permission is created, and no metadata reaches logging.</remarks>
internal sealed class ProcessStandSaveCatalog
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string root;
    private readonly EditingWorkerTransport transport;
    // Bounds process demand for this owner; the worker's durable root lock protects all cooperating owners.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Captures trusted private configuration; all marker/ACL/filesystem IO is performed by the isolated worker.</summary>
    internal ProcessStandSaveCatalog(string workerExecutable, ILogger logger, string? root = null)
    {
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        this.root = PrivateStandCatalogProtocol.ValidateRoot(root ?? PrivateStandCatalogProtocol.DefaultRoot);
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Observes one complete UTF8 snapshot/digest or absence; the caller owns business validation and the awaited task.</summary>
    internal Task<StandSaveCatalogSnapshot?> ReadAsync(CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.StandCatalogAsync(new(root, "Read", Guid.NewGuid()), ct).ConfigureAwait(false);
        return reply.PayloadBase64 is null ? null : new StandSaveCatalogSnapshot(Utf8.GetString(PrivateStandCatalogProtocol.DecodePayload(reply.PayloadBase64)), reply.Sha256!);
    }, token);

    /// <summary>Publishes an opaque bounded UTF8 snapshot against exact prior digest; NULL requires an absent catalog.</summary>
    /// <remarks>Missing acknowledgement leaves publication unknown. The caller must reread exact catalog state,
    /// never blindly retry, merge or infer authority from a surviving file. Business transitions stay caller-owned.</remarks>
    internal Task WriteAsync(string record, string? expectedSha256, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (Utf8.GetByteCount(record) is < 1 or > PrivateStandCatalogProtocol.MaximumPayloadBytes ||
            !PrivateStandCatalogProtocol.IsDigest(expectedSha256, allowNull: true)) throw new ArgumentException("Invalid private catalog publication.");
        return RunAsync(async ct =>
        {
            // Allocate encoded bytes only after bounded admission; queued jobs retain the caller's immutable string.
            string payload = Convert.ToBase64String(Utf8.GetBytes(record));
            _ = await transport.StandCatalogAsync(new(root, "Write", Guid.NewGuid(), payload, expectedSha256), ct).ConfigureAwait(false);
            return true;
        }, token);
    }

    /// <summary>Owns bounded admission/deadline and observes process completion on a worker context without UI dependencies.</summary>
    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 33) { Interlocked.Decrement(ref waiting); throw new PrivateStandCatalogException("Capacity"); }
        bool entered = false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true; return await operation(linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new TimeoutException("Private simulator catalog deadline elapsed."); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}

/// <summary>Infrastructure-owned immutable opaque observation; future business owner validates its private contents.</summary>
internal sealed record StandSaveCatalogSnapshot(string Record, string Sha256)
{
    /// <summary>Prevents accidental metadata/digest disclosure through default logging or exception interpolation.</summary>
    public override string ToString() => nameof(StandSaveCatalogSnapshot);
}
