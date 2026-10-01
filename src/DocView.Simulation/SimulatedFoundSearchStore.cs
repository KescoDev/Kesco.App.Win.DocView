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
    private readonly IReadOnlyDictionary<int, HashSet<int>> visibleWork;
    private readonly int currentEmployeeId;
    private readonly IReadOnlyDictionary<int, SimulatedDistributionEvent[]> distributionEvents;
    private HashSet<int> found = [];

    /// <summary>Creates an isolated catalog, visible-work/distribution snapshots and optional pre-commit failure hook.</summary>
    /// <remarks>visibleWork emulates already-filtered view rows, not production permission rules.
    /// Memberships and distribution events are copied and owned by this store; the caller supplies authorized rows.
    /// currentEmployeeId resolves the dynamic work criterion independently of explicit employees.</remarks>
    public SimulatedFoundSearchStore(IEnumerable<FoundDocument> documents, Func<CancellationToken, Task>? beforeCommit = null,
        IEnumerable<(int DocumentId, int EmployeeId)>? visibleWork = null, int currentEmployeeId = 1,
        IEnumerable<SimulatedDistributionEvent>? distributionEvents = null)
    {
        if (currentEmployeeId <= 0) throw new ArgumentOutOfRangeException(nameof(currentEmployeeId));
        this.documents = documents.ToDictionary(x => x.DocumentId);
        this.beforeCommit = beforeCommit ?? (_ => Task.CompletedTask);
        this.currentEmployeeId = currentEmployeeId;
        this.visibleWork = (visibleWork ?? []).GroupBy(x => x.EmployeeId).ToDictionary(x => x.Key, x => x.Select(row => row.DocumentId).ToHashSet());
        this.distributionEvents = (distributionEvents ?? []).GroupBy(x => x.DocumentId).ToDictionary(x => x.Key, x => x.ToArray());
    }
    /// <inheritdoc />
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token) =>
        SearchCriteriaAsync(new([new DocumentIdsCriterion(request.DocumentIds)], request.Mode), token);

    /// <inheritdoc />
    public async Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var matches = documents.Keys.ToHashSet();
            foreach (var criterion in request.Criteria)
            {
                token.ThrowIfCancellationRequested();
                if (criterion is DocumentIdsCriterion ids)
                {
                    if (ids.RequireAll && ids.Ids.Count > 1) matches.Clear();
                    else matches.IntersectWith(ids.Ids);
                }
                else if (criterion is DocumentWorkCriterion work)
                {
                    if (visibleWork.TryGetValue(work.EmployeeId ?? currentEmployeeId, out var workIds)) matches.IntersectWith(workIds);
                    else matches.Clear();
                }
                else if (criterion is ImageDistributionCriterion distribution)
                {
                    var matcher = new SimulatedDistributionMatcher(distribution);
                    matches.RemoveWhere(id => !matcher.Matches(distributionEvents.TryGetValue(id, out var events) ? events : []));
                }
                else matches.RemoveWhere(id => !Matches(documents[id], criterion));
            }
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
    /// <summary>Emulates supported predicates only; production permissions/collation are not simulated.</summary>
    private static bool Matches(FoundDocument document, DocumentCriterion criterion) => criterion switch
    {
        DocumentIdsCriterion ids => ids.RequireAll ? ids.Ids.All(id => id == document.DocumentId) : ids.Ids.Contains(document.DocumentId),
        DocumentDateCriterion { Missing: true } => document.DocumentDate is null,
        DocumentDateCriterion date => document.DocumentDate is { } value &&
            (date.From is null || value >= date.From) && (date.Until is null || value < date.Until),
        _ => throw new ArgumentException("Unsupported synthetic criterion.", nameof(criterion))
    };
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
