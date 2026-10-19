using System.Security.Cryptography;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Вставленные страницы BMP/JPEG в исходном классическом TIFF-контейнере с сохранением окружающих страниц TIFF по существующим контрактам.</summary>
public static partial class TiffDocumentOutputWriter
{
    /// <summary>Независимо декодирует выданное плиточное представление каждой вставленной страницы; одновременно владеет одной плиткой и одним хешем.</summary>
    private static void VerifyRasterTiles(Tiff file, NativeEditingPage page, TiffSampleLayout layout, byte[] expected, CancellationToken token)
    {
        const int tileSize = 256;
        if (!file.IsTiled() || file.GetField(TiffTag.TILEWIDTH)?[0].ToInt() != tileSize || file.GetField(TiffTag.TILELENGTH)?[0].ToInt() != tileSize)
            throw new FileMetadataMismatchException();
        int count = (((int)page.Width + tileSize - 1) / tileSize) * (((int)page.Height + tileSize - 1) / tileSize);
        if (file.NumberOfTiles() != count) throw new FileMetadataMismatchException();
        byte[] pixels = new byte[tileSize * tileSize * layout.Bits * layout.Channels / 8];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int tile = 0; tile < count; tile++)
        {
            token.ThrowIfCancellationRequested();
            if (file.ReadEncodedTile(tile, pixels, 0, pixels.Length) != pixels.Length) throw new FileMetadataMismatchException();
            hash.AppendData(pixels);
        }
        if (!hash.GetHashAndReset().AsSpan().SequenceEqual(expected)) throw new FileMetadataMismatchException();
    }

    private sealed partial class RawOutput
    {
        /// <summary>Записывает созданные из растра плитки и самостоятельную IFD в выбранном порядке байтов TIFF; возвращает только подтверждения тегов и пикселей.</summary>
        internal long RasterPage(IRasterTiffOutputSource source, NativeOutputPage intent, int page, int count,
            long previousPointer, out TagEvidence? tagEvidence, out byte[]? digest)
        {
            var geometry = RasterTiffDocumentOutputWriter.OutputGeometry(intent);
            var layout = RasterTiffDocumentOutputWriter.ValidateRasterPage(intent);
            var tag = intent.Annotations == NativeAnnotationOutput.Keep && !intent.Edits.IsDefaultOrEmpty
                ? WangNativeOutput.PrepareNewRaster(RasterTiffDocumentOutputWriter.LayerIntent(intent), plan, token) : null;
            tagEvidence = tag is null ? null : new(tag.Length, Convert.ToHexString(SHA256.HashData(tag)));
            var chunks = RasterTiffDocumentOutputWriter.WriteRaw(source, intent, plan, output, rasterizer, token, out var pixelDigest);
            digest = pixelDigest;
            var entries = new List<Entry>
            {
                new(256, 4, 1, Value((uint)geometry.RawWidth)), new(257, 4, 1, Value((uint)geometry.RawHeight)),
                new(259, 3, 1, ShortValue(8)), new(262, 3, 1, ShortValue((ushort)layout.Photometric)),
                new(266, 3, 1, ShortValue(1)), new(274, 3, 1, ShortValue(1)), new(277, 3, 1, ShortValue((ushort)layout.Channels)),
                new(284, 3, 1, ShortValue(1)), new(296, 3, 1, ShortValue(2)), new(317, 3, 1, ShortValue(1)),
                new(322, 4, 1, Value(256)), new(323, 4, 1, Value(256)),
                new(324, 4, (uint)chunks.Offsets.Length, ArrayValue(chunks.Offsets)),
                new(325, 4, (uint)chunks.Bytes.Length, ArrayValue(chunks.Bytes)), new(339, 3, 1, ShortValue(1))
            };
            if (layout.Channels == 3)
            {
                Align(); byte[] pointer = Value(checked((uint)output.Position)); UInt16(8); UInt16(8); UInt16(8);
                entries.Add(new(258, 3, 3, pointer));
            }
            else entries.Add(new(258, 3, 1, ShortValue((ushort)layout.Bits)));
            if (geometry.XResolution is { } x) entries.Add(new(282, 5, 1, DensityValue(x)));
            if (geometry.YResolution is { } y) entries.Add(new(283, 5, 1, DensityValue(y)));
            if (tag is not null)
            {
                Align(); byte[] pointer = Value(checked((uint)output.Position));
                for (int offset = 0; offset < tag.Length; offset += buffer.Length) Write(tag.AsSpan(offset, Math.Min(buffer.Length, tag.Length - offset)));
                entries.Add(new(32932, 1, (uint)tag.Length, pointer));
            }
            return FinishDirectory(entries, page, count, previousPointer);
        }

        /// <summary>Сохраняет точную допущенную физическую плотность binary32 как RATIONAL без десятичного масштаба и произвольного приближения.</summary>
        private byte[] DensityValue(double value)
        {
            uint bits = (uint)BitConverter.SingleToInt32Bits((float)value);
            int exponent = (int)((bits >> 23) & 255) - 127 - 23;
            ulong numerator = (bits & 0x7fffff) | 0x800000u, denominator = 1;
            if (!double.IsFinite(value) || value <= 0 || value != (double)(float)value || (bits >> 31) != 0 || ((bits >> 23) & 255) is 0 or 255)
                throw new UnsupportedDocumentFeaturesException();
            while (exponent < 0 && (numerator & 1) == 0) { numerator >>= 1; exponent++; }
            if (exponent is < -31 or > 31) throw new UnsupportedDocumentFeaturesException();
            if (exponent < 0) denominator <<= -exponent; else numerator <<= exponent;
            if (numerator > uint.MaxValue) throw new UnsupportedDocumentFeaturesException();
            Align(); byte[] pointer = Value(checked((uint)output.Position)); UInt32((uint)numerator); UInt32((uint)denominator); return pointer;
        }
    }
}
