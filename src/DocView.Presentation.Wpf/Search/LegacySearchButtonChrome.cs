using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocView.Presentation.Wpf;

/// <summary>Search-only native BUTTON push-button background; WPF owns text, focus, input and automation.</summary>
/// <remarks>Renders at the current target DPI with the real parent HWND. Every render releases its theme,
/// private DC and bitmap. No screenshot assets, windows, native text, layout or command changes are involved.</remarks>
internal sealed class LegacySearchButtonChrome : FrameworkElement
{
    private static bool nativeThemeAvailable = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063);
    private HwndSource? notificationSource;
    private bool listening;
    internal static readonly DependencyProperty HotProperty = DependencyProperty.Register(nameof(Hot), typeof(bool), typeof(LegacySearchButtonChrome), Render(false));
    internal static readonly DependencyProperty PressedProperty = DependencyProperty.Register(nameof(Pressed), typeof(bool), typeof(LegacySearchButtonChrome), Render(false));
    internal static readonly DependencyProperty DefaultedProperty = DependencyProperty.Register(nameof(Defaulted), typeof(bool), typeof(LegacySearchButtonChrome), Render(false));
    internal static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(Brush), typeof(LegacySearchButtonChrome), Render(SystemColors.ControlBrush));
    public bool Hot { get => (bool)GetValue(HotProperty); set => SetValue(HotProperty, value); }
    public bool Pressed { get => (bool)GetValue(PressedProperty); set => SetValue(PressedProperty, value); }
    public bool Defaulted { get => (bool)GetValue(DefaultedProperty); set => SetValue(DefaultedProperty, value); }
    public Brush Surface { get => (Brush)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
    private static FrameworkPropertyMetadata Render(object value) => new(value, FrameworkPropertyMetadataOptions.AffectsRender);
    static LegacySearchButtonChrome() => IsEnabledProperty.OverrideMetadata(typeof(LegacySearchButtonChrome), Render(true));

    public LegacySearchButtonChrome()
    {
        Loaded += StartListening;
        Unloaded += (_, _) => StopListening();
    }
    private void StartListening(object sender, RoutedEventArgs args)
    {
        if (listening) return;
        listening = true;
        SystemParameters.StaticPropertyChanged += SystemSettingsChanged;
        notificationSource = PresentationSource.FromVisual(this) as HwndSource;
        if (notificationSource is { IsDisposed: false } source)
        { source.AddHook(SystemMessage); source.Disposed += SourceDisposed; }
        InvalidateVisual();
    }
    private void StopListening()
    {
        if (!listening) return;
        listening = false;
        SystemParameters.StaticPropertyChanged -= SystemSettingsChanged;
        if (notificationSource is { } source)
        { source.Disposed -= SourceDisposed; if (!source.IsDisposed) source.RemoveHook(SystemMessage); }
        notificationSource = null;
    }
    private void SourceDisposed(object? sender, EventArgs args) => StopListening();
    private void SystemSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (Dispatcher.CheckAccess()) { if (listening) InvalidateVisual(); }
        else if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(() => { if (listening) InvalidateVisual(); }));
    }
    private IntPtr SystemMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is 0x031A /* WM_THEMECHANGED */ or 0x0015 /* WM_SYSCOLORCHANGE */ or 0x001A /* WM_SETTINGCHANGE */ or 0x02E0 /* WM_DPICHANGED */)
            InvalidateVisual();
        return IntPtr.Zero;
    }
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        double pixelsWide = Math.Round(ActualWidth * dpi.DpiScaleX), pixelsHigh = Math.Round(ActualHeight * dpi.DpiScaleY);
        // Bound temporary native memory even for an unexpected oversized layout.
        if (pixelsWide is > 0 and <= 4096 && pixelsHigh is > 0 and <= 4096 && pixelsWide * pixelsHigh <= 1048576 &&
            ExperimentalVisualTheme.Current == DocView.Infrastructure.InterfaceVariant.Legacy && nativeThemeAvailable && !SystemParameters.HighContrast &&
            Surface is SolidColorBrush surface && TryDraw((int)pixelsWide, (int)pixelsHigh, (uint)Math.Round(dpi.PixelsPerInchX), surface.Color, out var image))
        {
            context.DrawImage(image, new Rect(0, 0, pixelsWide / dpi.DpiScaleX, pixelsHigh / dpi.DpiScaleY));
            return;
        }
        DrawSystemFallback(context);
    }
    private bool TryDraw(int width, int height, uint dpi, Color parentSurface, out BitmapSource? image)
    {
        image = null;
        IntPtr theme = IntPtr.Zero, dc = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            var window = Window.GetWindow(this);
            var handle = window is null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return false; // Never create/EnsureHandle a window to paint chrome.
            theme = OpenThemeDataForDpi(handle, "BUTTON", dpi); if (theme == IntPtr.Zero) return false;
            dc = CreateCompatibleDC(IntPtr.Zero); if (dc == IntPtr.Zero) return false;
            var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            bitmap = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || bits == IntPtr.Zero) return false;
            previous = SelectObject(dc, bitmap); if (previous == IntPtr.Zero || previous == new IntPtr(-1)) return false;
            var pixels = new byte[checked(width * height * 4)];
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = parentSurface.B; pixels[i + 1] = parentSurface.G; pixels[i + 2] = parentSurface.R; pixels[i + 3] = 255; }
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            int state = !IsEnabled ? 4 /* PBS_DISABLED */ : Pressed ? 3 /* PBS_PRESSED */ : Hot ? 2 /* PBS_HOT */ : Defaulted ? 5 /* PBS_DEFAULTED */ : 1 /* PBS_NORMAL */;
            var bounds = new NativeRect { Right = width, Bottom = height };
            if (DrawThemeBackground(theme, dc, 1 /* BP_PUSHBUTTON */, state, ref bounds, IntPtr.Zero) < 0) return false;
            if (!GdiFlush()) return false;
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // Parent surface is composited; GDI alpha is undefined.
            image = BitmapSource.Create(width, height, dpi, dpi, PixelFormats.Bgra32, null, pixels, width * 4); image.Freeze();
            return true;
        }
        catch (EntryPointNotFoundException) { nativeThemeAvailable = false; return false; }
        catch (DllNotFoundException) { nativeThemeAvailable = false; return false; }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            if (theme != IntPtr.Zero) CloseThemeData(theme);
        }
    }
    private void DrawSystemFallback(DrawingContext context)
    {
        // High Contrast/native-unavailable fallback uses system roles only.
        // Initial High Contrast keeps the ordinary WPF template in the factory.
        context.DrawRectangle(SystemParameters.HighContrast ? SystemColors.ControlBrush : Surface ?? SystemColors.ControlBrush, null, new Rect(0, 0, ActualWidth, ActualHeight));
        double inset = Defaulted && IsEnabled ? 1 : 0;
        if (inset != 0) context.DrawRectangle(null, new Pen(SystemColors.WindowFrameBrush, 1), new Rect(.5, .5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1)));
        var box = new Rect(inset + .5, inset + .5, Math.Max(0, ActualWidth - 2 * inset - 1), Math.Max(0, ActualHeight - 2 * inset - 1));
        if (SystemParameters.HighContrast)
        { context.DrawRectangle(null, new Pen(IsEnabled ? SystemColors.ControlTextBrush : SystemColors.GrayTextBrush, 1), box); return; }
        var upper = new Pen(Pressed ? SystemColors.ControlDarkBrush : SystemColors.ControlLightLightBrush, 1);
        var lower = new Pen(Pressed ? SystemColors.ControlLightLightBrush : SystemColors.ControlDarkBrush, 1);
        context.DrawLine(upper, box.TopLeft, box.TopRight); context.DrawLine(upper, box.TopLeft, box.BottomLeft);
        context.DrawLine(lower, box.BottomLeft, box.BottomRight); context.DrawLine(lower, box.TopRight, box.BottomRight);
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo
    { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int XPelsPerMeter, YPelsPerMeter; public uint ColorsUsed, ColorsImportant, Color; }
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern IntPtr OpenThemeDataForDpi(IntPtr window, string classList, uint dpi);
    [DllImport("uxtheme.dll")] private static extern int CloseThemeData(IntPtr theme);
    [DllImport("uxtheme.dll")] private static extern int DrawThemeBackground(IntPtr theme, IntPtr dc, int part, int state, ref NativeRect bounds, IntPtr clip);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
