using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingSession
{
    private readonly Dictionary<int, int> thumbnailRotations = [];
    private Guid thumbnailSource;

    private async Task PrepareThumbnailRotationsAsync(PrepareEditingThumbnails request, CancellationToken token)
    {
        if (request.Pages.IsDefault || request.Pages.Length > ThumbnailImageLoad.MaximumBatch || request.Pages.Any(x => x == Guid.Empty))
            throw new ArgumentException("Invalid thumbnail preparation.");
        var state = Capture().Graph;
        var pages = request.Pages.Distinct().Select(id => state.Pages.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException("Unknown thumbnail page.")).ToArray();
        if (request.Refresh)
            foreach (var page in pages.Where(x => x.ArtifactId == thumbnailSource)) thumbnailRotations.Remove(page.SourcePageIndex);
        if (access is null) return; // Local/imported sources have no DB view rotations.
        var missing = pages.Where(x => x.IsIncluded && x.ArtifactId == thumbnailSource && !thumbnailRotations.ContainsKey(x.SourcePageIndex))
            .Select(x => x.SourcePageIndex).Distinct().ToArray();
        if (missing.Length == 0) return;
        var values = await sourceAuthority.ReadThumbnailRotationsAsync(missing, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (values.Any(x => !missing.Contains(x.Key) || x.Value is < 0 or > 3)) throw new InvalidDataException("Invalid thumbnail rotations.");
        foreach (int page in missing) thumbnailRotations.Add(page, values.GetValueOrDefault(page));
    }

    private async Task<EditingPage> ThumbnailRenditionAsync(EditingPage page, long revision, CancellationToken token)
    {
        if (access is null || page.ArtifactId != thumbnailSource) return page;
        if (!thumbnailRotations.ContainsKey(page.SourcePageIndex))
            await PrepareThumbnailRotationsAsync(new([page.Id], revision), token).ConfigureAwait(false);
        return page with { Transform = page.Transform with { QuarterTurns = (page.Transform.QuarterTurns + thumbnailRotations[page.SourcePageIndex]) % 4 } };
    }
}
