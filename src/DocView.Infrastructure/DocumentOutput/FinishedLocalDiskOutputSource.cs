using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Связывает точные локальные подготовки с существующей границей готовых дескрипторов и удержаний сохранения.</summary>
/// <remarks>The trusted preparation owner produced these descriptors from the reviewed plan and retains
/// their original leases until workflow cleanup completes. This immutable binding map owns no files,
/// does not reopen paths, render, audit or grant rights. The workflow owns each successfully transferred
/// borrow; provider shutdown must follow both workflow cleanup and original output lease disposal.</remarks>
public sealed class FinishedLocalDiskOutputSource : IDiskOutputArtifactSource
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly DiskOutputRequest request;
    private readonly ImmutableDictionary<Guid, DocumentSaveArtifact> finished;

    /// <summary>Связывает проверенный локальный набор PDF/TIFF с фактическими защищёнными подготовленными файлами независимого владения.</summary>
    /// <remarks>No I/O or ownership transfer occurs here. Archive/original-file requests, missing/extra items,
    /// aliased artifacts and inconsistent format/page counts are rejected before a borrow can be acquired.</remarks>
    public FinishedLocalDiskOutputSource(ProcessEditingArtifactProvider provider, DiskOutputRequest request,
        IReadOnlyDictionary<Guid, DocumentSaveArtifact> finishedByItem)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.request = request ?? throw new ArgumentNullException(nameof(request));
        ArgumentNullException.ThrowIfNull(finishedByItem);
        if (request.Plan is null || request.Plan.Transport != OutputTransport.Download ||
            request.Plan.Items.IsEmpty || request.Plan.Items.Length > ProcessEditingArtifactProvider.MaximumRetainedArtifacts ||
            finishedByItem.Count != request.Plan.Items.Length)
            throw new ArgumentException("An exact bounded local output batch is required.");
        var bindings = ImmutableDictionary.CreateBuilder<Guid, DocumentSaveArtifact>();
        var tokens = new HashSet<Guid>();
        foreach (var item in request.Plan.Items)
        {
            if (item.ReviewedFacts.Source is not LocalOutputSource || item.ContentKind != OutputContentKind.Paged ||
                !finishedByItem.TryGetValue(item.ReviewedFacts.ItemId, out var artifact) || artifact is null)
                throw new ArgumentException("A finished local paged item is required.");
            artifact.Validate();
            if (artifact.Format != item.Format || artifact.Pages != item.Pages.Length || !tokens.Add(artifact.Token))
                throw new ArgumentException("Finished output does not match the reviewed item.");
            bindings.Add(item.ReviewedFacts.ItemId, artifact);
        }
        finished = bindings.ToImmutable();
    }

    /// <summary>Атомарно передаёт готовый дескриптор, проверенный поставщиком, без изменения исходного владения источником.</summary>
    /// <remarks>Provider acquisition has its existing finite deadline and reader reservation. Cancellation or
    /// constructor failure before transfer disposes the borrow; after transfer workflow must release it.
    /// A different request/item cannot reuse this binding even if it repeats the same scalar identifiers.</remarks>
    public async ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(
        DiskOutputPreparationRequest preparation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (preparation is null || !ReferenceEquals(preparation.Request, request) ||
            !request.Plan.Items.Any(item => ReferenceEquals(item, preparation.Item)) ||
            !finished.TryGetValue(preparation.Item.ReviewedFacts.ItemId, out var artifact))
            return DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(DiskOutputIssue.ProtocolViolation);
        await using var borrow = await provider.BorrowFinishedSaveArtifactAsync(artifact, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var lease = borrow.Transfer((stream, length, release) =>
            FinishedDiskOutputArtifact.BorrowLocal(preparation, stream, length, release));
        return DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease);
    }
}
