using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.DocumentOutput;

/// <summary>Private synthetic finished files; not production B12/B13 preparation or archive fidelity evidence.</summary>
internal sealed class FilesystemFixture : IDiskOutputArtifactSource, IAsyncDisposable
{
    internal string Root { get; } = Path.Combine(Path.GetTempPath(), "DocView-B14-" + Guid.NewGuid().ToString("N"));
    internal string Target => Path.Combine(Root, "target");
    internal Dictionary<Guid, (string Path, long Length)> Sources { get; } = [];
    internal List<FinishedDiskOutputArtifact> Acquired { get; } = [];
    internal FileStream? LastHandle;
    internal int HoldsReleased;
    internal Action<FinishedDiskOutputArtifact>? OnAcquire;

    internal FilesystemFixture() { Directory.CreateDirectory(Target); Directory.CreateDirectory(Path.Combine(Root, "source")); }
    internal async Task AddAsync(OutputSelectionItem item, long bytes = 4096, byte seed = 37, long? declaredLength = null)
    {
        var path = Path.Combine(Root, "source", item.CapturedFacts.ItemId.ToString("N"));
        var chunk = new byte[64 * 1024];
        for (var index = 0; index < chunk.Length; index++) chunk[index] = (byte)(seed + index * 17);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            chunk.Length, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        for (long written = 0; written < bytes;)
        {
            var count = (int)Math.Min(chunk.Length, bytes - written);
            await file.WriteAsync(chunk.AsMemory(0, count), deadline.Token); written += count;
        }
        await file.FlushAsync(deadline.Token);
        Sources.Add(item.CapturedFacts.ItemId, (path, declaredLength ?? bytes));
    }

    public ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(DiskOutputPreparationRequest prep, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var descriptor = Sources[prep.Item.ReviewedFacts.ItemId];
        FileStream? file = null;
        try
        {
            // This fixture owner opens once and transfers the pinned handle, never a path descriptor to publisher.
            file = new FileStream(descriptor.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var lease = FinishedDiskOutputArtifact.BorrowLocal(prep, file, descriptor.Length, _ =>
            { Interlocked.Increment(ref HoldsReleased); return ValueTask.CompletedTask; });
            LastHandle = file; file = null; Acquired.Add(lease); OnAcquire?.Invoke(lease);
            return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease));
        }
        finally { file?.Dispose(); }
    }

    internal DiskOutputRequest Request(DiskOutputDestination destination, params OutputSelectionItem[] items) =>
        new(Guid.NewGuid(), OutputFixtures.Plan(items), destination);
    internal string PublishedPath(DiskPublishedFile file) => Path.Combine(Target, file.LogicalFileName);
    internal static async Task<byte[]> HashAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        return await SHA256.HashDataAsync(stream, deadline.Token);
    }
    internal void AssertClean(LocalDiskOutputPublisher publisher)
    {
        Assert.Empty(Directory.EnumerateFiles(Target, ".docview-output-*.tmp"));
        var counters = publisher.Counters;
        Assert.Equal(0, counters.ActiveLeases); Assert.Equal(0, counters.ReservedStagingBytes);
        Assert.Equal(0, counters.StagingFiles); Assert.Equal(0, counters.AdmittedJobs); Assert.Equal(0, counters.UncertainCommits);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var lease in Acquired) { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await lease.ReleaseAsync(deadline.Token); }
        var absolute = Path.GetFullPath(Root);
        if (!absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(absolute).StartsWith("DocView-B14-", StringComparison.Ordinal)) throw new InvalidOperationException("Invalid fixture cleanup root.");
        Directory.Delete(absolute, recursive: true);
    }
}
