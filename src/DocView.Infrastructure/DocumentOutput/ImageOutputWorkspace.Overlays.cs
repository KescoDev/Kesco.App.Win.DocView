using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ImageOutputWorkspace
{
    private long overlayBytes;
    private sealed record FrozenImageOverlays(ImmutableDictionary<int, NativeExternalPageOverlays> Pages, long EncodedBytes);
    private async Task<FrozenImageOverlays> CaptureOverlaysAsync(DocumentEditingAccess access, IEditingArtifactLease source,
        IReadOnlyDictionary<int, int> rotations, CancellationToken token)
    {
        if (stampReader is null) throw new DocumentContentException("Не подключено чтение штампов архивного изображения.");
        var state = await stampReader.ReadImageDisplayStateAsync(new(access.Origin, access.Image.DocumentId, access.Image.ImageId), token).ConfigureAwait(false)
            ?? throw new DocumentContentException("Слои архивного изображения недоступны.");
        if (state.Stamps.Count > StampCompositionProtocol.MaximumLayers || state.Stamps.Select(x => x.Overlay.Signature.Id).Distinct().Count() != state.Stamps.Count)
            throw new DocumentContentException("Превышен допустимый набор штампов изображения.");
        var expected = access.Properties.Signatures.Where(x => x.ImageId == access.Image.ImageId && x.Kind is 100 or 101).OrderBy(x => x.Id).ToArray();
        if (!state.Stamps.Select(x => x.Overlay.Signature).OrderBy(x => x.Id).SequenceEqual(expected) ||
            state.IsAnnulled != access.Properties.Signatures.Any(x => x.ImageId == access.Image.ImageId && x.Kind == (byte)DocumentSignatureKind.Annul))
            throw new DocumentContentException("Подписи изображения изменились при подготовке.");
        var rows = new Dictionary<int, List<EncodedStampLayer>>(); ReadOnlyMemory<byte> internalMark = default; long capturedBytes = 0;
        foreach (var stamp in state.Stamps.OrderBy(x => x.Overlay.Signature.Id))
        {
            var signature = stamp.Overlay.Signature;
            if (signature.Page is not > 0 || signature.Page > source.NativePages.Length || signature.X is null || signature.Y is null || signature.Zoom is not > 0 ||
                signature.Kind is not (100 or 101) || signature.Kind == 100 && signature.StampId is not > 0)
                throw new DocumentContentException("Геометрия штампа недоступна.");
            bool isInternal = signature.Kind == 101; ReadOnlyMemory<byte> encoded;
            if (isInternal)
            {
                if (internalMark.IsEmpty) internalMark = await new EmbeddedInternalMarkArtwork().ReadAsync(token).ConfigureAwait(false);
                encoded = internalMark;
            }
            else encoded = stamp.Encoded ?? throw new DocumentContentException("Изображение штампа недоступно или превышает бюджет.");
            if (encoded.Length is < 1 or > StampBitmapProtocol.MaximumEncodedBytes || !isInternal && encoded.Length != stamp.Overlay.ImageBytes)
                throw new DocumentContentException("Не удалось подтвердить изображение штампа.");
            capturedBytes = checked(capturedBytes + encoded.Length);
            if (checked(overlayBytes + capturedBytes) > StampCompositionProtocol.MaximumEncodedBytes) throw new DocumentContentException("Рисунки штампов превышают бюджет выбранного набора.");
            int index = signature.Page.Value - 1;
            if (!rows.TryGetValue(index, out var group)) rows.Add(index, group = []);
            group.Add(new(new(signature.X.Value, signature.Y.Value, rotations.GetValueOrDefault(index) * 90, signature.Rotation ?? 0), isInternal, encoded.ToArray()));
        }
        var pages = ImmutableDictionary.CreateBuilder<int, NativeExternalPageOverlays>();
        foreach (int index in state.IsAnnulled ? Enumerable.Range(0, source.NativePages.Length) : rows.Keys)
        {
            var geometry = source.NativePages[index];
            var space = geometry.Space == EditingCoordinateSpace.PdfPoints ? StampGeometry.PdfPageSpace(geometry.Width, geometry.Height) :
                geometry.DpiX is > 0 && geometry.DpiY is > 0 ? new StampPageSpace(checked((int)geometry.Width), checked((int)geometry.Height), geometry.DpiX.Value, geometry.DpiY.Value) :
                throw new DocumentContentException("Для штампов необходима подтверждённая плотность страницы.");
            var value = new NativeExternalPageOverlays(space, rows.TryGetValue(index, out var group) ? [.. group] : [], state.IsAnnulled);
            value.Validate(); pages.Add(index, value);
        }
        return new(pages.ToImmutable(), capturedBytes);
    }
    private ImmutableDictionary<Guid, NativeExternalPageOverlays> OverlaysFor(OutputPlanItem item)
    {
        var source = sources[item.ReviewedFacts.ItemId];
        return source.Overlays is null ? ImmutableDictionary<Guid, NativeExternalPageOverlays>.Empty : item.Pages
            .Where(x => source.Overlays.Pages.ContainsKey(x.SourcePageIndex))
            .ToImmutableDictionary(x => x.Id, x => source.Overlays.Pages[x.SourcePageIndex]);
    }
    private sealed class OutputOverlayRenderer(ProcessEditingArtifactProvider provider, FrozenImageOverlays snapshot) : IEditingArtifactRenderer, IEditingThumbnailArtifactRenderer
    {
        public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations,
            EditingAnnotationView annotationView, int maxWidth, int maxHeight, CancellationToken token)
        {
            var frame = await provider.RenderAsync(source, page, annotations, annotationView, maxWidth, maxHeight, token).ConfigureAwait(false);
            if (!snapshot.Pages.TryGetValue(page.SourcePageIndex, out var layers)) return frame;
            if (page.StampOutput == EditingStampOutput.Burn && !layers.Stamps.IsEmpty)
            {
                var view = frame.StampView ?? throw new DocumentContentException("Не подтверждена геометрия штампов страницы.");
                if (view.Page != layers.Page) throw new DocumentContentException("Геометрия штампов страницы изменилась.");
                frame = await provider.ComposeStampsAsync(frame, layers.Page, view.PageToFrame, layers.Stamps.Length, Stream(layers.Stamps, token), token).ConfigureAwait(false);
            }
            return frame with { IsAnnulled = layers.IsAnnulled, SourceEvidence = null };
        }
        public Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int maxWidth, int maxHeight, CancellationToken token)
            => provider.RenderThumbnailAsync(source, page, maxWidth, maxHeight, token);
        private static async IAsyncEnumerable<EncodedStampLayer> Stream(ImmutableArray<EncodedStampLayer> layers, [EnumeratorCancellation] CancellationToken token)
        { foreach (var layer in layers) { token.ThrowIfCancellationRequested(); yield return layer; } await Task.CompletedTask; }
    }
}
