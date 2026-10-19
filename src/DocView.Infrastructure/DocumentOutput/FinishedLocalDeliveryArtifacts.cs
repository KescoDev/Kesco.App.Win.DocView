using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Один точный готовый локальный результат, заимствованный через сохранение; путь и архивный допуск не раскрываются.</summary>
/// <remarks>Consumer borrows Content through its awaited transport action; only the enclosing prepared owner
/// releases it. A stream is never replaced or reopened after acquisition.</remarks>
public sealed record FinishedLocalDeliveryArtifact(Guid ItemId, Stream Content, long Length, string ContentType);

/// <summary>Общее техническое владение независимых потребителей Email и Print, а не разрешение передачи.</summary>
internal sealed class FinishedLocalDeliveryArtifacts : IArchiveMailFinishedHold
{
    private sealed class Hold(Stream stream, Func<CancellationToken, ValueTask> release)
    {
        private bool streamClosed, holdReleased;
        internal async ValueTask ReleaseAsync(CancellationToken token)
        {
            Exception? failure = null;
            if (!streamClosed) try { await stream.DisposeAsync().ConfigureAwait(false); streamClosed = true; } catch (Exception error) { failure = error; }
            if (!holdReleased) try { await release(token).ConfigureAwait(false); holdReleased = true; } catch (Exception error) { failure ??= error; }
            if (failure is not null) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        }
    }
    private readonly List<Hold> holds = [];
    private readonly SemaphoreSlim releasing = new(1, 1);
    public ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts { get; private set; } = [];
    public DeliveryIssue Issue { get; private set; }

    internal static ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> Bind(OutputSelection selection,
        IReadOnlyDictionary<Guid, DocumentSaveArtifact> descriptors, OutputTransport transport)
    {
        ArgumentNullException.ThrowIfNull(selection); ArgumentNullException.ThrowIfNull(descriptors);
        if (selection.Transport != transport || selection.Items.IsDefault || selection.Items.Any(item => item is null))
            throw new ArgumentException("Exact local transport capture required.");
        var selected = selection.Items.Where(item => item.IsSelected).ToArray();
        if (selected.Length is < 1 or > 16 || selected.Length != descriptors.Count)
            throw new ArgumentException("Bounded exact finished bindings required.");
        var review = OutputPlanBuilder.Build(selection, selected.Select(item => item.CapturedFacts).ToImmutableArray());
        if (review.Plan is null && !(transport == OutputTransport.Print && review.Issue == OutputPlanIssue.PrintContractRequired))
            throw new ArgumentException("Invalid local output capture.");
        var ids = new HashSet<Guid>(); var result = ImmutableArray.CreateBuilder<(Guid, DocumentSaveArtifact)>();
        foreach (var item in selected)
        {
            if (item.CapturedFacts.Source is not LocalOutputSource || item.ContentKind != OutputContentKind.Paged || item.Editing is null ||
                !descriptors.TryGetValue(item.CapturedFacts.ItemId, out var descriptor) || descriptor is null)
                throw new ArgumentException("Only finished local paged captures are supported.");
            descriptor.Validate();
            int count = item.PageChoice == OutputPageChoice.Fragment ? 1 : item.Editing.Pages.Count(page => page.IsIncluded &&
                (item.PageChoice == OutputPageChoice.All || item.SelectedPageIds.Contains(page.Id)));
            if (descriptor.Format != item.Editing.Format || descriptor.Pages != count || !ids.Add(descriptor.Token))
                throw new ArgumentException("Finished metadata does not match the exact capture.");
            result.Add((item.CapturedFacts.ItemId, descriptor));
        }
        return result.ToImmutable();
    }

    internal static async ValueTask<FinishedLocalDeliveryArtifacts> AcquireAsync(ProcessEditingArtifactProvider provider,
        ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token)
    {
        var result = new FinishedLocalDeliveryArtifacts(); var artifacts = ImmutableArray.CreateBuilder<FinishedLocalDeliveryArtifact>();
        try
        {
            foreach (var binding in bindings)
            {
                token.ThrowIfCancellationRequested();
                await using var borrow = await provider.BorrowFinishedSaveArtifactAsync(binding.Artifact, token).ConfigureAwait(false);
                var artifact = borrow.Transfer((stream, length, release) =>
                {
                    result.holds.Add(new(stream, release));
                    return new FinishedLocalDeliveryArtifact(binding.Item, stream, length,
                        binding.Artifact.Format == EditingOutputFormat.Pdf ? "application/pdf" : "image/tiff");
                });
                artifacts.Add(artifact);
            }
        }
        catch (OperationCanceledException) { result.Issue = DeliveryIssue.Cancelled; }
        catch (Exception) { result.Issue = DeliveryIssue.PreparationFailed; }
        // Partial acquisition is transferred as a refused owner, so the coordinator retains every cleanup target.
        result.Artifacts = artifacts.ToImmutable(); return result;
    }

    public async ValueTask ReleaseAsync(CancellationToken token)
    {
        if (!await releasing.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            foreach (var hold in holds.ToArray())
                try { await hold.ReleaseAsync(token).ConfigureAwait(false); holds.Remove(hold); } catch { }
            if (holds.Count != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        }
        finally { releasing.Release(); }
    }
    internal static OutputPlanResult RequireReview(OutputSelection selection, OutputFactsReadResult facts, bool print, CancellationToken token)
    {
        var result = OutputPlanReview.Review(selection, facts, token);
        if (result.Plan is not null || print && result.Issue == OutputPlanIssue.PrintContractRequired) return result;
        throw new DeliveryRefusalException(result.Issue switch
        {
            OutputPlanIssue.TransportDenied or OutputPlanIssue.MixedRights => DeliveryIssue.Denied,
            OutputPlanIssue.SourceChanged => DeliveryIssue.SourceChanged,
            OutputPlanIssue.FactsUnavailable or OutputPlanIssue.TransportUnsupported => DeliveryIssue.Unavailable,
            _ => DeliveryIssue.Invalid
        });
    }
}
