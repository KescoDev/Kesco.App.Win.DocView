using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Explicit local adapter budgets; reservations fail instead of growing an unbounded queue or buffer.</summary>
public sealed record LocalDiskOutputLimits(int Registrations = 32, int ActiveLeases = 2, int CollisionProbes = 4096,
    long ArtifactBytes = 2L * 1024 * 1024 * 1024, long StagingBytes = 4L * 1024 * 1024 * 1024, int BufferBytes = 64 * 1024)
{
    internal void Validate()
    {
        if (Registrations is < 1 or > 32 || ActiveLeases is < 1 or > 2 || CollisionProbes is < 1 or > 4096 ||
            ArtifactBytes is < 1 or > 2L * 1024 * 1024 * 1024 || StagingBytes < ArtifactBytes ||
            StagingBytes > 4L * 1024 * 1024 * 1024 || BufferBytes is < 4096 or > 64 * 1024)
            throw new ArgumentException("Invalid local disk output budgets.");
    }
}

/// <summary>Safe local error or explicit opt-in fault injection; never carries paths or raw exception messages.</summary>
public sealed class DiskOutputFilesystemException : Exception
{
    /// <summary>Creates a closed diagnostic without embedding a provider exception or sensitive path.</summary>
    public DiskOutputFilesystemException(DiskOutputIssue issue) : base("Local disk output operation failed.")
    {
        if (!Enum.IsDefined(issue) || issue == DiskOutputIssue.None) throw new ArgumentException("Invalid filesystem issue.");
        Issue = issue;
    }
    /// <summary>Safe diagnostic consumed by the adapter/workflow; not a success or audit claim.</summary>
    public DiskOutputIssue Issue { get; }
}

/// <summary>Opt-in deterministic filesystem fault/race seam; default production composition supplies no hook.</summary>
public enum LocalDiskOutputStep
{
    /// <summary>The exclusive owned staging file has opened; no final target has been written.</summary>
    StagingCreated,
    /// <summary>One bounded chunk was written, allowing deterministic cancellation/read-write faults.</summary>
    CopyChunk,
    /// <summary>Final guard succeeded; a race can now occupy the candidate before the no-overwrite rename.</summary>
    BeforeCommit,
    /// <summary>Rename completed; late cancellation cannot erase its receipt.</summary>
    Committed,
    /// <summary>Owned staging/handles are about to release; faults exercise quarantine/recovery.</summary>
    BeforeCleanup
}

/// <summary>Private technical hook data, confined to Infrastructure/tests; never serialize or log these paths.</summary>
public sealed record LocalDiskOutputHookContext(DiskOutputPreparationRequest Preparation, string? StagingPath,
    string? CandidatePath, long BytesCopied, int Probe);

/// <summary>Closed counters for measurement, without document paths, names, reasons or bytes.</summary>
public sealed record LocalDiskOutputCounters(int Registrations, int ActiveLeases, long ReservedStagingBytes,
    int AdmittedJobs, int StagingFiles, int UncertainCommits);

/// <summary>Lifetime of one explicitly approved unsynced local destination; active publication retains it.</summary>
public sealed class LocalDiskOutputRegistration : IAsyncDisposable
{
    private readonly LocalDiskOutputPublisher owner;
    internal LocalDiskOutputRegistration(LocalDiskOutputPublisher owner, DiskOutputDestination destination)
    { this.owner = owner; Destination = destination; }
    /// <summary>Opaque Application destination, without its technical directory path.</summary>
    public DiskOutputDestination Destination { get; }
    /// <summary>Prevents new reservations and waits for current holds; never deletes targets or sources.</summary>
    public ValueTask DisposeAsync() => new(owner.CloseRegistrationAsync(Destination));
}
