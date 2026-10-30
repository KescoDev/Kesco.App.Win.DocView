using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit Search checkbox geometry with native themed glyphs and ordinary WPF input/accessibility.</summary>
/// <remarks>The measured list row has a 13-unit glyph, a five-unit caption gap and a 17-unit first-line frame.
/// These settings are local to Search; no implicit control styles, font scaling or image references are installed.</remarks>
internal static class LegacySearchVisuals
{
    private static readonly DependencyProperty HighContrastProperty = DependencyProperty.RegisterAttached(
        "HighContrast", typeof(bool), typeof(LegacySearchVisuals), new FrameworkPropertyMetadata(false));
    /// <summary>Uses the native LISTVIEW border palette while retaining the actual conditions ListBox.</summary>
    internal static FrameworkElement ConditionsFrame(ListBox list)
    {
        if (ExperimentalVisualTheme.Current != DocView.Infrastructure.InterfaceVariant.Legacy) return list;
        list.BorderBrush = Brushes.Transparent;
        var frame = new Grid();
        frame.Children.Add(list);
        frame.Children.Add(new LegacySearchConditionsBorder { IsHitTestVisible = false, Focusable = false });
        return frame;
    }
    /// <summary>Paints the Search summary's sunken frame without replacing its scrolling or item controls.</summary>
    internal static FrameworkElement SummaryFrame(ListBox list)
    {
        if (ExperimentalVisualTheme.Current != DocView.Infrastructure.InterfaceVariant.Legacy) return list;
        // The original one-unit border plus one-unit ListBox padding already reserves two units.
        // Keep that content origin while reserving both frame lines outside the ScrollViewer.
        list.BorderThickness = new Thickness(2);
        list.BorderBrush = Brushes.Transparent;
        list.Padding = new Thickness(0);
        var frame = new Grid();
        frame.Children.Add(list);
        frame.Children.Add(new LegacySearchSummaryFrame { IsHitTestVisible = false, Focusable = false });
        return frame;
    }
    /// <summary>Replaces only Search action chrome; the Button retains its layout, content, input and accessibility.</summary>
    internal static Button SearchAction(Button button)
    {
        if (ExperimentalVisualTheme.Current != DocView.Infrastructure.InterfaceVariant.Legacy || SystemParameters.HighContrast) return button;
        var style = new Style(typeof(Button), button.Style ?? System.Windows.Application.Current.TryFindResource(typeof(Button)) as Style);
        style.Setters.Add(new Setter(HighContrastProperty, new DynamicResourceExtension(SystemParameters.HighContrastKey)));
        var root = new FrameworkElementFactory(typeof(Grid));
        var chrome = new FrameworkElementFactory(typeof(LegacySearchButtonChrome));
        chrome.SetValue(UIElement.IsHitTestVisibleProperty, false);
        // The transparent themed corners composite over the actual Search parent
        // surface, not WPF's unrelated Button.Background interior color.
        chrome.SetValue(LegacySearchButtonChrome.SurfaceProperty, InterfaceBrushes.Control);
        Bind(chrome, LegacySearchButtonChrome.HotProperty, nameof(UIElement.IsMouseOver));
        Bind(chrome, LegacySearchButtonChrome.PressedProperty, nameof(ButtonBase.IsPressed));
        Bind(chrome, LegacySearchButtonChrome.DefaultedProperty, nameof(Button.IsDefaulted));
        root.AppendChild(chrome);
        var contentFrame = new FrameworkElementFactory(typeof(Border));
        contentFrame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        contentFrame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        Bind(contentFrame, Border.BorderThicknessProperty, nameof(Control.BorderThickness));
        Bind(contentFrame, Border.PaddingProperty, nameof(Control.Padding));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        Bind(content, FrameworkElement.HorizontalAlignmentProperty, nameof(Control.HorizontalContentAlignment));
        Bind(content, FrameworkElement.VerticalAlignmentProperty, nameof(Control.VerticalContentAlignment));
        Bind(content, UIElement.SnapsToDevicePixelsProperty, nameof(UIElement.SnapsToDevicePixels));
        contentFrame.AppendChild(content); root.AppendChild(contentFrame);
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = root }));
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(SystemColors.ControlDarkBrushKey)));
        style.Triggers.Add(disabled);
        var contrast = new MultiTrigger();
        contrast.Conditions.Add(new Condition(UIElement.IsEnabledProperty, false));
        contrast.Conditions.Add(new Condition(HighContrastProperty, true));
        contrast.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(SystemColors.GrayTextBrushKey)));
        style.Triggers.Add(contrast);
        button.Style = style;
        return button;
    }
    internal static Style? CheckBoxStyle(bool conditionRow)
    {
        if (ExperimentalVisualTheme.Current != DocView.Infrastructure.InterfaceVariant.Legacy) return null;
        var style = new Style(typeof(CheckBox), System.Windows.Application.Current.TryFindResource(typeof(CheckBox)) as Style);
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(HighContrastProperty, new DynamicResourceExtension(SystemParameters.HighContrastKey)));
        var root = new FrameworkElementFactory(typeof(DockPanel));
        root.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var glyph = new FrameworkElementFactory(typeof(LegacySearchCheckGlyph));
        glyph.SetValue(FrameworkElement.WidthProperty, 13d); glyph.SetValue(FrameworkElement.HeightProperty, 13d);
        glyph.SetValue(DockPanel.DockProperty, Dock.Left);
        glyph.SetValue(FrameworkElement.VerticalAlignmentProperty, conditionRow ? VerticalAlignment.Top : VerticalAlignment.Center);
        glyph.SetValue(FrameworkElement.MarginProperty, conditionRow ? new Thickness(0, 2, 0, 0) : new Thickness(0));
        Bind(glyph, LegacySearchCheckGlyph.CheckedProperty, nameof(ToggleButton.IsChecked));
        Bind(glyph, LegacySearchCheckGlyph.HotProperty, nameof(UIElement.IsMouseOver));
        Bind(glyph, LegacySearchCheckGlyph.PressedProperty, nameof(ButtonBase.IsPressed));
        Bind(glyph, LegacySearchCheckGlyph.SurfaceProperty, nameof(Control.Background));
        root.AppendChild(glyph);
        var caption = new FrameworkElementFactory(typeof(ContentPresenter));
        caption.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        caption.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        // A 13-unit text line centers inside the same 17-unit row as the glyph: (17 - 13) / 2.
        caption.SetValue(FrameworkElement.MarginProperty, new Thickness(5, conditionRow ? 2 : 0, 0, 0));
        if (!conditionRow) caption.SetValue(FrameworkElement.MinHeightProperty, 17d);
        caption.SetValue(FrameworkElement.VerticalAlignmentProperty, conditionRow ? VerticalAlignment.Top : VerticalAlignment.Center);
        root.AppendChild(caption);
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(CheckBox)) { VisualTree = root }));
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        // Legacy non-high-contrast checkbox text uses the native ControlDark role (160 in the captured scheme).
        disabled.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(SystemColors.ControlDarkBrushKey)));
        style.Triggers.Add(disabled);
        var contrast = new MultiTrigger();
        contrast.Conditions.Add(new Condition(UIElement.IsEnabledProperty, false));
        contrast.Conditions.Add(new Condition(HighContrastProperty, true));
        contrast.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(SystemColors.GrayTextBrushKey)));
        style.Triggers.Add(contrast);
        return style;
    }

    private static void Bind(FrameworkElementFactory target, DependencyProperty property, string path) =>
        target.SetBinding(property, new Binding(path) { RelativeSource = RelativeSource.TemplatedParent });
}

