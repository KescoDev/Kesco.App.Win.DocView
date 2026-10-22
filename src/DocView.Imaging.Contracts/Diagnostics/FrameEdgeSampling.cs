namespace DocView.Imaging.Contracts;

/// <summary>Bounded perimeter observations, not a classification of content as an artifact.</summary>
public sealed record FrameEdgeSummary(int Width, int Height, int Stride, int HorizontalSamples, int VerticalSamples,
    int TopDark, int BottomDark, int LeftDark, int RightDark, int MinimumAlpha, int MaximumAlpha)
{
    /// <summary>Actually observed sample counts distinguish unvisited source edges from white pixels.</summary>
    public int TopObserved { get; init; } = HorizontalSamples;
    /// <summary>Actually observed bottom samples.</summary>
    public int BottomObserved { get; init; } = HorizontalSamples;
    /// <summary>Actually observed left samples.</summary>
    public int LeftObserved { get; init; } = VerticalSamples;
    /// <summary>Actually observed right samples.</summary>
    public int RightObserved { get; init; } = VerticalSamples;
    /// <summary>All selected perimeter positions were observed.</summary>
    public bool Complete => TopObserved == HorizontalSamples && BottomObserved == HorizontalSamples && LeftObserved == VerticalSamples && RightObserved == VerticalSamples;
}

/// <summary>Collects only naturally decoded source blocks, retaining at most 512 visited flags and aggregate counts.</summary>
public sealed class FrameEdgeAccumulator(int width, int height, int stride)
{
    private readonly bool[][] seen = [new bool[Math.Min(width, 128)], new bool[Math.Min(width, 128)], new bool[Math.Min(height, 128)], new bool[Math.Min(height, 128)]];
    private readonly int[] observed = new int[4], dark = new int[4];
    private int minimumAlpha = 255, maximumAlpha;
    /// <summary>Reads only selected perimeter positions inside this already decoded useful rectangle.</summary>
    public void Observe(int x, int y, int blockWidth, int blockHeight, Func<int, int, uint> pixel)
    {
        if (x > 0 && y > 0 && x + blockWidth < width && y + blockHeight < height) return;
        for (int side = 0; side < 4; side++) for (int i = 0; i < seen[side].Length; i++)
        {
            if (seen[side][i]) continue;
            int length = side < 2 ? width : height, count = seen[side].Length;
            int at = count == 1 ? 0 : (int)((long)i * (length - 1) / (count - 1));
            int sx = side < 2 ? at : side == 2 ? 0 : width - 1, sy = side < 2 ? side == 0 ? 0 : height - 1 : at;
            if (sx < x || sy < y || sx >= x + blockWidth || sy >= y + blockHeight) continue;
            uint value = pixel(sx - x, sy - y); int alpha = (int)(value >> 24);
            minimumAlpha = Math.Min(minimumAlpha, alpha); maximumAlpha = Math.Max(maximumAlpha, alpha);
            if ((value & 255) <= 32 && ((value >> 8) & 255) <= 32 && ((value >> 16) & 255) <= 32) dark[side]++;
            seen[side][i] = true; observed[side]++;
        }
    }
    /// <summary>Snapshots aggregate state; alpha is meaningful only when at least one sample was observed.</summary>
    public FrameEdgeSummary Snapshot() => new(width, height, stride, seen[0].Length, seen[2].Length,
        dark[0], dark[1], dark[2], dark[3], observed.Sum() == 0 ? -1 : minimumAlpha, observed.Sum() == 0 ? -1 : maximumAlpha)
        { TopObserved = observed[0], BottomObserved = observed[1], LeftObserved = observed[2], RightObserved = observed[3] };
}

/// <summary>Pure sampling of at most 512 perimeter positions; no environment policy, IO, hashes, or raster retention.</summary>
public static class FrameEdgeSampling
{
    /// <summary>Samples tightly packed BGRA32 without reading the interior or copying a frame.</summary>
    public static FrameEdgeSummary Capture(byte[] pixels, int width, int height) =>
        pixels.LongLength != checked((long)width * height * 4) ? throw new ArgumentException("Invalid BGRA frame.") :
        Capture(width, height, checked(width * 4), (x, y) => BitConverter.ToUInt32(pixels, checked((y * width + x) * 4)));

    /// <summary>Samples evenly spaced edge positions including endpoints from a caller-owned pixel reader.</summary>
    public static FrameEdgeSummary Capture(int width, int height, int stride, Func<int, int, uint> pixel)
    {
        if (width < 1 || height < 1 || stride < 1) throw new ArgumentOutOfRangeException(nameof(width));
        int horizontal = Math.Min(width, 128), vertical = Math.Min(height, 128), minimumAlpha = 255, maximumAlpha = 0;
        int Count(int length, int count, Func<int, uint> read)
        {
            int dark = 0;
            for (int i = 0; i < count; i++)
            {
                int at = count == 1 ? 0 : (int)((long)i * (length - 1) / (count - 1));
                uint value = read(at); int alpha = (int)(value >> 24);
                minimumAlpha = Math.Min(minimumAlpha, alpha); maximumAlpha = Math.Max(maximumAlpha, alpha);
                if ((value & 255) <= 32 && ((value >> 8) & 255) <= 32 && ((value >> 16) & 255) <= 32) dark++;
            }
            return dark;
        }
        int top = Count(width, horizontal, x => pixel(x, 0)), bottom = Count(width, horizontal, x => pixel(x, height - 1));
        int left = Count(height, vertical, y => pixel(0, y)), right = Count(height, vertical, y => pixel(width - 1, y));
        return new(width, height, stride, horizontal, vertical, top, bottom, left, right, minimumAlpha, maximumAlpha);
    }
}

/// <summary>One bounded pipeline observation, joined through its existing request operation id.</summary>
public sealed record TiffEdgeStage(string Stage, FrameEdgeSummary Samples);

/// <summary>Opt-in geometry and perimeter receipts; absence means no edge measurement was requested.</summary>
public sealed record TiffEdgeCapture(Guid SourceGeneration, int PageIndex, int QuarterTurns, PageRenderRegion Region,
    string Resampling, bool SeparateAnnotations, TiffEdgeStage[] Stages)
{
    /// <summary>The existing diagnostic header budget omitted one or more observations.</summary>
    public bool Truncated { get; init; }
}
