using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

public sealed partial class DocumentStampOverlayService
{
    public const long MaximumDisplayImageBytes = 64L * 1024 * 1024;

    /// <summary>Одно ограниченное чтение изображения загружает все слои отображения до допуска навигации по страницам.</summary>
    public Task<IDocumentImageDisplayOverlays> LoadDisplayAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
        => Run("Stamp.DisplayImage",new(context,image.DocumentId,image.ImageId),async ct => {
            if(reader is not IDocumentImageStampReader imageReader) throw new NotSupportedException("Image display stamp provider is required.");
            var state = await imageReader.ReadImageDisplayStateAsync(new(context,image.DocumentId,image.ImageId),ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if(state is null) throw new DocumentContentException("Доступ к штампам изображения отозван.");
            var source = state.Stamps;
            if(source.Count > MaximumStamps || source.Select(x => x.Overlay.Signature.Id).Distinct().Count() != source.Count) throw new InvalidDataException("Invalid image stamp identities.");
            var layers = new Dictionary<int,List<DisplayStampLayer>>();
            ReadOnlyMemory<byte> internalArtwork = default; long bytes = 0;
            foreach(var value in source.OrderBy(x => x.Overlay.Signature.Id)) {
                ct.ThrowIfCancellationRequested(); var row = value.Overlay; var signature = row.Signature;
                if(signature.Id <= 0 || signature.ImageId != image.ImageId || signature.Page is not > 0 || image.Pages > 0 && signature.Page > image.Pages || signature.X is null || signature.Y is null || signature.Zoom is not > 0 || signature.Kind is not (100 or 101) || signature.Kind == 100 && signature.StampId is not > 0 || row.ImageBytes is < 0) throw new InvalidDataException("Invalid image display stamp.");
                bool internalMark = signature.Kind == (byte)DocumentSignatureKind.Internal;
                ReadOnlyMemory<byte> encoded;
                if(internalMark) {
                    if(internalArtwork.IsEmpty) { internalArtwork = await artwork.ReadAsync(ct).ConfigureAwait(false); bytes = checked(bytes + internalArtwork.Length); }
                    encoded = internalArtwork;
                } else {
                    encoded = value.Encoded ?? throw new DocumentContentException("Изображение штампа недоступно или превышает бюджет просмотра.");
                    if(encoded.Length != row.ImageBytes) throw new InvalidDataException("Image stamp artwork length mismatch.");
                    bytes = checked(bytes + encoded.Length);
                }
                if(encoded.Length is < 1 or > DocumentStampCatalogService.MaximumAppearanceBytes || bytes > MaximumDisplayImageBytes) throw new DocumentContentException("Ресурсы штампов превышают бюджет просмотра.");
                int page = signature.Page!.Value - 1;
                if(!layers.TryGetValue(page,out var group)) layers.Add(page,group=[]);
                group.Add(new(signature.X!.Value,signature.Y!.Value,signature.Rotation ?? 0,internalMark,encoded));
            }
            ct.ThrowIfCancellationRequested();
            return (IDocumentImageDisplayOverlays)new StampDisplaySnapshot(layers.ToImmutableDictionary(x => x.Key,x => x.Value.ToImmutableArray()),bytes,compositor,state.IsAnnulled);
        },token);

    private sealed record DisplayStampLayer(int X,int Y,int Rotation,bool Internal,ReadOnlyMemory<byte> Encoded);
    private sealed class StampDisplaySnapshot(ImmutableDictionary<int,ImmutableArray<DisplayStampLayer>> pages,long bytes,IStampPageCompositor compositor,bool annulled) : IDocumentImageDisplayOverlays
    {
        public long EncodedBytes => bytes;
        public async Task<PageFrame> ComposeAsync(int pageIndex,int viewQuarterTurns,int storedQuarterTurns,PageFrame frame,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(pageIndex < 0 || viewQuarterTurns is < 0 or > 3 || storedQuarterTurns is < 0 or > 3 || frame.PageCount <= pageIndex) throw new InvalidDataException("Invalid display page.");
            if(!pages.TryGetValue(pageIndex,out var layers) || layers.IsEmpty) return frame with { SourceEvidence = null, IsAnnulled = annulled };
            var view = frame.StampView ?? throw new NotSupportedException("Unknown stamp source coordinates.");
            view.Validate();
            if(view.PageIndex != pageIndex || view.QuarterTurns != (storedQuarterTurns + viewQuarterTurns) % 4) throw new InvalidDataException("Stamp snapshot geometry mismatch.");
            var result = await compositor.ComposeStampsAsync(frame,view.Page,view.PageToFrame,layers.Length,Encoded(layers,storedQuarterTurns*90,token),token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(result.PageCount != frame.PageCount || result.Width != frame.Width || result.Height != frame.Height || result.Pixels.Length != frame.Pixels.Length || result.StampView != frame.StampView || result.SourceEvidence is not null) throw new InvalidDataException("Invalid display stamp composite.");
            return result with { IsAnnulled = annulled };
        }
        private static async IAsyncEnumerable<EncodedStampLayer> Encoded(ImmutableArray<DisplayStampLayer> layers,int storedDegrees,[EnumeratorCancellation]CancellationToken token)
        {
            foreach(var layer in layers) { token.ThrowIfCancellationRequested(); yield return new(new(layer.X,layer.Y,storedDegrees,layer.Rotation),layer.Internal,layer.Encoded); }
            await Task.CompletedTask;
        }
    }
}
