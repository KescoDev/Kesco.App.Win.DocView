using System.Runtime.InteropServices;

namespace DocView.Presentation.Wpf;

/// <summary>Measures source label cells with Windows GDI+ while WPF retains text rendering and input.</summary>
/// <remarks>No window is created or drawn. Each bounded batch owns its startup token, parent DC,
/// graphics, family and fonts on one worker thread. No native resources survive the batch.</remarks>
internal static class LegacySearchSummaryMeasurement
{
    internal readonly record struct Fragment(string Text, bool Italic);
    internal const int MaximumFragments = 162;
    private const int MaximumFragmentLength = 2048, MaximumTotalLength = 8192;

    internal static bool IsCurrentTarget(IntPtr hwnd, int pid, double scaleX, double scaleY) => OwnedAtDpi(hwnd, pid, scaleX, scaleY);

    internal static Task<double[]?> MeasureAsync(IntPtr hwnd, int pid, double scaleX, double scaleY, Fragment[] fragments)
    {
        if (fragments.Length > MaximumFragments || fragments.Any(part => part.Text.Length > MaximumFragmentLength) ||
            fragments.Sum(part => (long)part.Text.Length) > MaximumTotalLength ||
            !double.IsFinite(scaleX) || !double.IsFinite(scaleY) || scaleX <= 0 || scaleY <= 0) return Task.FromResult<double[]?>(null);
        // The worker receives only immutable text/style values and an existing HWND identity.
        return Task.Run(() => Measure(hwnd, pid, scaleX, scaleY, fragments));
    }

    private static double[]? Measure(IntPtr hwnd, int pid, double scaleX, double scaleY, Fragment[] fragments)
    {
        IntPtr token = IntPtr.Zero, dc = IntPtr.Zero, graphics = IntPtr.Zero, family = IntPtr.Zero;
        IntPtr regular = IntPtr.Zero, italic = IntPtr.Zero;
        try
        {
            if (!OwnedAtDpi(hwnd, pid, scaleX, scaleY)) return null;
            var startup = new Startup { Version = 1 };
            Check(GdiplusStartup(out token, ref startup, IntPtr.Zero));
            dc = GetDC(hwnd); if (dc == IntPtr.Zero) return null;
            Check(GdipCreateFromHDC(dc, out graphics));
            Check(GdipSetPageUnit(graphics, 2)); // UnitPixel on this private graphics only.
            Check(GdipCreateFontFamilyFromName("Verdana", IntPtr.Zero, out family));
            var pixels = (float)(8d * 96 * scaleY / 72);
            Check(GdipCreateFont(family, pixels, 0, 2, out regular));
            Check(GdipCreateFont(family, pixels, 2, 2, out italic));
            var widths = new double[fragments.Length];
            for (var i = 0; i < fragments.Length; i++)
            {
                if (fragments[i].Text.Length == 0) continue;
                var layout = new RectangleF();
                Check(GdipMeasureString(graphics, fragments[i].Text, fragments[i].Text.Length,
                    fragments[i].Italic ? italic : regular, ref layout, IntPtr.Zero, out var bounds, out _, out _));
                if (!float.IsFinite(bounds.Width) || bounds.Width < 0) return null;
                widths[i] = Math.Ceiling(bounds.Width) / scaleX;
            }
            return OwnedAtDpi(hwnd, pid, scaleX, scaleY) ? widths : null;
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning("Native Search summary measurement unavailable: {0}", error.GetType().Name);
            return null;
        }
        finally
        {
            if (italic != IntPtr.Zero) GdipDeleteFont(italic);
            if (regular != IntPtr.Zero) GdipDeleteFont(regular);
            if (family != IntPtr.Zero) GdipDeleteFontFamily(family);
            if (graphics != IntPtr.Zero) GdipDeleteGraphics(graphics);
            if (dc != IntPtr.Zero) ReleaseDC(hwnd, dc);
            if (token != IntPtr.Zero) GdiplusShutdown(token);
        }
    }

    private static bool OwnedAtDpi(IntPtr hwnd, int pid, double scaleX, double scaleY)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || GetWindowThreadProcessId(hwnd, out var actualPid) == 0 || actualPid != (uint)pid) return false;
        var dpi = GetDpiForWindow(hwnd);
        return dpi != 0 && Math.Abs(dpi - 96 * scaleX) < .01 && Math.Abs(dpi - 96 * scaleY) < .01;
    }
    private static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException("GDI+ measurement status " + status);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Startup
    { public uint Version; public IntPtr DebugCallback; public int SuppressBackgroundThread, SuppressExternalCodecs; }
    [StructLayout(LayoutKind.Sequential)] private struct RectangleF { public float X, Y, Width, Height; }
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdiplusStartup(out IntPtr token, ref Startup input, IntPtr output);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern void GdiplusShutdown(IntPtr token);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdipCreateFromHDC(IntPtr dc, out IntPtr graphics);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdipSetPageUnit(IntPtr graphics, int unit);
    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int GdipCreateFontFamilyFromName(string name, IntPtr collection, out IntPtr family);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, out IntPtr font);
    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int GdipMeasureString(IntPtr graphics, string text, int length, IntPtr font, ref RectangleF layout, IntPtr format, out RectangleF bounds, out int fitted, out int lines);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdipDeleteFont(IntPtr font);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdipDeleteFontFamily(IntPtr family);
    [DllImport("gdiplus.dll", ExactSpelling = true)] private static extern int GdipDeleteGraphics(IntPtr graphics);
}