/// <summary>Draws only a BUTTON checkbox part at the actual WPF target DPI; owns no windows or input.</summary>
/// <remarks>Each render releases its theme, DC and bitmap. No native resources or screenshot assets survive
/// the render. High contrast and unavailable native theming use system-color vector marks.</remarks>
internal sealed class LegacySearchCheckGlyph : FrameworkElement
{
    // Cache only permanent API/platform absence, never a transient theme-open failure or High Contrast.
    private static bool nativeThemeAvailable = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063);
    private HwndSource? notificationSource;
    private bool listening;
    internal static readonly DependencyProperty CheckedProperty = DependencyProperty.Register(nameof(Checked), typeof(bool?), typeof(LegacySearchCheckGlyph), Render(false));
    internal static readonly DependencyProperty HotProperty = DependencyProperty.Register(nameof(Hot), typeof(bool), typeof(LegacySearchCheckGlyph), Render(false));
    internal static readonly DependencyProperty PressedProperty = DependencyProperty.Register(nameof(Pressed), typeof(bool), typeof(LegacySearchCheckGlyph), Render(false));
    internal static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(Brush), typeof(LegacySearchCheckGlyph), Render(SystemColors.WindowBrush));
    public bool? Checked { get => (bool?)GetValue(CheckedProperty); set => SetValue(CheckedProperty, value); }
    public bool Hot { get => (bool)GetValue(HotProperty); set => SetValue(HotProperty, value); }
    public bool Pressed { get => (bool)GetValue(PressedProperty); set => SetValue(PressedProperty, value); }
    public Brush Surface { get => (Brush)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
    private static FrameworkPropertyMetadata Render(object value) => new(value, FrameworkPropertyMetadataOptions.AffectsRender);
    static LegacySearchCheckGlyph() => IsEnabledProperty.OverrideMetadata(typeof(LegacySearchCheckGlyph), Render(true));

    public LegacySearchCheckGlyph()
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
        {
            source.AddHook(SystemMessage);
            source.Disposed += SourceDisposed;
        }
        InvalidateVisual();
    }

    private void StopListening()
    {
        if (!listening) return;
        listening = false;
        SystemParameters.StaticPropertyChanged -= SystemSettingsChanged;
        if (notificationSource is { } source)
        {
            source.Disposed -= SourceDisposed;
            if (!source.IsDisposed) source.RemoveHook(SystemMessage);
        }
        notificationSource = null;
    }

    private void SourceDisposed(object? sender, EventArgs args) => StopListening();
    private void SystemSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (Dispatcher.CheckAccess()) { if (listening) InvalidateVisual(); }
        else if (!Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(new Action(() => { if (listening) InvalidateVisual(); }));
    }

    private IntPtr SystemMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Reopen theme data on the next render; no theme handle or rendered native pixels are cached here.
        if (message is 0x031A /* WM_THEMECHANGED */ or 0x0015 /* WM_SYSCOLORCHANGE */ or 0x001A /* WM_SETTINGCHANGE */)
            InvalidateVisual();
        return IntPtr.Zero;
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = Math.Max(1, (int)Math.Round(ActualWidth * dpi.DpiScaleX)), height = Math.Max(1, (int)Math.Round(ActualHeight * dpi.DpiScaleY));
        int state = (Checked == true ? 4 : Checked is null ? 8 : 0) + (!IsEnabled ? 4 : Pressed ? 3 : Hot ? 2 : 1);
        if (nativeThemeAvailable && !SystemParameters.HighContrast && Surface is SolidColorBrush surface &&
            TryDraw(width, height, (uint)Math.Round(dpi.PixelsPerInchX), state, surface.Color, out var image))
        {
            // Generated at the destination pixel dimensions; this is native control drawing, not a scaled reference image.
            context.DrawImage(image, new Rect(0, 0, width / dpi.DpiScaleX, height / dpi.DpiScaleY));
            return;
        }
        var color = IsEnabled ? SystemColors.ControlTextBrush : SystemColors.GrayTextBrush;
        var pen = new Pen(color, 1);
        context.DrawRectangle(Surface ?? SystemColors.WindowBrush, pen, new Rect(.5, .5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1)));
        if (Checked is null) context.DrawRectangle(color, null, new Rect(3, 5, Math.Max(1, ActualWidth - 6), 3));
        else if (Checked == true)
        {
            var mark = new StreamGeometry(); using (var draw = mark.Open()) { draw.BeginFigure(new Point(3, 6), false, false); draw.LineTo(new Point(5, 9), true, false); draw.LineTo(new Point(10, 3), true, false); }
            context.DrawGeometry(null, new Pen(color, 1.5), mark);
        }
    }

    private bool TryDraw(int width, int height, uint dpi, int state, Color background, out BitmapSource? image)
    {
        image = null;
        IntPtr theme = IntPtr.Zero, dc = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            var window = Window.GetWindow(this);
            var handle = window is null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
            theme = OpenThemeDataForDpi(handle, "BUTTON", dpi);
            if (theme == IntPtr.Zero) return false;
            dc = CreateCompatibleDC(IntPtr.Zero); if (dc == IntPtr.Zero) return false;
            var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            bitmap = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || bits == IntPtr.Zero) return false;
            previous = SelectObject(dc, bitmap); if (previous == IntPtr.Zero || previous == new IntPtr(-1)) return false;
            var pixels = new byte[checked(width * height * 4)];
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = background.B; pixels[i + 1] = background.G; pixels[i + 2] = background.R; pixels[i + 3] = 255; }
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            var bounds = new NativeRect { Right = width, Bottom = height };
            if (DrawThemeBackground(theme, dc, 3 /* BP_CHECKBOX */, state, ref bounds, IntPtr.Zero) < 0) return false;
            GdiFlush(); Marshal.Copy(bits, pixels, 0, pixels.Length);
            // GDI theme drawing does not preserve the alpha channel; parent surface is already composited above.
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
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
