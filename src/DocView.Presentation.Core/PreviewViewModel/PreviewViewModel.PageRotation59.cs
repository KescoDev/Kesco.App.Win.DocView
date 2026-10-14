using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    // View-only offsets never cross a window, image revision or physical page.
    private readonly Dictionary<(DocumentReadContext Context, int Document, DocumentImageMetadata? Image, int Page), int> pageRotations = [];
    private int RotationForPage(int page) => folder is null ? 0 :
        pageRotations.GetValueOrDefault((folder, documentId, selectedMetadata, page));
    private void RememberPageRotation(int page, int rotation)
    {
        if (folder is null) return;
        var key = (folder, documentId, selectedMetadata, page);
        if(rotation != 0 && pageRotations.Count >= DocView.Domain.DocumentEditingState.MaximumPages && !pageRotations.ContainsKey(key)) {
            var other = pageRotations.Keys.FirstOrDefault(x=>x.Context!=folder || x.Document!=documentId || x.Image!=selectedMetadata);
            if(other.Context is not null) pageRotations.Remove(other);
        }
        if (rotation == 0) pageRotations.Remove(key); else pageRotations[key] = rotation;
    }
    private async Task RotateRequestedPageAsync(int delta)
    {
        if (Frame is null || IsContentBusy || IsTransitionBusy) return;
        int page = NavigationPageIndex;
        int rotation = (RotationForPage(page) + delta + 4) % 4;
        RememberPageRotation(page, rotation);
        Task thumbnail = thumbnails is { } lane && folder is { } context && selectedMetadata is { } image
            ? lane.SetPageRotationAsync(context, image, page, rotation) : Task.CompletedTask;
        await Task.WhenAll(LoadAsync(page, rotation, requestedResolution), thumbnail);
    }
}
