namespace DocView.Imaging;

/// <summary>CoverageGrayV1: exact integer pixel-area overlaps, bounded output accumulators, no source BGRA.</summary>
internal sealed class GrayAreaCoverage
{
    private readonly int sourceX, sourceY, sourceWidth, sourceHeight, width, height;
    private readonly long[] sums;
    private readonly (int Index, int First, int Second)[] columns;
    internal GrayAreaCoverage(int sourceX, int sourceY, int sourceWidth, int sourceHeight, int width, int height)
    {
        if (sourceX < 0 || sourceY < 0 || sourceWidth is < 1 or > 200000 || sourceHeight is < 1 or > 200000 ||
            width < 1 || height < 1 || width > sourceWidth || height > sourceHeight ||
            (long)width * height > DocView.Imaging.Contracts.PageProtocol.MaxPixels)
            throw new ArgumentOutOfRangeException(nameof(width));
        this.sourceX = sourceX; this.sourceY = sourceY; this.sourceWidth = sourceWidth; this.sourceHeight = sourceHeight;
        this.width = width; this.height = height;
        sums = new long[checked(width * height)]; columns = new (int, int, int)[sourceWidth];
        for (int x = 0; x < sourceWidth; x++) columns[x] = Weights(x, sourceWidth, width);
    }
    private static (int Index, int First, int Second) Weights(int sample, int source, int output)
    {
        long begin = (long)sample * output, end = begin + output;
        int index = (int)(begin / source); long boundary = (long)(index + 1) * source;
        return (index, (int)(Math.Min(end, boundary) - begin), (int)Math.Max(0, end - boundary));
    }
    internal void AddBlock(byte[] bytes, int x, int y, int blockWidth, int blockHeight, int stride, int bits, bool msb, bool invert)
    {
        if (bits is not (1 or 8) || stride < ((long)blockWidth * bits + 7) / 8 || bytes.LongLength < (long)stride * blockHeight)
            throw new InvalidDataException("Invalid coverage sample block.");
        int endY = Math.Min(y + blockHeight, sourceY + sourceHeight), endX = Math.Min(x + blockWidth, sourceX + sourceWidth);
        for (int sy = Math.Max(y, sourceY); sy < endY; sy++)
        {
            var row = Weights(sy - sourceY, sourceHeight, height); int offset = (sy - y) * stride;
            for (int sx = Math.Max(x, sourceX); sx < endX; sx++)
            {
                int ix = sx - x, gray = bits == 8 ? bytes[offset + ix] :
                    ((bytes[offset + ix / 8] >> (msb ? 7 - ix % 8 : ix % 8)) & 1) * 255;
                if (invert) gray = 255 - gray;
                // Accumulate ink coverage: document whitespace contributes zero, without changing the exact mean.
                gray = 255 - gray;
                if (gray == 0) continue;
                var col = columns[sx - sourceX]; int destination = row.Index * width + col.Index;
                sums[destination] += (long)gray * col.First * row.First;
                if (col.Second != 0) sums[destination + 1] += (long)gray * col.Second * row.First;
                if (row.Second != 0)
                {
                    sums[destination + width] += (long)gray * col.First * row.Second;
                    if (col.Second != 0) sums[destination + width + 1] += (long)gray * col.Second * row.Second;
                }
            }
        }
    }
    internal void CopyTo(byte[] pixels)
    {
        if (pixels.LongLength != (long)width * height * 4) throw new ArgumentException("Invalid coverage destination.");
        long divisor = (long)sourceWidth * sourceHeight;
        for (int i = 0; i < sums.Length; i++)
        {
            long value = Math.DivRem(255 * divisor - sums[i], divisor, out long remainder);
            if (remainder * 2 > divisor || remainder * 2 == divisor && (value & 1) != 0) value++;
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = checked((byte)value); pixels[i * 4 + 3] = 255;
        }
    }
}
