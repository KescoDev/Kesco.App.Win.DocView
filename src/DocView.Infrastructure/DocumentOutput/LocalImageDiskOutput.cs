using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Связывает исходный маршрут ImageFolder с существующими планированием, подготовкой средствами формата и локальным публикатором.</summary>
/// <remarks>No archive IDs, audit or universal free-file rights are fabricated. One immediate-admission operation,
/// sixteen source slots, existing provider byte/worker limits and a five-minute operation deadline bound work.
/// Provider/publisher are borrowed and outlive successful disposal; this owner retains original/prepared leases
/// and the same quarantined workflow. It never modifies user originals or replays an unknown publication.</remarks>
public sealed class LocalImageDiskOutput : ILocalImageDiskOutput, IDiskOutputReleaseFacts
{
    private sealed record Source(IEditingArtifactLease Lease, OutputSelectionItem Item);
    private readonly ProcessEditingArtifactProvider provider;
    private readonly LocalDiskOutputPublisher publisher;
    private readonly ILogger<DiskOutputWorkflow>? logger;
    private readonly Dictionary<Guid, Source> sources = [];
    private readonly List<IEditingArtifactLease> outputs = [];
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private DiskOutputWorkflow? workflow;
    private DiskOutputBatchResult? lastBatch;
    private bool unconfirmed;
    private volatile bool closing;

