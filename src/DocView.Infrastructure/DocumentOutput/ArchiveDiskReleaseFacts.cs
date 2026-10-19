using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Свежие полная версия и доступность изображения, удерживаемое подтверждение источника и независимые права Download из существующих интерфейсов.</summary>
/// <remarks>One immutable exact-origin capture map, not a new SQL workflow/cache. Read permission is separate from editing.
/// Caller owns source leases and all tasks; each observation has a ten-second deadline. Missing/malformed observations
/// never reuse captured authority. A current observation is not a lock against a later external mutation.</remarks>
public sealed class ArchiveDiskReleaseFacts : IDiskOutputReleaseFacts
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly IDocumentContentReader content;
    private readonly DocumentReleaseAdmission admission;
    private readonly DocumentReadContext origin;
    private readonly ImmutableDictionary<Guid, DocumentReadContext>? origins;
    private readonly ImmutableDictionary<Guid, (DocumentImageMetadata Image, IEditingArtifactLease Lease)> sources;
    private readonly ImmutableDictionary<Guid, (long Revision, IEditingArtifactLease Lease)>? preparedSources;

    /// <summary>Заимствует точные существующие интерфейсы чтения и источники; фиксирует полные неизменные метаданные, а не идентичность по имени и размеру файла.</summary>
    public ArchiveDiskReleaseFacts(ProcessEditingArtifactProvider provider, IDocumentContentReader content,
        DocumentReleaseAdmission admission, DocumentReadContext origin,
        IReadOnlyDictionary<Guid, (DocumentImageMetadata Image, IEditingArtifactLease Lease)> sources,
        IReadOnlyDictionary<Guid, DocumentReadContext>? origins = null,
        IReadOnlyDictionary<Guid, (long Revision, IEditingArtifactLease Lease)>? preparedSources = null)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.content = content ?? throw new ArgumentNullException(nameof(content));
        this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.origin = origin ?? throw new ArgumentNullException(nameof(origin));
        ArgumentNullException.ThrowIfNull(sources);
        if (origins is not null && (origins.Count != sources.Count ||
            origins.Any(pair => !sources.ContainsKey(pair.Key) || pair.Value is null or SimulatorDocumentContext)))
            throw new ArgumentException("Exact native read origins required.", nameof(origins));
        this.origins = origins?.ToImmutableDictionary();
        if (sources.Count is < 1 or > 16 || sources.Any(p => p.Key == Guid.Empty || p.Value.Image is null || p.Value.Lease is null ||
            p.Value.Image.DocumentId <= 0 || p.Value.Image.ImageId <= 0 || p.Value.Image.Bytes != p.Value.Lease.Bytes ||
            p.Value.Image.Pages != p.Value.Lease.NativePages.Length ||
            p.Value.Image.Format != (p.Value.Lease.PreferredOutput == EditingOutputFormat.Pdf ? "PDF" : "TIF")))
            throw new ArgumentException("Exact bounded archive captures required.");
        this.sources = sources.ToImmutableDictionary();
        if (preparedSources is not null && (preparedSources.Count != sources.Count || preparedSources.Any(pair =>
            !sources.ContainsKey(pair.Key) || pair.Value.Revision < 0 || pair.Value.Lease is null)))
            throw new ArgumentException("Exact prepared editor sources required.", nameof(preparedSources));
        this.preparedSources = preparedSources?.ToImmutableDictionary();
    }

    /// <inheritdoc />
    public async ValueTask<OutputFactsReadResult> ReadAsync(OutputPlanItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item); cancellationToken.ThrowIfCancellationRequested();
        if (item.ReviewedFacts.Source is not ArchiveOutputSource archive || !sources.TryGetValue(item.ReviewedFacts.ItemId, out var captured) ||
            archive.DocumentId != captured.Image.DocumentId || archive.ImageId != captured.Image.ImageId)
            return OutputFactsReadResult.Unavailable();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var current = await content.ReadAsync(origins is null ? origin : origins[item.ReviewedFacts.ItemId], archive.DocumentId, deadline.Token).ConfigureAwait(false);
            if (current is null) return OutputFactsReadResult.Unavailable();
            if (current.DocumentId != archive.DocumentId || current.Images.Count > DocumentContentCatalog.MaximumVariants ||
                current.Images.Any(image => image.DocumentId != archive.DocumentId) ||
                current.Images.Select(image => image.ImageId).Distinct().Count() != current.Images.Count) return OutputFactsReadResult.Unavailable();
            bool available = current.Images.SingleOrDefault(image => image.ImageId == archive.ImageId) == captured.Image &&
                await provider.IsCacheSourceCurrentAsync(captured.Lease, deadline.Token).ConfigureAwait(false);
            var rights = await admission.ReadRightsAsync(archive.DocumentId, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            if (!rights.Succeeded) return rights.Issue == DocumentReleaseIssue.TimedOut ? OutputFactsReadResult.TimedOut() : OutputFactsReadResult.Unavailable();
            var output = preparedSources is null ? (Revision: 0L, Lease: captured.Lease) : preparedSources[item.ReviewedFacts.ItemId];
            if (preparedSources is not null)
                available &= await provider.IsCacheSourceCurrentAsync(output.Lease, deadline.Token).ConfigureAwait(false);
            bool supported = item.ContentKind == OutputContentKind.Paged && item.Artifacts.Length == 1 &&
                item.Artifacts[0].ArtifactId == output.Lease.Id && item.Artifacts[0].PageCount == output.Lease.NativePages.Length &&
                item.ReviewedFacts.EditingRevision == output.Revision && item.Pages.All(page => page.ArtifactId == output.Lease.Id) &&
                (item.Format != EditingOutputFormat.Pdf || item.Pages.Length <= 1024);
            var value = rights.Value!;
            return OutputFactsReadResult.Completed([item.ReviewedFacts with
            {
                Available = available, Rights = new(value.CanDownload, value.CanEmail, value.CanPrint),
                SupportedTransports = new(supported, false, false)
            }]);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return OutputFactsReadResult.TimedOut(); }
        catch (Exception) { return OutputFactsReadResult.Unavailable(); }
    }
}
