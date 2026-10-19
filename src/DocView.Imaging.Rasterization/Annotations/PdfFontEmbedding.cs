using System.Buffers.Binary;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Допускает заявленную возможность встраивания редактируемого подмножества контуров точного выбранного шрифта.</summary>
/// <remarks>Called by shared text layout only for new PDF appearances, before the PDF canvas sees glyphs.
/// Preview rasterization does not embed a font and is unaffected. OS/2 version-specific fsType semantics
/// follow OpenType; absent/unknown profiles fail explicitly rather than substituting another family or
/// weakening the font's restrictions. This is not a license to redistribute the standalone font file.</remarks>
internal static class PdfFontEmbedding
{
    /// <summary>Читает ограниченную таблицу OS/2 заимствованного шрифта; системные ресурсы и данные шрифта не удерживает.</summary>
    internal static void EnsureEditableSubset(SKTypeface typeface)
    {
        const uint os2 = 0x4f532f32;
        int size = typeface.GetTableSize(os2);
        if (size is < 10 or > 4096 || !typeface.TryGetTableData(os2, out byte[] table) || table.Length != size)
            throw new NotSupportedException("PDF font embedding profile is unavailable.");
        int version = BinaryPrimitives.ReadUInt16BigEndian(table);
        int flags = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(8));
        if (version > 5) throw new NotSupportedException("PDF font embedding profile is unsupported.");
        // Версии 0/1 задают только биты 0..3; последующие версии также запрещают подмножества контуров и встраивание.
        if (version <= 1) flags &= 0x0f;
        if ((flags & ~0x000e) != 0) throw new NotSupportedException("PDF font outline subsetting is not permitted.");
        int permission = flags & 0x000e;
        bool editable = permission == 0 || (version <= 2 ? (permission & 8) != 0 : permission == 8);
        if (!editable) throw new NotSupportedException("PDF font editable embedding is not permitted.");
    }
}
