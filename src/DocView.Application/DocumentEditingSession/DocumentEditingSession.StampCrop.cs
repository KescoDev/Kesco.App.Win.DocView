using DocView.Domain;
using DocView.Imaging.Contracts;
using System.Collections.Immutable;

namespace DocView.Application;

internal sealed record ReadEditingStampCrop(DocumentStampCropCapture Capture, bool Pixels) : EditingRequest, IEditingRevisionRequest
{
    public long ExpectedRevision => Capture.Source.GraphRevision;
}
public sealed partial class DocumentEditingSession
{
    private async Task<byte[]> ReadStampCropAsync(ReadEditingStampCrop request, CancellationToken token)
    {
        var capture = request.Capture; var source = capture.Source;
        if (access is null || source.DraftId != DraftId || source.Baseline.Origin != access.Origin || source.Baseline.Image != access.Image ||
            !source.Baseline.Properties.HasSameRevision(access.Properties)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var current = Capture().Graph;
        var page = current.Pages.SingleOrDefault(value => value.Id == capture.Page && value.IsIncluded) ?? throw new ArgumentException("Captured stamp page is unavailable.");
        if (!page.Geometry.AllowsCrop(capture.Bounds) || capture.Bounds.Intersect(page.Crop) != capture.Bounds)
            throw new ArgumentException("Captured stamp bounds are unavailable.");
        if (!request.Pixels) return [];
        if (provider is not IEditingStampBitmapEncoder encoder) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var cropped = page with { Crop = capture.Bounds };
        var geometry = page.Transform.OutputGeometry(page.Geometry, capture.Bounds);
        double dpiX, dpiY, width, height;
        if (geometry.Space == EditingCoordinateSpace.PdfPoints)
        {
            var grid = EditingOutputGeometryPolicy.For(cropped, EditingOutputFormat.Tiff);
            dpiX = grid.DpiX!.Value; dpiY = grid.DpiY!.Value;
            width = grid.Width; height = grid.Height;
        }
        else
        {
            dpiX = geometry.DpiX ?? throw new NotSupportedException("Unknown source density cannot create a catalog stamp.");
            dpiY = geometry.DpiY ?? throw new NotSupportedException("Unknown source density cannot create a catalog stamp.");
            width = geometry.Width; height = geometry.Height;
        }
        if (width > PageProtocol.MaxDimension || height > PageProtocol.MaxDimension || width * height * 4 + 54 > StampBmpProtocol.MaximumBytes)
            throw new NotSupportedException("The stamp crop exceeds the exact raster budget; select a smaller region.");
        IEditingArtifactLease? temporary = null;
        PageFrame frame;
        try
        {
            if (geometry.Space == EditingCoordinateSpace.PdfPoints)
            {
                // Fit просмотра сохраняет соотношение сторон и может изменить край после округления. Используем прежние
                // правила покрывающей области ROI и сетки PDF→TIFF, включая поворот, плотность и исходное впечатывание аннотаций.
                if (provider is not IEditingArtifactOutputPreparer outputs || preparedArtifacts.Count >= MaximumPreparedArtifacts)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
                var exportPage = cropped with { AnnotationOutput = EditingAnnotationOutput.Burn };
                var recipe = current with { Pages = [exportPage], Format = EditingOutputFormat.Tiff };
                temporary = await outputs.PrepareNativeOutputAsync(recipe, [artifacts[page.ArtifactId]], token).ConfigureAwait(false);
                if (temporary is null || artifacts.Values.Any(sourceArtifact => ReferenceEquals(sourceArtifact, temporary)) || preparedArtifacts.Any(output => ReferenceEquals(output, temporary)))
                { temporary = null; throw new InvalidDataException("Stamp rasterization returned a borrowed artifact."); }
                preparedArtifacts.Add(temporary); ValidateArtifact(temporary);
                var expected = EditingOutputGeometryPolicy.For(exportPage, EditingOutputFormat.Tiff);
                if (temporary.PreferredOutput != EditingOutputFormat.Tiff || temporary.NativePages.Length != 1 ||
                    !EditingOutputGeometry.MatchesPrepared(temporary.NativePages[0], expected, EditingOutputFormat.Tiff))
                    throw new InvalidDataException("Stamp native grid differs from its captured recipe.");
                var outputGeometry = temporary.NativePages[0];
                var outputPage = cropped with { ArtifactId = temporary.Id, SourcePageIndex = 0, Geometry = outputGeometry,
                    Transform = new(0), Crop = new(0, 0, outputGeometry.Width, outputGeometry.Height), Color = EditingColorMode.Preserve };
                frame = await renderer.RenderAsync(temporary, outputPage, null, AllAnnotations, checked((int)width), checked((int)height), token).ConfigureAwait(false);
            }
            else frame = await renderer.RenderAsync(artifacts[page.ArtifactId], cropped, current.Annotations?.GetValueOrDefault(page.Id),
                AllAnnotations, checked((int)width), checked((int)height), token).ConfigureAwait(false);
        }
        finally { if (temporary is not null) await ReleasePreparedOutputAsync(temporary).ConfigureAwait(false); }
        if (frame.Width != (int)width || frame.Height != (int)height) throw new InvalidDataException("Stamp crop was resampled to a different grid.");
        var bmp = await encoder.EncodeStampBmpAsync(frame, dpiX, dpiY, token).ConfigureAwait(false);
        if (await sourceAuthority.RecheckAsync(token).ConfigureAwait(false) != DocumentEditingAvailability.Available)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        token.ThrowIfCancellationRequested(); return bmp;
    }
}
