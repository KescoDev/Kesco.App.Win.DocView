using DocView.Imaging.Contracts;
using DocView.Imaging.TiffCodec;

namespace DocView.Imaging;

/// <summary>Verifies complete baseline mono-JPEG strips before normalizing only a borrowed TIFF sample reader.</summary>
internal static class TiffGrayJpegCompatibility
{
    private const int MaximumBlockBytes = 32 * 1024 * 1024;
    internal static bool IsMislabeled(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory)
    {
        uint? Value(ushort number, uint fallback)
        {
            var tag=directory.Tags.SingleOrDefault(value=>value.Number==number);if(tag is null)return fallback;
            if(tag.Count!=1||tag.Type is not(3 or 4))return null;Span<byte> bytes=stackalloc byte[4];
            ClassicTiffOutputSource.ReadAt(source.Guard,tag.Position,bytes[..(tag.Type==3?2:4)]);
            return tag.Type==3?ClassicTiffOutputSource.U16(bytes,source.LittleEndian):ClassicTiffOutputSource.U32(bytes,source.LittleEndian);
        }
        return Value(259,1)==7&&Value(262,0)==2&&Value(277,1)==1;
    }

    internal static void Normalize(Tiff file, ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory,
        NativeEditingPage expected, CancellationToken token)
    {
        void Refuse() => throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
        int width = expected.Tiff!.RawWidth, height = expected.Tiff.RawHeight;
        if (expected.Tiff.Orientation != 1 || directory.OffsetsTag != 273 || Scalar(source,directory,259,1)!=7 || Scalar(source,directory,262,0)!=2 || Scalar(source,directory,277,1)!=1 ||
            Scalar(source, directory, 258, 1) != 8 || Scalar(source, directory, 284, 1) != 1 || Scalar(source, directory, 339, 1) != 1 ||
            directory.Tags.Any(tag => tag.Number is 290 or 291 or 301 or 318 or 319 or 320 or 338 or 342 or 34675 or 32932 or >= 529 and <= 532)) Refuse();
        int rows = file.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt();
        if (rows == -1 || rows > height) rows = height;
        if (rows <= 0 || directory.ChunkBytes.Length != (height + (long)rows - 1) / rows) Refuse();
        long maximumDecoded = (long)width * Math.Min(rows, height);
        if (maximumDecoded is <= 0 or > MaximumBlockBytes) Refuse();
        var tables = directory.Tags.SingleOrDefault(tag => tag.Number == 347);
        if (tables is not null)
        {
            if (tables.Type != 7 || tables.Bytes is < 4 or > MaximumBlockBytes) Refuse();
            ValidateJpeg(source.Guard, tables.Position, tables.Bytes, 0, 0, tablesOnly: true, token);
        }
        // A complete SOF/EOI envelope is necessary but not sufficient: codec warning recovery is rejected below.
        for (int index = 0; index < directory.ChunkBytes.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            int stripRows = Math.Min(rows, height - index * rows);
            ValidateJpeg(source.Guard, directory.ChunkOffsets[index], directory.ChunkBytes[index], width, stripRows, tablesOnly: false, token);
        }
        if (!file.SetField(TiffTag.PHOTOMETRIC, Photometric.MINISBLACK)) Refuse();
        byte[] decoded = new byte[(int)maximumDecoded];
        for (int index = 0; index < directory.ChunkBytes.Length; index++)
        {
            token.ThrowIfCancellationRequested(); int count = checked(width * Math.Min(rows, height - index * rows));
            if (file.ReadEncodedStripStrict(index, decoded, count) != count) throw new InvalidDataException("Incomplete or recovered mono JPEG strip.");
        }
    }

