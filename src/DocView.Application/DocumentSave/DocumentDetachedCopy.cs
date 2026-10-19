using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Independently owned sealed copy opened by the SavePart Don't save/Open copy continuation.</summary>
/// <remarks>Created only after native preparation transfers a new lease, never borrowing the original
/// editor or remainder file. Presentation owns this handle and closes it before the shared renderer/provider.
/// It supplies lazy metadata/page previews; archive permissions and an editable local-draft contract are not
/// inferred from this handle. No full-page cache, SQL, file replacement, source cleanup or dirty checkpoint.
/// One active/eight waiting page jobs, two-minute deadline and joined close cancellation. Preview pixels
/// transfer to the caller as immutable display buffers; no file path or lease escapes the owner.</remarks>
public sealed class DocumentDetachedCopy : IAsyncDisposable
{
    private readonly IEditingArtifactLease lease;
    private readonly IEditingArtifactRenderer renderer;
    private readonly ILogger logger;
    private readonly Action closed;
    private readonly ImmutableArray<EditingPage> pages;
    // Protects admission and close observation; no renderer or disposal callback runs under this lock.
    private readonly object sync = new();
    private readonly HashSet<Task> observations = [];
    private readonly CancellationTokenSource lifetime = new();
    // Keeps native rendering and lease disposal exclusive; bounds waiting work separately.
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task? shutdown;
    private int admitted;
    private bool disposed;

    /// <summary>Accepts a newly validated copy lease; caller transfers ownership only on successful return.</summary>
    internal DocumentDetachedCopy(Guid firstOperationId, IEditingArtifactLease lease, IEditingArtifactRenderer renderer,
        ILogger logger, Action closed)
    {
        this.lease = lease; this.renderer = renderer; this.logger = logger; this.closed = closed;
        FirstOperationId = firstOperationId; Id = Guid.NewGuid();
        pages = lease.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), lease.Id, index,
            geometry, new(0), geometry.Bounds)).ToImmutableArray();
    }

    /// <summary>Private lifetime identity for window ownership, not a saved document or image ID.</summary>
    public Guid Id { get; }
    /// <summary>Original selected-page save whose success remains independent of this copy's close or failures.</summary>
    public Guid FirstOperationId { get; }
    /// <summary>Inspected copy page count; no thumbnail/pixel work is performed when it is read.</summary>
    public int PageCount => pages.Length;
    /// <summary>Actual supported native copy format, independent of display rendering.</summary>
    public EditingOutputFormat Format => lease.PreferredOutput;
    /// <summary>Checks an adapter candidate's ownership alias without exposing this copy's private lease.</summary>
    internal bool Owns(IEditingArtifactLease candidate) => ReferenceEquals(lease, candidate);
    /// <summary>Returns source geometry for one zero-based copy page without decoding its pixels.</summary>
    public EditingPageGeometry GetPageGeometry(int pageIndex) => pages[pageIndex].Geometry;

    /// <summary>Renders one copy page at bounded dimensions; caller awaits the task and owns its immutable display pixels.</summary>
    public Task<PageFrame> RenderAsync(int pageIndex, int maximumWidth, int maximumHeight, CancellationToken token)
    {
        if (pageIndex < 0 || pageIndex >= pages.Length || maximumWidth is <= 0 or > 4096 || maximumHeight is <= 0 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (Interlocked.Increment(ref admitted) > 9)
        { Interlocked.Decrement(ref admitted); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        TaskCompletionSource completion;
        lock (sync)
        {
            if (shutdown is not null)
            { Interlocked.Decrement(ref admitted); throw new ObjectDisposedException(nameof(DocumentDetachedCopy)); }
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); observations.Add(completion.Task);
        }
        return RenderOwnedAsync(pageIndex, maximumWidth, maximumHeight, token, completion);
    }

    private async Task<PageFrame> RenderOwnedAsync(int pageIndex, int width, int height, CancellationToken token, TaskCompletionSource completion)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, deadline.Token);
        bool acquired = false; string outcome = "Failed"; var watch = Stopwatch.StartNew();
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); acquired = true;
            var frame = await renderer.RenderAsync(lease, pages[pageIndex], null, new(), width, height, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (frame is null || frame.Width is <= 0 || frame.Height is <= 0 || frame.Width > width || frame.Height > height ||
                frame.Pixels is null || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
                throw new InvalidDataException("Copy renderer returned an invalid bounded frame.");
            outcome = "Completed"; return frame;
        }
        catch (Exception error)
        { try { logger.LogWarning("Detached copy render {OperationId} failed with {ExceptionType}", Id, error.GetType().Name); } catch { } throw; }
        finally
        {
            if (acquired) gate.Release(); Interlocked.Decrement(ref admitted);
            try { logger.LogDebug("Detached copy render {OperationId} ended with {Outcome} in {ElapsedMs} ms", Id, outcome, watch.ElapsedMilliseconds); } catch { }
            lock (sync) observations.Remove(completion.Task);
            completion.TrySetResult();
        }
    }

    /// <summary>Publishes one close task before cancellation; joins render jobs before disposing its independent lease.</summary>
    /// <remarks>Failed lease disposal keeps ownership and permits an explicit retry; it never deletes the original/remainder.</remarks>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion; Task[] pending;
        lock (sync)
        {
            if (shutdown is not null && (!shutdown.IsFaulted || disposed)) return new(shutdown);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
            pending = observations.ToArray();
        }
        _ = DrainObservedAsync(completion, pending); return new(completion.Task);
    }
    private async Task DrainObservedAsync(TaskCompletionSource completion, Task[] pending)
    {
        try
        {
            try { lifetime.Cancel(); }
            catch (Exception error)
            { try { logger.LogWarning("Detached copy cancellation callback failed with {ExceptionType}", error.GetType().Name); } catch { } }
            await Task.WhenAll(pending).ConfigureAwait(false);
            await lease.DisposeAsync().ConfigureAwait(false);
            gate.Dispose(); lifetime.Dispose(); lock (sync) disposed = true;
            closed(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
    /// <summary>Excludes source metadata and document content from incidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentDetachedCopy);
}
