using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    [StructLayout(LayoutKind.Sequential)] private struct ClientRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size; public int Width, Height; public ushort Planes, Bits;
        public uint Compression, ImageSize; public int XPixels, YPixels; public uint Colors, Important;
    }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out ClientRect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);

    /// <summary>Captures only this process's actual client HWND, including its margin, without sampling the desktop or foreign windows.</summary>
    private static object NativeCapture(Window window, string name)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (!GetClientRect(handle, out var rect)) throw new InvalidDataException("Owned client rectangle unavailable.");
        int width = rect.Right, height = rect.Bottom;
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new InvalidDataException("Native capture bound exceeded.");
        IntPtr source = GetDC(handle), memory = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(source);
            var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            bitmap = CreateDIBSection(source, ref info, 0, out var pixels, IntPtr.Zero, 0);
            if (source == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero) throw new InvalidDataException("Native capture allocation failed.");
            previous = SelectObject(memory, bitmap);
            if (!PrintWindow(handle, memory, 3)) throw new InvalidDataException("Owned PrintWindow failed.");
            byte[] bytes = new byte[checked(width * height * 4)]; Marshal.Copy(pixels, bytes, 0, bytes.Length);
            if (!bytes.Where((_, index) => index % 4 != 3).Any(x => x != 0)) throw new InvalidDataException("Native capture is blank.");
            var image = BitmapSource.Create(width, height, GetDpiForWindow(handle), GetDpiForWindow(handle), PixelFormats.Bgr32, null, bytes, width * 4);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            string file = name + "-native.png";
            using (var stream = File.Create(Path.Combine(directory, file))) encoder.Save(stream);
            return new
            {
                File = file,
                Kind = "OWNED_HWND_CLIENT_PRINTWINDOW",
                width,
                height,
                Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, file))))
            };
        }
        finally
        {
            if (previous != IntPtr.Zero) SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            if (source != IntPtr.Zero) ReleaseDC(handle, source);
        }
    }
}
