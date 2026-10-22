using System.Security.Cryptography;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Explicit new-note policy for canonical BMP conversion, sharing Wang serialization and the TIFF tile compositor.</summary>
public static partial class RasterTiffDocumentOutputWriter
{
    /// <summary>Rejects invented source ordinals and incomplete intent before admission; budgets cover the entire worker request.</summary>
    private static void ValidateAnnotations(NativeOutputPlan plan)
    {
        int edits = 0; long characters = 0;
        if (plan.SourceCodePage is <= 0 || plan.FirstSaveUnixSeconds is <= 0) throw new ArgumentException("Invalid raster annotation profile.");
        foreach (var page in plan.Pages.Where(page => page.Page.Raster is not null))
        {
            if (!page.RemovedOrdinals.IsDefaultOrEmpty || page.HasModifiedLayers != !page.Edits.IsDefaultOrEmpty)
                throw new UnsupportedDocumentFeaturesException();
            if (page.Edits.IsDefaultOrEmpty) continue;
            if (page.Annotations == NativeAnnotationOutput.Remove || page.Edits.Length > AnnotationInspectionProtocol.MaximumMarks ||
                (edits += page.Edits.Length) > NativeOutputProtocol.MaximumAnnotationEdits) throw new UnsupportedDocumentFeaturesException();
            foreach (var edit in page.Edits)
            {
                ArgumentNullException.ThrowIfNull(edit); edit.Validate();
                if (edit.SourceOrdinal is not null || (characters += edit.Characters) > AnnotationInspectionProtocol.MaximumCharacters)
                    throw new UnsupportedDocumentFeaturesException();
            }
        }
    }

    /// <summary>Writes one bounded Keep payload using instance-local custom tag registration; only length/digest survive this page.</summary>
    private static TagEvidence? WriteAnnotations(Tiff file, NativeOutputPage page, NativeOutputPlan plan, CancellationToken token)
    {
        if (page.Annotations != NativeAnnotationOutput.Keep || page.Edits.IsDefaultOrEmpty) return null;
        page = LayerIntent(page);
        byte[] tag = WangNativeOutput.PrepareNewRaster(page, plan, token);
        file.MergeFieldInfo([new TiffFieldInfo((TiffTag)32932, -3, -3, TiffType.BYTE, FieldBit.Custom, true, true, "OIAN_MARK_ATTRIBUTES")], 1);
        if (!file.SetField((TiffTag)32932, tag.Length, tag)) throw new IOException("TIFF annotation write failed.");
        return new(tag.Length, SHA256.HashData(tag));
    }

    /// <summary>Checks raw payload bytes without registering reader-global tags; Burn/Remove and empty Keep must have no annotation tag.</summary>
    private static void VerifyAnnotations(Stream guard, long directory, TagEvidence? expected, CancellationToken token)
    {
        byte[]? actual = WangTiffTagReader.ReadDirectory(guard, directory, token);
        if (expected is null)
        {
            if (actual is not null) throw new FileMetadataMismatchException();
        }
        else if (actual is null || actual.Length != expected.Bytes || !SHA256.HashData(actual).AsSpan().SequenceEqual(expected.Digest))
            throw new FileMetadataMismatchException();
    }

    /// <summary>Composes the current opaque tile only; source/global coordinates prevent seams and padding never becomes document content.</summary>
    private static void BurnTile(TiffBurnAnnotations? annotations, PageFrame frame, byte[] pixels,
        int left, int top, int columns, int rows, NativeOutputPage intent, INativeOutputOverlayRenderer? externalRenderer, CancellationToken token)
    {
        Array.Clear(frame.Pixels);
        for (int offset = 3; offset < frame.Pixels.Length; offset += 4) frame.Pixels[offset] = 255;
        for (int y = 0; y < rows; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < columns; x++)
            {
                int rgb = (y * Tile + x) * 3, bgra = (y * Tile + x) * 4;
                frame.Pixels[bgra] = pixels[rgb + 2]; frame.Pixels[bgra + 1] = pixels[rgb + 1]; frame.Pixels[bgra + 2] = pixels[rgb];
            }
        }
        annotations?.DrawTile(frame, left, top, columns, rows, token);
        NativeOutputOverlays.DrawTile(intent, frame, left, top, externalRenderer, token);
        for (int y = 0; y < rows; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < columns; x++)
            {
                int rgb = (y * Tile + x) * 3, bgra = (y * Tile + x) * 4;
                pixels[rgb] = frame.Pixels[bgra + 2]; pixels[rgb + 1] = frame.Pixels[bgra + 1]; pixels[rgb + 2] = frame.Pixels[bgra];
            }
        }
    }

    /// <summary>Small per-page closed-output evidence; never retains note text or the document-wide tag buffers.</summary>
    private sealed record TagEvidence(int Bytes, byte[] Digest);
}
