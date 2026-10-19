using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный cabinet2.ico, общий для окон приложения, исполняемого файла и области уведомлений.</summary>
internal static class LegacyApplicationIcon
{
    private static bool installed;
    internal static ImageSource Source { get; } = Load();
    private static ImageSource Load()
    {
        using var stream = typeof(LegacyApplicationIcon).Assembly.GetManifestResourceStream("DocView.LegacyIcon")!;
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad); image.Freeze(); return image;
    }
    internal static void Install()
    {
        if (installed) return; installed = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => { if (sender is Window window && window.Icon is null) window.Icon = Source; }));
    }
    internal static nint CreateNative()
    {
        using var stream = typeof(LegacyApplicationIcon).Assembly.GetManifestResourceStream("DocView.LegacyIcon")!;
        using var memory = new MemoryStream(); stream.CopyTo(memory); byte[] data = memory.ToArray();
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4)); int best = 0, distance = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int width = data[6 + i * 16] == 0 ? 256 : data[6 + i * 16];
            if (Math.Abs(width - 32) < distance) { best = i; distance = Math.Abs(width - 32); }
        }
        int entry = 6 + best * 16;
        int length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry + 8)));
        int offset = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry + 12)));
        nint icon = CreateIconFromResourceEx(data.AsSpan(offset, length).ToArray(), (uint)length, true, 0x30000, 0, 0, 0);
        return icon != 0 ? icon : throw new InvalidOperationException("Legacy tray icon unavailable.");
    }
    [DllImport("user32.dll")] private static extern nint CreateIconFromResourceEx(byte[] bits, uint size, [MarshalAs(UnmanagedType.Bool)] bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(nint icon);
}
