using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Создаёт векторное оформление заметок PDF средствами формата с теми же обрезкой, формированием глифов и компоновкой, что у заметок TIFF.</summary>
/// <remarks>Only the isolated worker uses this backend. Native PDF stream/document and fonts are scoped to
/// one call, with no managed stream callback or temporary file. A native Close can be uninterruptible, so
/// the parent job's memory/deadline limit remains mandatory. The byte limit is checked before managed copy.
/// This produces one local appearance, never rasterizes the source PDF or modifies its annotations.</remarks>
public sealed class SkiaPdfAnnotationAppearance : IPdfAnnotationAppearance
{
    /// <inheritdoc />
    public byte[] Create(NativeAnnotationEdit edit, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(edit); edit.Validate(); token.ThrowIfCancellationRequested();
        if (edit.Bounds.Width > 200000 || edit.Bounds.Height > 200000 || edit.Style.LineWidth > 1000000)
            throw new NotSupportedException("PDF annotation appearance geometry exceeds the native budget.");
        uint kind = edit.Kind switch { "Note" => 10, "Text" => 7, "Frame" => 5, "Marker" => 6, _ => throw new NotSupportedException("Unsupported PDF annotation appearance.") };
        var bounds = new NativeAnnotationBounds(0, 0, edit.Bounds.Width, edit.Bounds.Height);
        var layer = new AnnotationRasterLayer(kind, bounds, edit.Style, Text: edit.Text);
        var viewport = new AnnotationRasterViewport(new(1, 0, 0, 1, 0, 0), bounds, 72, 72);
        using var stream = new SKDynamicMemoryWStream();
        using var document = SKDocument.CreatePdf(stream) ?? throw new NotSupportedException("PDF annotation backend is unavailable.");
        try
        {
            var canvas = document.BeginPage((float)bounds.Width, (float)bounds.Height) ?? throw new NotSupportedException("PDF annotation page is unavailable.");
            SkiaAnnotationRasterizer.DrawLayer(canvas, layer, viewport, new AnnotationTextLayout.WorkBudget(), token, requireEditableEmbedding: true);
            token.ThrowIfCancellationRequested(); document.EndPage(); document.Close();
        }
        catch { document.Abort(); throw; }
        token.ThrowIfCancellationRequested();
        long expectedBytes = stream.BytesWritten;
        if (expectedBytes is <= 0 or > IPdfAnnotationAppearance.MaximumBytes)
            throw new NotSupportedException("PDF annotation appearance exceeds the byte budget.");
        using var data = stream.DetachAsData();
        if (data.Size != expectedBytes) throw new InvalidDataException("PDF annotation appearance length is invalid.");
        return data.ToArray();
    }
}
