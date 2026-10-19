using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Узкая граница готового файла; удерживает уже открытый закрытый дескриптор чтения и удержание существующего владельца.</summary>
/// <remarks>Trusted preparation owner transfers an async, read-only FileStream without external write sharing.
/// Delete sharing may permit descriptor movement while this handle retains the original file identity/bytes.
/// No UI path is accepted or reopened, no renderer/store/audit is invented. The owner
/// guarantees immutable bytes and exact preparation. Constructor failure transfers nothing. Release never
/// deletes a file; stream close and release of the external hold are independently retryable.</remarks>
public sealed class FinishedDiskOutputArtifact : IDiskOutputArtifactLease
{
    private readonly FileStream source;
    private readonly Func<CancellationToken, ValueTask> releaseHold;
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool streamReleased;
    private bool holdReleased;
    private bool borrowed;

    private FinishedDiskOutputArtifact(DiskOutputPreparationRequest preparation, FileStream source, long length,
        DiskArchivePreparation? archive, Func<CancellationToken, ValueTask> releaseHold)
    {
        ArgumentNullException.ThrowIfNull(preparation);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(releaseHold);
        if (!source.IsAsync || !source.CanRead || source.CanWrite || !source.CanSeek || length <= 0)
            throw new ArgumentException("A finished async read-only pinned file is required.");
        Preparation = preparation; Length = length; ArchivePreparation = archive;
        this.source = source; this.releaseHold = releaseHold;
    }

    /// <summary>Передаёт заимствование локального завершённого файла без допуска архивного аудита.</summary>
    public static FinishedDiskOutputArtifact BorrowLocal(DiskOutputPreparationRequest preparation, FileStream source,
        long length, Func<CancellationToken, ValueTask> releaseHold)
    {
        if (preparation?.Item.ReviewedFacts.Source is not LocalOutputSource)
            throw new ArgumentException("A local completed preparation is required.");
        return new(preparation, source, length, null, releaseHold);
    }

    /// <summary>Передаёт архивное заимствование от доверенного владельца аудита и отметки; не выполняет и не подтверждает SQL.</summary>
    public static FinishedDiskOutputArtifact BorrowArchive(DiskOutputPreparationRequest preparation, FileStream source,
        long length, DiskArchivePreparation admission, Func<CancellationToken, ValueTask> releaseHold)
    {
        if (preparation?.Item.ReviewedFacts.Source is not ArchiveOutputSource archive || admission is null ||
            admission.DocumentId != archive.DocumentId || admission.ImageId != archive.ImageId || admission.LogDownloadId <= 0)
            throw new ArgumentException("An admitted archive preparation is required.");
        return new(preparation, source, length, admission, releaseHold);
    }

    /// <inheritdoc />
    public DiskOutputPreparationRequest Preparation { get; }
    /// <inheritdoc />
    public long Length { get; }
    /// <inheritdoc />
    public DiskArchivePreparation? ArchivePreparation { get; }

    internal async ValueTask<FileStream> BeginReadAsync(CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        if (streamReleased || borrowed)
        {
            gate.Release();
            throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
        }
        try { source.Position = 0; borrowed = true; return source; }
        catch { gate.Release(); throw; }
    }
    internal void EndRead() { borrowed = false; gate.Release(); }

    /// <inheritdoc />
    public async ValueTask ReleaseAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Exception? failure = null;
            if (!streamReleased)
            {
                try { await source.DisposeAsync().ConfigureAwait(false); streamReleased = true; }
                catch (Exception error) { failure = error; }
            }
            if (!holdReleased)
            {
                try { await releaseHold(cancellationToken).ConfigureAwait(false); holdReleased = true; }
                catch (Exception error) { failure ??= error; }
            }
            if (failure is not null) throw new DiskOutputFilesystemException(DiskOutputIssue.DependencyFailure);
        }
        finally { gate.Release(); }
    }
}
