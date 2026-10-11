using BitMiracle.LibTiff.Classic;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

/// <summary>Independent floating overlap oracle over bounded raw RGBA strips, without the product resampler/mapping.</summary>
internal static class GrayDetailReference
{
    internal static void Check(string source, PageFrame frame, EditorDetailViewport viewport)
    {
        var geometry = frame.SourceGeometry!;
        using var file = Tiff.Open(source, "r");
        if (!file.SetDirectory((short)geometry.PageIndex) || file.IsTiled() ||
            file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() != 1 ||
            file.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt() != 1 ||
            file.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt() != 8 ||
            file.GetFieldDefaulted(TiffTag.PHOTOMETRIC)[0].ToInt() != 1)
            throw new InvalidOperationException("GrayReferenceOutsideAdmittedSource");
        int width = file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        int rows = Math.Min(height, file.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt());
        if (rows < 1 || (long)width * rows > 4 * 1024 * 1024) throw new InvalidOperationException("GrayReferenceBlockBudget");
        var strips = new Dictionary<int, int[]>(); long bytes = 0;
        bool swapped = (geometry.QuarterTurns & 1) != 0;
        double dw = swapped ? viewport.Source.Height : viewport.Source.Width;
        double dh = swapped ? viewport.Source.Width : viewport.Source.Height;
        // Follow native source rows even after rotation, avoiding random redecoding of a long strip sequence.
        int outer = swapped ? frame.Width : frame.Height, inner = swapped ? frame.Height : frame.Width;
        for (int a = 0; a < outer; a++) for (int b = 0; b < inner; b++)
        {
            int x = swapped ? a : b, y = swapped ? b : a;
            double dx0 = x * dw / frame.Width, dx1 = (x + 1d) * dw / frame.Width;
            double dy0 = y * dh / frame.Height, dy1 = (y + 1d) * dh / frame.Height;
            var r = viewport.Source;
            (double x0, double y0, double x1, double y1) = geometry.QuarterTurns switch
            {
                0 => (r.X + dx0, r.Y + dy0, r.X + dx1, r.Y + dy1),
                1 => (r.X + dy0, r.Bottom - dx1, r.X + dy1, r.Bottom - dx0),
                2 => (r.Right - dx1, r.Bottom - dy1, r.Right - dx0, r.Bottom - dy0),
                _ => (r.Right - dy1, r.Y + dx0, r.Right - dy0, r.Y + dx1)
            };
            double sum = 0;
            for (int sy = (int)Math.Floor(y0); sy < Math.Ceiling(y1); sy++)
            {
                double wy = Math.Max(0, Math.Min(y1, sy + 1d) - Math.Max(y0, sy));
                for (int sx = (int)Math.Floor(x0); sx < Math.Ceiling(x1); sx++)
                {
                    double wx = Math.Max(0, Math.Min(x1, sx + 1d) - Math.Max(x0, sx));
                    sum += Gray(sx, sy) * wx * wy;
                }
            }
            int expected = (int)Math.Round(sum / ((x1 - x0) * (y1 - y0)), MidpointRounding.ToEven);
            int offset = (y * frame.Width + x) * 4;
            for (int c = 0; c < 3; c++) if (Math.Abs(frame.Pixels[offset + c] - expected) > 1)
                throw new InvalidOperationException("MainDetailGrayCoverageMismatch");
            if (frame.Pixels[offset + 3] != 255) throw new InvalidOperationException("MainDetailGrayAlphaMismatch");
        }
        int Gray(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) throw new InvalidOperationException("GrayReferenceSourceBounds");
            int start = y / rows * rows;
            if (!strips.TryGetValue(start, out var block))
            {
                long required = (long)width * rows * 4;
                if (strips.Count >= 16 || bytes + required > 64 * 1024 * 1024) { strips.Clear(); bytes = 0; }
                block = new int[checked(width * rows)];
                if (!file.ReadRGBAStrip(start, block)) throw new InvalidOperationException("GrayReferenceDecodeFailed");
                strips.Add(start, block); bytes += required;
            }
            return block[(Math.Min(rows, height - start) - 1 - (y - start)) * width + x] & 255;
        }
    }
}
