using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingSession
{
    private readonly Dictionary<int, int> thumbnailRotations = [];
    private Guid thumbnailSource;
    private bool completeDisplayRotations;
    internal void InstallDisplayRotations(IReadOnlyDictionary<int,int> rotations)
    {
        if(access is null) return;
        if(rotations.Any(x => x.Key < 0 || x.Key >= access.Image.Pages || x.Value is < 0 or > 3)) throw new InvalidDataException("Invalid editor display rotations.");
        thumbnailRotations.Clear();
        foreach(var row in rotations) thumbnailRotations.Add(row.Key,row.Value);
        completeDisplayRotations = true;
    }

    private async Task PrepareThumbnailRotationsAsync(PrepareEditingThumbnails request, CancellationToken token)
    {
        if (request.Pages.IsDefault || request.Pages.Length > ThumbnailImageLoad.MaximumBatch || request.Pages.Any(x => x == Guid.Empty))
            throw new ArgumentException("Invalid thumbnail preparation.");
        var state = Capture().Graph;
        var pages = request.Pages.Distinct().Select(id => state.Pages.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException("Unknown thumbnail page.")).ToArray();
        if(completeDisplayRotations) return;
        if (request.Refresh)
            foreach (var page in pages.Where(x => x.ArtifactId == thumbnailSource)) thumbnailRotations.Remove(page.SourcePageIndex);
        if (access is null) return; // У локальных и импортированных источников нет поворотов просмотра из базы данных.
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
        if (!completeDisplayRotations && !thumbnailRotations.ContainsKey(page.SourcePageIndex))
            await PrepareThumbnailRotationsAsync(new([page.Id], revision), token).ConfigureAwait(false);
        return page with { Transform = page.Transform with { QuarterTurns = (page.Transform.QuarterTurns + thumbnailRotations.GetValueOrDefault(page.SourcePageIndex)) % 4 } };
    }
}
