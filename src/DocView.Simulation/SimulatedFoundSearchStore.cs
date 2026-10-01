using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>One synthetic operator's persisted found set; emulates DIV-007 without a real database or WPF.</summary>
/// <remarks>Owns its in-memory document catalog and result set. One semaphore protects read/write snapshots;
/// a replacement is built separately and published only after the cancellation check. No schema or production
/// authorization is simulated. Tests may inject a pre-commit failure; callers own and await all tasks.</remarks>
public sealed class SimulatedFoundSearchStore : IFoundSearchStore
{
    // Protects atomic publication of the found set and consistent page snapshots.
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly IReadOnlyDictionary<int, FoundDocument> documents;
    private readonly Func<CancellationToken, Task> beforeCommit;
    private HashSet<int> found = [];

    /// <summary>Creates an isolated synthetic catalog and optional deterministic pre-commit failure/cancellation hook.</summary>
    public SimulatedFoundSearchStore(IEnumerable<FoundDocument> documents, Func<CancellationToken, Task>? beforeCommit = null)
    {
        this.documents = documents.ToDictionary(x => x.DocumentId);
        this.beforeCommit = beforeCommit ?? (_ => Task.CompletedTask);
    }
    /// <inheritdoc />
    public async Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var matches = request.DocumentIds.Where(documents.ContainsKey).ToHashSet();
            var next = new HashSet<int>(found);
            switch (request.Mode)
            {
                case FoundSearchMode.Replace: next = matches; break;
                case FoundSearchMode.Intersect: next.IntersectWith(matches); break;
                case FoundSearchMode.Add: next.UnionWith(matches); break;
            }
            await beforeCommit(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested(); found = next;
            return new(found.Count);
        }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var rows = found.Order().Skip(page.Offset).Take(page.Size + 1).Select(id => documents[id]).ToArray();
            return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
        finally { gate.Release(); }
    }
}
