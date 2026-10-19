using System.Runtime.InteropServices;

namespace DocView.Browser.LegacyHost;

/// <summary>Каждая системная Form владеет независимым Icon с сохранением исходных размеров ICO.</summary>
internal sealed class BrowserApplicationIcon58 : IDisposable
{
    internal Icon Original { get; }
    private readonly Icon small, big;
    private BrowserApplicationIcon58(Icon original)
    {
        Original = original;
        small = new Icon(original, SystemInformation.SmallIconSize);
        big = new Icon(original, SystemInformation.IconSize);
    }
    internal static BrowserApplicationIcon58 Load()
    {
        using var stream = typeof(BrowserApplicationIcon58).Assembly.GetManifestResourceStream("DocView.Browser.Icon")
            ?? throw new InvalidDataException("The original DocView browser icon resource is missing.");
        using var original = new Icon(stream);
        return new((Icon)original.Clone());
    }
    // WinForms does not install icons for TopLevel=false. Retain both native handles until HWND disposal.
    internal void Apply(nint hwnd)
    {
        SendMessageW(hwnd, 0x80, 0, small.Handle);
        SendMessageW(hwnd, 0x80, 1, big.Handle);
    }
    public void Dispose() { small.Dispose(); big.Dispose(); Original.Dispose(); }
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, uint message, nint parameter, nint data);
}