    /// <summary>Заимствует существующих технических владельцев без открытия пути, запуска задания и получения прав.</summary>
    public LocalImageDiskOutput(ProcessEditingArtifactProvider provider, LocalDiskOutputPublisher publisher,
        ILogger<DiskOutputWorkflow>? logger = null)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        this.logger = logger;
    }

    /// <inheritdoc />
    public async Task<OutputSelectionItem> ImportAsync(EditingImportSelection selection, string displayName, CancellationToken token)
    {
        using var deadline = Deadline(token);
        await EnterAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            if (sources.Count >= 16 || workflow is not null || outputs.Count != 0 || unconfirmed)
                throw new DiskOutputFilesystemException(DiskOutputIssue.CapacityExceeded);
            if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 1024)
                throw new ArgumentException("A bounded display name is required.");
            var lease = await provider.OpenImportAsync(selection, deadline.Token).ConfigureAwait(false);
            // Регистрируем до создания представления метаданных, чтобы любая его ошибка оставляла собственную цель очистки.
            outputs.Add(lease);
            var pages = lease.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), lease.Id,
                index, geometry, new(0), geometry.Bounds)).ToImmutableArray();
            var graph = new DocumentEditingState(pages, lease.PreferredOutput).Snapshot();
            var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.ImageFolder),
                Guid.NewGuid(), graph.Revision, true, new(true, true, true), new(true, false, false));
            var name = new OutputNameSelection(displayName, null, true, AutomaticName(displayName), true, 0, "");
            var item = new OutputSelectionItem(facts, true, name, OutputContentKind.Paged, graph,
                [new(lease.Id, lease.NativePages.Length)], OutputPageChoice.All, []);
            sources.Add(facts.ItemId, new(lease, item)); outputs.Remove(lease);
            return item;
        }
        finally { operation.Release(); }
    }

    /// <inheritdoc />
    public async Task<OutputPlanResult> ReviewAsync(OutputSelection selection, CancellationToken token)
    {
        using var deadline = Deadline(token);
        await EnterAsync(deadline.Token).ConfigureAwait(false);
        try { return await ReviewCoreAsync(selection, deadline.Token).ConfigureAwait(false); }
        finally { operation.Release(); }
    }

    /// <inheritdoc />
    public async Task<LocalImageDiskOutputResult> ExecuteAsync(OutputSelection selection, DiskOutputDestination destination, CancellationToken token)
    {
        using var deadline = Deadline(token);
        await EnterAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            var review = await ReviewCoreAsync(selection, deadline.Token).ConfigureAwait(false);
            if (review.Plan is not { } plan) return new(review, null, DiskOutputIssue.None, workflow is not null || outputs.Count != 0);
            if (workflow is not null || outputs.Count != 0 || unconfirmed) return new(review, null, DiskOutputIssue.CleanupRequired, true);
            lastBatch = null;
            var request = new DiskOutputRequest(Guid.NewGuid(), plan, destination);
            var descriptors = new Dictionary<Guid, DocumentSaveArtifact>();
            try
            {
                foreach (var item in plan.Items)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    var source = sources[item.ReviewedFacts.ItemId];
                    var graph = new DocumentEditingSnapshot(item.ReviewedFacts.EditingRevision, item.Pages,
                        item.Format!.Value, false, false, false, false, item.Annotations);
                    var output = await provider.PrepareNativeOutputAsync(graph, [source.Lease], deadline.Token).ConfigureAwait(false);
                    outputs.Add(output);
                    var descriptor = new DocumentSaveArtifact(output.Id, output.PreferredOutput,
                        output.NativePages.Length, output.Bytes, output.Sha256);
                    descriptor.Validate(); descriptors.Add(item.ReviewedFacts.ItemId, descriptor);
                }
                var finished = new FinishedLocalDiskOutputSource(provider, request, descriptors);
                workflow = new(finished, publisher, this, logger: logger);
                lastBatch = await workflow.ExecuteAsync(request, deadline.Token).ConfigureAwait(false);
                unconfirmed = lastBatch.Items.Any(item => item.Publication.Status == DiskOutputStatus.Unknown);
                var clean = await CleanupAsync().ConfigureAwait(false);
                return new(review, lastBatch, clean ? DiskOutputIssue.None : DiskOutputIssue.CleanupRequired, !clean || unconfirmed);
            }
            catch (OperationCanceledException)
            {
                unconfirmed |= workflow is not null && lastBatch is null;
                bool clean = await CleanupAsync().ConfigureAwait(false);
                return new(review, lastBatch, token.IsCancellationRequested ? DiskOutputIssue.Cancelled : DiskOutputIssue.TimedOut, !clean || unconfirmed);
            }
            catch (Exception)
            {
                unconfirmed |= workflow is not null && lastBatch is null;
                bool clean = await CleanupAsync().ConfigureAwait(false);
                return new(review, lastBatch, DiskOutputIssue.DependencyFailure, !clean || unconfirmed);
            }
        }
        finally { operation.Release(); }
    }

    private async Task<OutputPlanResult> ReviewCoreAsync(OutputSelection selection, CancellationToken token)
    {
        if (selection is null || selection.Transport != OutputTransport.Download || selection.Items.IsDefault || selection.Items.Length > 16)
            return OutputPlanResult.Refuse(OutputPlanStatus.InvalidSelection, OutputPlanIssue.InvalidShape);
        var facts = ImmutableArray.CreateBuilder<OutputItemFacts>();
        foreach (var item in selection.Items)
        {
            if (item is null || item.CapturedFacts is null)
                return OutputPlanResult.Refuse(OutputPlanStatus.InvalidSelection, OutputPlanIssue.InvalidShape);
            if (!item.IsSelected) continue;
            if (!sources.TryGetValue(item.CapturedFacts.ItemId, out var source) || item.Editing is null ||
                item.Artifacts.IsDefault || item.Artifacts.Length != 1 || item.Artifacts[0] is null || item.Artifacts[0].ArtifactId != source.Lease.Id ||
                item.Editing.Pages.IsDefault || item.Editing.Pages.Any(page => page is null || page.ArtifactId != source.Lease.Id))
                return OutputPlanResult.Refuse(OutputPlanStatus.ReviewRequired, OutputPlanIssue.SourceChanged);
            facts.Add(await CurrentAsync(source, token).ConfigureAwait(false));
        }
        return OutputPlanReview.Review(selection, OutputFactsReadResult.Completed(facts.ToImmutable()), token);
    }

    private async Task<OutputItemFacts> CurrentAsync(Source source, CancellationToken token) =>
        source.Item.CapturedFacts with { Available = !closing && await provider.IsCacheSourceCurrentAsync(source.Lease, token).ConfigureAwait(false) };

    /// <summary>Перепроверяет неизменное подтверждение зарегистрированного источника этого маршрута непосредственно перед фиксацией публикатора.</summary>
    /// <remarks>Only the active workflow calls this while operation admission is held; no UI-supplied rights are reused.</remarks>
    async ValueTask<OutputFactsReadResult> IDiskOutputReleaseFacts.ReadAsync(OutputPlanItem item, CancellationToken token) =>
        sources.TryGetValue(item.ReviewedFacts.ItemId, out var source)
            ? OutputFactsReadResult.Completed([await CurrentAsync(source, token).ConfigureAwait(false)])
            : OutputFactsReadResult.Unavailable();

    /// <inheritdoc />
    public async Task<LocalImageDiskOutputRecovery> RecoverCleanupAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        if (!await operation.WaitAsync(0, deadline.Token).ConfigureAwait(false)) return new(false, []);
        try
        {
            var observations = ImmutableArray.CreateBuilder<DiskOutputItemResult>();
            if (lastBatch is { } batch)
                foreach (var item in batch.Items.Where(item => item.Publication.Status == DiskOutputStatus.Unknown))
                    observations.Add(item with { Publication = await publisher.ReconcileAsync(batch.OperationId, item.ItemId, deadline.Token).ConfigureAwait(false) });
            if (workflow is not null) _ = await workflow.RecoverCleanupAsync().ConfigureAwait(false);
            if (lastBatch is not null) unconfirmed = observations.Any(item => item.Publication.Status == DiskOutputStatus.Unknown);
            return new(await CleanupAsync().ConfigureAwait(false) && !unconfirmed, observations.ToImmutable());
        }
        finally { operation.Release(); }
    }

    // Failed physical release retains the same owner; it cannot be replaced by a fresh successful instance.
    private async Task<bool> CleanupAsync()
    {
        if (workflow is not null)
        {
            try { await workflow.DisposeAsync().ConfigureAwait(false); workflow = null; }
            catch { return false; }
        }
        foreach (var lease in outputs.ToArray())
            try { await lease.DisposeAsync().ConfigureAwait(false); outputs.Remove(lease); } catch { }
        return outputs.Count == 0;
    }

    private CancellationTokenSource Deadline(CancellationToken token)
    {
        var result = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        result.CancelAfter(TimeSpan.FromMinutes(5)); return result;
    }

    private async Task EnterAsync(CancellationToken token)
    {
        if (!await operation.WaitAsync(0, token).ConfigureAwait(false)) throw new DiskOutputFilesystemException(DiskOutputIssue.Busy);
        if (closing) { operation.Release(); throw new ObjectDisposedException(nameof(LocalImageDiskOutput)); }
    }

    /// <summary>Общее платформенное представление существующих правил автоматических имён локальных и архивных файлов.</summary>
    internal static string AutomaticName(string displayName)
    {
        string stem = Path.GetFileNameWithoutExtension(displayName);
        var invalid = Path.GetInvalidFileNameChars();
        stem = new string(stem.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).TrimEnd(' ', '.');
        if (string.IsNullOrEmpty(stem)) stem = "image";
        string first = stem.Split('.')[0];
        if (first.Equals("CON", StringComparison.OrdinalIgnoreCase) || first.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            first.Equals("AUX", StringComparison.OrdinalIgnoreCase) || first.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
            first.Length == 4 && (first.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || first.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsDigit(first[3]))
            stem = "_" + stem;
        return stem;
    }

    /// <summary>Отменяет единственную операцию и дожидается её до освобождения собственных подготовок и импортированных снимков.</summary>
    /// <remarks>Failed cleanup throws and retains references for explicit recovery/repeated close. Borrowed
    /// provider/publisher must not be disposed by composition until this method succeeds.</remarks>
    public async ValueTask DisposeAsync()
    {
        closing = true; lifetime.Cancel();
        if (!await operation.WaitAsync(TimeSpan.FromMinutes(6)).ConfigureAwait(false))
            throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
        try
        {
            if (!await CleanupAsync().ConfigureAwait(false)) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
            foreach (var pair in sources.ToArray())
                try { await pair.Value.Lease.DisposeAsync().ConfigureAwait(false); sources.Remove(pair.Key); } catch { }
            if (sources.Count != 0) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
        }
        finally { operation.Release(); }
    }
}