    private static uint Scalar(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory, ushort number, uint fallback)
    {
        var tag = directory.Tags.SingleOrDefault(value => value.Number == number); if (tag is null) return fallback;
        if (tag.Type != 3 || tag.Count != 1) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
        Span<byte> bytes = stackalloc byte[2]; ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position, bytes);
        return ClassicTiffOutputSource.U16(bytes, source.LittleEndian);
    }

    private static void ValidateJpeg(Stream source, long start, long length, int width, int height, bool tablesOnly, CancellationToken token)
    {
        void Invalid() => throw new InvalidDataException("Unsupported or incomplete mono JPEG coded strip.");
        void Unsupported() => throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
        if (length is < 4 or > MaximumBlockBytes || start < 8 || start > source.Length - length) Invalid();
        long end = start + length; Span<byte> bytes = stackalloc byte[16];
        ClassicTiffOutputSource.ReadAt(source, start, bytes[..2]); if (bytes[0] != 255 || bytes[1] != 216) Invalid();
        ClassicTiffOutputSource.ReadAt(source, end - 2, bytes[..2]); if (bytes[0] != 255 || bytes[1] != 217) Invalid();
        long position = start + 2; int markers = 0, component = -1; bool frame = false;
        while (position < end)
        {
            token.ThrowIfCancellationRequested(); if (++markers > 4096) Invalid();
            ClassicTiffOutputSource.ReadAt(source, position++, bytes[..1]); if (bytes[0] != 255) Invalid();
            int fill=0;
            do { if(++fill>32)Unsupported();token.ThrowIfCancellationRequested();if (position >= end) Invalid(); ClassicTiffOutputSource.ReadAt(source, position++, bytes[..1]); } while (bytes[0] == 255);
            byte marker = bytes[0];
            if (marker == 217) { if (!tablesOnly || position != end) Invalid(); return; }
            if (marker is not (0xDB or 0xC4 or 0xDD or 0xC0 or 0xDA)) Unsupported();
            if (tablesOnly && marker is not (0xDB or 0xC4)) Unsupported();
            if (position > end - 2) Invalid(); ClassicTiffOutputSource.ReadAt(source, position, bytes[..2]); int size = bytes[0] * 256 + bytes[1];
            if (size < 2 || position > end - size) Invalid();
            if (marker == 0xC0)
            {
                if(frame||size<8)Invalid();ClassicTiffOutputSource.ReadAt(source,position,bytes[..8]);
                if(size!=8+3*bytes[7])Invalid();if(bytes[2]!=8||bytes[7]!=1)Unsupported();
                ClassicTiffOutputSource.ReadAt(source, position, bytes[..11]);
                if (bytes[3] * 256 + bytes[4] != height || bytes[5] * 256 + bytes[6] != width) Invalid();
                if(bytes[9]!=0x11)Unsupported();
                component = bytes[8]; frame = true;
            }
            if (marker == 0xDA)
            {
                if (!frame || size != 8) Invalid(); ClassicTiffOutputSource.ReadAt(source, position, bytes[..8]);
                if (bytes[2] != 1 || bytes[3] != component || bytes[5] != 0 || bytes[6] != 63 || bytes[7] != 0) Invalid();
                ValidateEntropy(source, position + size, end, token); return;
            }
            position += size;
        }
        Invalid();
    }

    private static void ValidateEntropy(Stream source, long start, long end, CancellationToken token)
    {
        byte[] buffer = new byte[64 * 1024]; source.Position = start; long position = start; bool prefix = false;
        while (position < end)
        {
            token.ThrowIfCancellationRequested(); int count = (int)Math.Min(buffer.Length, end - position); source.ReadExactly(buffer.AsSpan(0, count));
            for (int index = 0; index < count; index++)
            {
                byte value = buffer[index]; position++;
                if (!prefix) { prefix = value == 255; continue; }
                if (value == 255) continue;
                if (value == 0 || value is >= 208 and <= 215) { prefix = false; continue; }
                if (value == 217 && position == end) return;
                throw new InvalidDataException("Unexpected mono JPEG entropy marker.");
            }
        }
        throw new InvalidDataException("Missing mono JPEG entropy end marker.");
    }
}
