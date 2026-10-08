using System.IO;
using BitMiracle.LibTiff.Classic;

namespace DocView.EditorPerf.Measurement;

/// <summary>Benchmark-only TIFF MSB/early-change LZW decoder using previously emitted byte ranges as its dictionary.</summary>
/// <remarks>Instead of chasing one dictionary link per pixel, each code copies its already decoded contiguous range.
/// Dictionary offsets are valid only within one bounded strip. No persistent source raster, unsafe pointers or
/// unvalidated code references are used. Restricted synthetic corpus experiment; not a general codec replacement.</remarks>
internal sealed class LocalLzwStripExperiment
{
    private readonly int[] starts = new int[4096];
    private readonly int[] lengths = new int[4096];

    /// <summary>Validates native strip bytes and rejects independent malformed code streams before timing renders.</summary>
    internal static void Check(string root, Journal journal)
    {
        int compared = 0; long bytes = 0;
        foreach (string name in new[] { "scan-200.tif", "scan-1000.tif", "mega-8.tif" })
        {
            using var file = Tiff.Open(Path.Combine(root, "corpus", name), "r") ?? throw new IOException();
            int pages = file.NumberOfDirectories();
            foreach (int page in new[] { 0, pages / 2, pages - 1 })
            {
                if (!file.SetDirectory((short)page)) throw new InvalidDataException();
                int count = file.NumberOfStrips();
                foreach (int strip in new[] { 0, count / 2, count - 1 })
                {
                    byte[] expected = new byte[file.StripSize()], actual = new byte[file.StripSize()];
                    byte[] raw = new byte[checked((int)file.RawStripSize(strip))];
                    int length = file.ReadEncodedStrip(strip, expected, 0, expected.Length);
                    if (length <= 0 || file.ReadRawStrip(strip, raw, 0, raw.Length) != raw.Length) throw new InvalidDataException();
                    new LocalLzwStripExperiment().Decode(raw, actual.AsSpan(0, length));
                    if (!actual.AsSpan(0, length).SequenceEqual(expected.AsSpan(0, length))) throw new InvalidDataException();
                    compared++; bytes += length;
                }
            }
        }
        byte[] Codes(params int[] codes)
        {
            byte[] packed = new byte[(codes.Length * 9 + 7) / 8];
            for (int n = 0; n < codes.Length; n++) for (int bit = 0; bit < 9; bit++)
                if ((codes[n] & (1 << (8 - bit))) != 0) packed[(n * 9 + bit) / 8] |= (byte)(1 << (7 - (n * 9 + bit) % 8));
            return packed;
        }
        var codec = new LocalLzwStripExperiment(); byte[] decoded = new byte[4];
        codec.Decode(Codes(256, 65, 66, 258, 257), decoded);
        if (!decoded.AsSpan().SequenceEqual(new byte[] { 65, 66, 65, 66 })) throw new InvalidDataException();
        decoded = new byte[3]; codec.Decode(Codes(256, 65, 258, 257), decoded);
        if (!decoded.AsSpan().SequenceEqual(new byte[] { 65, 65, 65 })) throw new InvalidDataException();
        int refusals = 0;
        foreach (byte[] bad in new[] { Codes(256, 259, 257), Codes(65, 257), Codes(256, 257), Codes(256, 65, 66, 257), new byte[] { 128 } })
        {
            try { codec.Decode(bad, new byte[1]); }
            catch (InvalidDataException) { refusals++; }
        }
        if (refusals != 5) throw new InvalidDataException();
        journal.Evidence(new { Scenario = "local-lzw-correctness", NativeStripComparisons = compared, NativeStripBytesCompared = bytes,
            IndependentKnownCodeCases = 2, MalformedCodeRefusals = refusals, AllEqual = true });
    }

    internal void Decode(ReadOnlySpan<byte> compressed, Span<byte> output)
    {
        int input = 0, bits = 0, width = 9, next = 258, previous = -1, previousLength = 0, position = 0;
        uint reservoir = 0;
        bool cleared = false, ended = false;
        while (input < compressed.Length || bits >= width)
        {
            while (bits < width)
            {
                if (input == compressed.Length) throw new InvalidDataException();
                reservoir = (reservoir << 8) | compressed[input++]; bits += 8;
            }
            bits -= width;
            int code = (int)((reservoir >> bits) & ((1u << width) - 1));
            if (code == 256) { width = 9; next = 258; previous = -1; previousLength = 0; cleared = true; continue; }
            if (code == 257) { ended = true; break; }
            if (!cleared || code > next || code == next && previous < 0) throw new InvalidDataException();
            int start = position, length;
            if (code < 256)
            {
                length = 1; if (position == output.Length) throw new InvalidDataException(); output[position++] = (byte)code;
            }
            else if (code == next)
            {
                length = previousLength + 1;
                if (length > output.Length - position) throw new InvalidDataException();
                output.Slice(previous, previousLength).CopyTo(output.Slice(position));
                output[position + previousLength] = output[previous]; position += length;
            }
            else
            {
                if (code < 258 || lengths[code] < 1) throw new InvalidDataException();
                length = lengths[code]; int origin = starts[code];
                if (origin < 0 || origin + length > position || length > output.Length - position) throw new InvalidDataException();
                output.Slice(origin, length).CopyTo(output.Slice(position)); position += length;
            }
            if (previous >= 0 && next < 4096)
            {
                starts[next] = previous; lengths[next++] = previousLength + 1;
                if (width < 12 && next == (1 << width) - 1) width++;
            }
            previous = start; previousLength = length;
        }
        if (!ended || position != output.Length) throw new InvalidDataException();
    }
}
