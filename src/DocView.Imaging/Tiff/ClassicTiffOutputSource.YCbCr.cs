using System.Numerics;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

internal sealed partial class ClassicTiffOutputSource
{
    // TIFF 6.0 sections 20/21: these values contain samples/ratios, never links to another directory or file.
    private static void ValidateYCbCrTagShape(ushort number, ushort type, uint count)
    {
        bool valid = number switch
        {
            529 => type == 5 && count == 3,
            530 => type == 3 && count == 2,
            531 => type == 3 && count == 1,
            532 => type == 5 && count == 6,
            _ => true
        };
        if (!valid) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
    }

    /// <summary>Admits one bounded, self-contained YCbCr sample description without changing tags or enabling a transform.</summary>
    private void ValidateYCbCrMetadata(Tag[] tags, uint width, uint height, uint samples, uint planes,
        uint compression, uint photometric, uint orientation, CancellationToken token)
    {
        bool hasColorFields = tags.Any(tag => tag.Number is >= 529 and <= 532);
        if (photometric != 6)
        {
            if (hasColorFields) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
            return;
        }
        void Refuse() => throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
        Tag? Find(ushort number) => tags.SingleOrDefault(tag => tag.Number == number);
        uint[] Shorts(ushort number, uint[] fallback)
        {
            var tag = Find(number); if (tag is null) return fallback;
            if (tag.Type != 3 || tag.Count > 3) { Refuse(); return []; }
            var values = new uint[tag.Count]; Span<byte> value = stackalloc byte[2];
            for (int i = 0; i < values.Length; i++) { ReadAt(Guard, tag.Position + 2L * i, value); values[i] = U16(value, LittleEndian); }
            return values;
        }
        (uint N, uint D)[] Ratios(ushort number, (uint N, uint D)[] fallback)
        {
            var tag = Find(number); if (tag is null) return fallback;
            var values = new (uint N, uint D)[tag.Count]; Span<byte> value = stackalloc byte[8];
            for (int i = 0; i < values.Length; i++)
            {
                token.ThrowIfCancellationRequested(); ReadAt(Guard, tag.Position + 8L * i, value);
                uint numerator = U32(value, LittleEndian), denominator = U32(value[4..], LittleEndian);
                if (denominator == 0) Refuse(); values[i] = (numerator, denominator);
            }
            return values;
        }
        if (samples != 3 || planes != 1 || orientation != 1 || compression is not (1 or 7) || Find(338) is not null) Refuse();
        var bits = Shorts(258, []);
        if (bits.Length != 3 || bits.Any(value => value != 8)) Refuse();
        var sampleFormat = Shorts(339, [1]);
        if (sampleFormat.Length is not (1 or 3) || sampleFormat.Any(value => value != 1)) Refuse();
        // Omitted 530 has a TIFF default, but an independent supported consumer fails on that profile.
        // Keep it outside this admission gate; never insert a field into the copied source metadata.
        if (Find(530) is null) Refuse();
        var subsampling = Shorts(530, []);
        uint horizontal = subsampling[0], vertical = subsampling[1];
        if (horizontal is not (1 or 2 or 4) || vertical is not (1 or 2 or 4) || vertical > horizontal) Refuse();
        if (Shorts(531, [1])[0] is not (1 or 2)) Refuse();
        var coefficients = Ratios(529, [(299, 1000), (587, 1000), (114, 1000)]);
        if (coefficients.Any(value => value.N == 0 || value.N >= value.D)) Refuse();
        BigInteger denominator = (BigInteger)coefficients[0].D * coefficients[1].D * coefficients[2].D;
        BigInteger sum = (BigInteger)coefficients[0].N * coefficients[1].D * coefficients[2].D +
            (BigInteger)coefficients[1].N * coefficients[0].D * coefficients[2].D +
            (BigInteger)coefficients[2].N * coefficients[0].D * coefficients[1].D;
        // Float-written coefficient rationals may round independently. Bound their exact sum to within one part per million.
        if (BigInteger.Abs(sum - denominator) * 1_000_000 > denominator) Refuse();
        if (Find(532) is null) Refuse(); // Class Y must supply coding ranges; the RGB default is inappropriate.
        var reference = Ratios(532, []);
        for (int i = 0; i < reference.Length; i += 2)
        {
            var black = reference[i]; var white = reference[i + 1];
            if ((ulong)black.N > 255UL * black.D || (ulong)white.N > 255UL * white.D ||
                (ulong)black.N * white.D >= (ulong)white.N * black.D) Refuse();
        }
        if (compression == 1)
        {
            // Sample-group geometry is integral; actual uncompressed byte counts are checked after chunk admission.
            if (width % horizontal != 0 || height % vertical != 0) Refuse();
            foreach (ushort tag in new ushort[] { 278, 322, 323 })
            {
                var field = Find(tag); if (field is null) continue;
                var values = Values(field, token);
                uint factor = tag == 322 ? horizontal : vertical;
                if (values.Length != 1 || values[0] % factor != 0) Refuse();
            }
        }
    }

    private void ValidateUncompressedYCbCrChunks(Directory directory, uint width, uint height, uint rows,
        uint tileWidth, uint tileHeight, CancellationToken token)
    {
        var tag = directory.Tags.SingleOrDefault(value => value.Number == 530);
        var sampling = tag is null ? new uint[] { 2, 2 } : Values(tag, token);
        uint horizontal = sampling[0], vertical = sampling[1];
        long groupBytes = (long)horizontal * vertical + 2;
        if (directory.OffsetsTag == 324 && (tileWidth > 200000 || tileHeight > 200000))
            throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
        for (int index = 0; index < directory.ChunkBytes.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            long expected = directory.OffsetsTag == 324
                ? (long)(tileWidth / horizontal) * (tileHeight / vertical) * groupBytes
                : (long)(width / horizontal) * (Math.Min(rows, height - (long)index * rows) / vertical) * groupBytes;
            if (expected != directory.ChunkBytes[index]) throw new InvalidDataException("Invalid uncompressed YCbCr chunk byte count.");
        }
    }
}
