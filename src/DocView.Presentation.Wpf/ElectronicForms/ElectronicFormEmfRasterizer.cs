using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Системное декодирование GDI EMF ограничено помощником задания; исходные 300 DPI и только наблюдаемые кадр и бумага.</summary>
internal static class ElectronicFormEmfRasterizer
{
    internal static (BitmapSource Bitmap, ElectronicFormRenderedPage Page) Render(byte[] bytes, XElement? settings, XNamespace ns)
    {
        if (bytes.Length is < 88 or > 18 * 1024 * 1024 || BinaryPrimitives.ReadInt32LittleEndian(bytes) != 1 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)) != 0x464D4520) throw new InvalidDataException("Wrong original EMF bytes.");
        double frameWidth = (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(32)) - (double)BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24))) / 100d;
        double frameHeight = (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(36)) - (double)BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(28))) / 100d;
        double widthMm = frameWidth, heightMm = frameHeight; // Не растягиваем содержимое EMF до отдельного размера бумаги.
        if (!double.IsFinite(widthMm) || !double.IsFinite(heightMm) || widthMm <= 0 || heightMm <= 0 || frameWidth <= 0 || frameHeight <= 0)
            throw new InvalidDataException("Missing original physical report geometry.");
        double widthPixels = Math.Ceiling(widthMm / 25.4 * 300), heightPixels = Math.Ceiling(heightMm / 25.4 * 300);
        if (widthPixels is < 1 or > 16384 || heightPixels is < 1 or > 16384 || widthPixels * heightPixels > 16777216)
            throw new InvalidDataException("Unbounded report geometry.");
        int width = (int)widthPixels, height = (int)heightPixels;
        var page = new ElectronicFormRenderedPage(width, height, widthMm, heightMm,
            Read(settings?.Element(ns + "Margins"), "Left"), Read(settings?.Element(ns + "Margins"), "Top"),
            Read(settings?.Element(ns + "Margins"), "Right"), Read(settings?.Element(ns + "Margins"), "Bottom"),
            Read(settings?.Element(ns + "PaperSize"), "Width"), Read(settings?.Element(ns + "PaperSize"), "Height"));
        var bitmapInfo = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        nint emf = 0, dc = 0, bitmap = 0, previous = 0;
        try
        {
            emf = SetEnhMetaFileBits((uint)bytes.Length, bytes); dc = CreateCompatibleDC(0);
            if (emf == 0 || dc == 0) throw new InvalidDataException("Native EMF open failed.");
            bitmap = CreateDIBSection(dc, ref bitmapInfo, 0, out nint pixels, 0, 0);
            if (bitmap == 0 || pixels == 0) throw new InvalidDataException("Native raster allocation failed.");
            previous = SelectObject(dc, bitmap);
            if (previous == 0 || previous == -1 || !PatBlt(dc, 0, 0, width, height, 0x00FF0062)) throw new InvalidDataException("Native raster initialization failed.");
            var bounds = new Rect { Right = width, Bottom = height };
            if (!PlayEnhMetaFile(dc, emf, ref bounds)) throw new InvalidDataException("Native EMF playback failed.");
            byte[] raster = new byte[checked(width * height * 4)]; Marshal.Copy(pixels, raster, 0, raster.Length);
            var source = BitmapSource.Create(width, height, 300, 300, PixelFormats.Bgr32, null, raster, width * 4); source.Freeze();
            return (source, page);
        }
        finally { if (previous != 0 && previous != -1) SelectObject(dc, previous); if (bitmap != 0) DeleteObject(bitmap); if (dc != 0) DeleteDC(dc); if (emf != 0) DeleteEnhMetaFile(emf); }
        double? Read(XElement? parent, string name)
        {
            string? value = parent?.Element(ns + name)?.Value; if (value is null) return null;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) || !double.IsFinite(parsed) || parsed < 0)
                throw new InvalidDataException("Invalid original page settings."); return parsed;
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int X, Y; public uint Used, Important; }
    [DllImport("gdi32.dll")] private static extern nint SetEnhMetaFileBits(uint size, byte[] data);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(nint handle);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool PlayEnhMetaFile(nint dc, nint emf, ref Rect rectangle);
    [DllImport("gdi32.dll")] private static extern bool PatBlt(nint dc, int x, int y, int width, int height, uint operation);
}
