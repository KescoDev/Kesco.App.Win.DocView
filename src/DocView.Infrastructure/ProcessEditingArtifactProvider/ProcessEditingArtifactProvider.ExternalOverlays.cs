using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessEditingArtifactProvider
{
    /// <summary>Prepares a captured page graph with independently frozen DB appearances; grants no archive/save authority.</summary>
    public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, ImmutableDictionary<Guid, NativeExternalPageOverlays> externalOverlays, CancellationToken token)
    {
        if (sources.IsDefaultOrEmpty || sources.Length > DocumentEditingSession.MaximumArtifacts || graph?.Revision is null or < 0)
            throw new ArgumentException("Invalid native output source graph.");
        var frozen = FreezeExternalOverlays(graph, externalOverlays, token);
        return RunPreparationAsync(ct => PrepareOutputCoreAsync(graph, sources, ct, externalOverlays: frozen), token, nativeOutput: true);
    }

    /// <summary>Preserves the existing actual audit mark while adding the captured read-only output appearances.</summary>
    public Task<IEditingArtifactLease> PrepareMarkedNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, NativeArchiveReleaseMark mark,
        ImmutableDictionary<Guid, NativeExternalPageOverlays> externalOverlays, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(mark); mark.Validate();
        if (sources.IsDefaultOrEmpty || sources.Length > DocumentEditingSession.MaximumArtifacts || graph?.Revision is null or < 0)
            throw new ArgumentException("Invalid native output source graph.");
        var frozen = FreezeExternalOverlays(graph, externalOverlays, token);
        return RunPreparationAsync(ct => PrepareOutputCoreAsync(graph, sources, ct, mark, frozen), token, nativeOutput: true);
    }

    private static ImmutableDictionary<Guid, NativeExternalPageOverlays> FreezeExternalOverlays(DocumentEditingSnapshot graph,
        ImmutableDictionary<Guid, NativeExternalPageOverlays> externalOverlays, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(graph); ArgumentNullException.ThrowIfNull(externalOverlays);
        if (graph.Pages.IsDefaultOrEmpty || graph.Pages.Length > DocumentEditingState.MaximumPages || graph.Pages.Any(page => page is null))
            throw new ArgumentException("Invalid captured output page graph.");
        var ids = graph.Pages.Select(page => page.Id).ToHashSet();
        if (ids.Count != graph.Pages.Length || externalOverlays.Keys.Any(id => !ids.Contains(id)))
            throw new ArgumentException("External overlay page identity mismatch.");
        var result = ImmutableDictionary.CreateBuilder<Guid, NativeExternalPageOverlays>(); long bytes = 0; int stamps = 0;
        foreach (var page in graph.Pages.Where(page => page.IsIncluded))
        {
            token.ThrowIfCancellationRequested();
            if (!externalOverlays.TryGetValue(page.Id, out var value)) continue;
            ArgumentNullException.ThrowIfNull(value); value.Validate();
            if (!Enum.IsDefined(page.StampOutput)) throw new ArgumentException("Invalid captured stamp output policy.");
            var copied = ImmutableArray.CreateBuilder<EncodedStampLayer>();
            if (page.StampOutput == EditingStampOutput.Burn && !value.Stamps.IsDefaultOrEmpty)
                foreach (var stamp in value.Stamps)
                {
                    token.ThrowIfCancellationRequested(); bytes = checked(bytes + stamp.Encoded.Length); stamps++;
                    if (bytes > NativeOutputProtocol.MaximumOverlayEncodedBytes || stamps > NativeOutputProtocol.MaximumOverlayStamps)
                        throw new DocumentContentException("Ресурсы штампов превышают бюджет подготовки файла.");
                    copied.Add(stamp with { Encoded = stamp.Encoded.ToArray() });
                }
            var capture = value with { Stamps = copied.ToImmutable() };
            if (capture.HasContent) result.Add(page.Id, capture);
        }
        return result.ToImmutable();
    }
}
