using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Search conditions border color from the native LISTVIEW theme at the actual parent window DPI.</summary>
internal sealed class LegacySearchConditionsBorder : FrameworkElement
{
    private static readonly DependencyProperty FallbackProperty = DependencyProperty.Register(
        "Fallback", typeof(Brush), typeof(LegacySearchConditionsBorder),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty HighContrastProperty = DependencyProperty.Register(
        "HighContrast", typeof(bool), typeof(LegacySearchConditionsBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    private HwndSource? source;

    internal LegacySearchConditionsBorder()
    {
        SetResourceReference(FallbackProperty, SystemColors.WindowFrameBrushKey);
        SetResourceReference(HighContrastProperty, SystemParameters.HighContrastKey);
        Loaded += (_, _) =>
        {
            StopListening();
            source = PresentationSource.FromVisual(this) as HwndSource;
            if (source is not null) { source.AddHook(SystemMessage); source.Disposed += SourceDisposed; }
            InvalidateVisual();
        };
        Unloaded += (_, _) => StopListening();
    }

    private void SourceDisposed(object? sender, EventArgs args) => StopListening();
    private void StopListening()
    {
        if (source is null) return;
        source.Disposed -= SourceDisposed;
        if (!source.IsDisposed) source.RemoveHook(SystemMessage);
        source = null;
    }
    private IntPtr SystemMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is 0x031A /* WM_THEMECHANGED */ or 0x0015 /* WM_SYSCOLORCHANGE */ or
            0x001A /* WM_SETTINGCHANGE */ or 0x02E0 /* WM_DPICHANGED */) InvalidateVisual();
        return IntPtr.Zero;
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (ActualWidth < 2 || ActualHeight < 2) return;
        Brush brush = (Brush)GetValue(FallbackProperty);
        if (!(bool)GetValue(HighContrastProperty) && TryBorderColor(out Color color))
        { var themed = new SolidColorBrush(color); themed.Freeze(); brush = themed; }
        context.DrawRectangle(brush, null, new Rect(0, 0, ActualWidth, 1));
        context.DrawRectangle(brush, null, new Rect(0, ActualHeight - 1, ActualWidth, 1));
        context.DrawRectangle(brush, null, new Rect(0, 1, 1, ActualHeight - 2));
        context.DrawRectangle(brush, null, new Rect(ActualWidth - 1, 1, 1, ActualHeight - 2));
    }

    private bool TryBorderColor(out Color color)
    {
        color = default;
        IntPtr theme = IntPtr.Zero;
        try
        {
            var window = Window.GetWindow(this);
            var handle = window is null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return false; // Never create a window handle to obtain a palette.
            var dpi = VisualTreeHelper.GetDpi(this);
            theme = OpenThemeDataForDpi(handle, "LISTVIEW", (uint)Math.Round(dpi.PixelsPerInchX));
            if (theme == IntPtr.Zero || GetThemeColor(theme, 0, 0, 3801 /* TMT_BORDERCOLOR */, out uint rgb) < 0) return false;
            color = Color.FromRgb((byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16));
            return true;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        finally { if (theme != IntPtr.Zero) CloseThemeData(theme); }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenThemeDataForDpi(IntPtr window, string classes, uint dpi);
    [DllImport("uxtheme.dll")]
    private static extern int GetThemeColor(IntPtr theme, int part, int state, int property, out uint color);
    [DllImport("uxtheme.dll")]
    private static extern int CloseThemeData(IntPtr theme);
}
