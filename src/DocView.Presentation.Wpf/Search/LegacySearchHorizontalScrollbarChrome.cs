using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DocView.Presentation.Wpf;

/// <summary>Native Search horizontal thumb, arrow and normal page painting over existing WPF controls.</summary>
/// <remarks>Adorners have no hit target or measure effect on the adorned controls. Original templates,
/// track, commands, ranges, capture and automation stay in place, including every fallback path.</remarks>
internal static class LegacySearchHorizontalScrollbarChrome
{
    private static readonly DependencyProperty AttachmentProperty = DependencyProperty.RegisterAttached(
        "Attachment", typeof(Attachment), typeof(LegacySearchHorizontalScrollbarChrome), new PropertyMetadata(null));

    internal static void Attach(ListBox list)
    {
        if (list.GetValue(AttachmentProperty) is Attachment) return;
        var attachment = new Attachment(list); list.SetValue(AttachmentProperty, attachment); attachment.Start();
    }

    private sealed class Attachment(ListBox list)
    {
        private readonly Dictionary<Control, NativePart> parts = new();
        private DispatcherOperation? pending;
        private HwndSource? source;
        private bool loaded;
        internal void Start()
        {
            list.Loaded += Loaded; list.Unloaded += Unloaded;
            if (list.IsLoaded) Loaded(list, new RoutedEventArgs());
        }
        private void Loaded(object sender, RoutedEventArgs args)
        {
            if (loaded) return;
            loaded = true; list.LayoutUpdated += LayoutUpdated;
            source = PresentationSource.FromVisual(list) as HwndSource;
            if (source is { IsDisposed: false }) { source.AddHook(Message); source.Disposed += SourceDisposed; }
            Queue();
        }
        private void Unloaded(object sender, RoutedEventArgs args)
        {
            loaded = false; list.LayoutUpdated -= LayoutUpdated; pending?.Abort(); pending = null;
            Clear(); StopSource();
        }
        private void SourceDisposed(object? sender, EventArgs args) { Clear(); StopSource(); }
        private void StopSource()
        {
            if (source is null) return;
            source.Disposed -= SourceDisposed;
            if (!source.IsDisposed) source.RemoveHook(Message);
            source = null;
        }
        private IntPtr Message(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message is 0x031A or 0x0015 or 0x001A or 0x02E0)
            { foreach (var part in parts.Values) part.InvalidateRaster(); Queue(); }
            return IntPtr.Zero;
        }
        private void LayoutUpdated(object? sender, EventArgs args) => Queue();
        private void Queue()
        {
            if (!loaded || pending is not null || list.Dispatcher.HasShutdownStarted || list.Dispatcher.HasShutdownFinished) return;
            pending = list.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(Reconcile));
        }
        private void Reconcile()
        {
            pending = null;
            if (!loaded || !list.IsLoaded) return;
            try
            {
                var bars = VisualChildren(list).OfType<ScrollBar>().Where(bar => bar.Orientation == Orientation.Horizontal).Take(2).ToArray();
                if (bars.Length != 1 || bars[0].FlowDirection != FlowDirection.LeftToRight ||
                    bars[0].Template?.FindName("PART_Track", bars[0]) is not Track { Thumb: { } thumb } track || track.IsDirectionReversed)
                { Clear(); return; }
                var bar = bars[0];
                var buttons = VisualChildren(bar).OfType<RepeatButton>().ToArray();
                var left = buttons.Where(button => button.Command == ScrollBar.LineLeftCommand).Take(2).ToArray();
                var right = buttons.Where(button => button.Command == ScrollBar.LineRightCommand).Take(2).ToArray();
                if (left.Length != 1 || right.Length != 1 || track.DecreaseRepeatButton is not { } pageLeft || track.IncreaseRepeatButton is not { } pageRight ||
                    pageLeft.Command != ScrollBar.PageLeftCommand || pageRight.Command != ScrollBar.PageRightCommand) { Clear(); return; }
                var wanted = new[] { (Control: (Control)thumb, Role: Part.Thumb), (Control: (Control)left[0], Role: Part.Left), (Control: (Control)right[0], Role: Part.Right),
                    (Control: (Control)pageLeft, Role: Part.PageLeft), (Control: (Control)pageRight, Role: Part.PageRight) };
                foreach (var old in parts.Keys.Where(control => !wanted.Any(item => ReferenceEquals(item.Control, control)) ||
                    AdornerLayer.GetAdornerLayer(control) != parts[control].Layer).ToArray()) Remove(old);
                foreach (var item in wanted)
                {
                    if (parts.ContainsKey(item.Control) || AdornerLayer.GetAdornerLayer(item.Control) is not { } layer) continue;
                    var adorner = new NativePart(item.Control, bar, item.Role, layer, () => source is { IsDisposed: false } ? source.Handle : IntPtr.Zero);
                    try { layer.Add(adorner); parts.Add(item.Control, adorner); }
                    catch { adorner.Release(); throw; }
                }
            }
            catch (Exception error)
            {
                Clear(); System.Diagnostics.Trace.TraceWarning("Search scrollbar native chrome unavailable: {0}", error.GetType().Name);
            }
        }
        private void Remove(Control control)
        {
            var part = parts[control]; parts.Remove(control);
            try { part.Layer.Remove(part); }
            catch (InvalidOperationException error) { System.Diagnostics.Trace.TraceWarning("Search scrollbar adorner removal: {0}", error.GetType().Name); }
            finally { part.Release(); }
        }
        private void Clear() { foreach (var control in parts.Keys.ToArray()) Remove(control); }
    }

    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject parent)
    {
        var stack = new Stack<DependencyObject>(); stack.Push(parent); int count = 0;
        while (stack.Count != 0)
        {
            var current = stack.Pop();
            if (++count > 512) throw new InvalidOperationException("Search scrollbar visual budget exceeded.");
            if (!ReferenceEquals(current, parent)) yield return current;
            for (int i = VisualTreeHelper.GetChildrenCount(current) - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(current, i));
        }
    }
    private enum Part { Thumb, Left, Right, PageLeft, PageRight }
    private sealed class NativePart : Adorner
    {
        private static readonly DependencyProperty EnabledProperty = Flag("NativeEnabled", true);
        private static readonly DependencyProperty HotProperty = Flag("NativeHot", false);
        private static readonly DependencyProperty PressedProperty = Flag("NativePressed", false);
        private static readonly DependencyProperty DraggingProperty = Flag("NativeDragging", false);
        private static readonly DependencyProperty BarHotProperty = Flag("NativeBarHot", false);
        private static DependencyProperty Flag(string name, bool value) => DependencyProperty.Register(name, typeof(bool), typeof(NativePart),
            new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));
        private readonly Part part;
        private readonly Func<IntPtr> parentHandle;
        private BitmapSource? raster;
        private bool rasterAttempted;
        private (IntPtr Hwnd, int Width, int Height, uint Dpi, int State) rasterKey;
        internal AdornerLayer Layer { get; }
        internal NativePart(Control control, ScrollBar bar, Part part, AdornerLayer layer, Func<IntPtr> parentHandle) : base(control)
        {
            this.part = part; this.parentHandle = parentHandle; Layer = layer;
            IsHitTestVisible = false; Focusable = false; ClipToBounds = true;
            void Bind(DependencyProperty property, object source, string path) => BindingOperations.SetBinding(this, property, new Binding(path) { Source = source, Mode = BindingMode.OneWay });
            // Aero2 gates child input on bar hover. Native disabled painting
            // follows the owning bar; the real child input gate stays intact.
            Bind(EnabledProperty, bar, nameof(IsEnabled)); Bind(HotProperty, control, nameof(IsMouseOver));
            Bind(BarHotProperty, bar, nameof(IsMouseOver));
            if (control is Thumb) Bind(DraggingProperty, control, nameof(Thumb.IsDragging));
            if (control is RepeatButton) Bind(PressedProperty, control, nameof(ButtonBase.IsPressed));
        }
        internal void InvalidateRaster() { raster = null; rasterAttempted = false; InvalidateVisual(); }
        internal void Release() { BindingOperations.ClearAllBindings(this); raster = null; rasterAttempted = false; }
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { base.OnDpiChanged(oldDpi, newDpi); InvalidateRaster(); }
        private int State()
        {
            bool enabled = (bool)GetValue(EnabledProperty), hot = (bool)GetValue(HotProperty), barHot = (bool)GetValue(BarHotProperty);
            if (part is Part.PageLeft or Part.PageRight) return 1;
            if (part == Part.Thumb) return !enabled ? 4 : (bool)GetValue(DraggingProperty) ? 3 : hot ? 2 : barHot ? 5 : 1;
            int normal = part == Part.Left ? 9 : 13;
            return !enabled ? normal + 3 : (bool)GetValue(PressedProperty) ? normal + 2 : hot ? normal + 1 : barHot ? part == Part.Left ? 19 : 20 : normal;
        }
        protected override void OnRender(DrawingContext context)
        {
            base.OnRender(context);
            if (SystemParameters.HighContrast || !AdornedElement.IsVisible) return;
            // Only idle normal page painting is supported. The real RepeatButton
            // remains in charge of input; unproven states keep its original paint.
            if ((part is Part.PageLeft or Part.PageRight) && (!(bool)GetValue(EnabledProperty) || (bool)GetValue(HotProperty) ||
                (bool)GetValue(PressedProperty) || (bool)GetValue(BarHotProperty))) return;
            var size = AdornedElement.RenderSize; var dpi = VisualTreeHelper.GetDpi(AdornedElement);
            if (!double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width <= 0 || size.Height <= 0) return;
            double px = Math.Round(size.Width * dpi.DpiScaleX), py = Math.Round(size.Height * dpi.DpiScaleY);
            if (px < 1 || py < 1 || px > 4096 || py > 128 || Math.Abs(dpi.PixelsPerInchX - dpi.PixelsPerInchY) > .01) return;
            var hwnd = parentHandle(); if (hwnd == IntPtr.Zero) return;
            uint targetDpi = (uint)Math.Round(dpi.PixelsPerInchX);
            var key = (hwnd, (int)px, (int)py, targetDpi, State());
            if (!rasterAttempted || rasterKey != key)
            {
                int nativePart = part switch { Part.Thumb => 2, Part.PageLeft => 4, Part.PageRight => 5, _ => 1 };
                raster = DrawPart(hwnd, (int)px, (int)py, targetDpi, nativePart, key.Item5);
                rasterKey = key; rasterAttempted = true;
            }
            if (raster is not null) context.DrawImage(raster, new Rect(size));
        }
    }

    private static BitmapSource? DrawPart(IntPtr hwnd, int width, int height, uint dpi, int part, int state)
    {
        IntPtr theme = IntPtr.Zero, dc = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            if (GetDpiForWindow(hwnd) != dpi) return null;
            theme = OpenThemeDataForDpi(hwnd, "SCROLLBAR", dpi);
            if (theme == IntPtr.Zero || !IsThemePartDefined(theme, part, 0)) return null;
            // Normal horizontal arrows compose on the opaque system control surface.
            // Other partially transparent assets retain the existing WPF fallback.
            if (IsThemeBackgroundPartiallyTransparent(theme, part, state) && !(part == 1 && state is 9 or 13)) return null;
            dc = CreateCompatibleDC(IntPtr.Zero); if (dc == IntPtr.Zero) return null;
            var info = new BitmapInfo { Header = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 } };
            bitmap = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0); if (bitmap == IntPtr.Zero || bits == IntPtr.Zero) return null;
            previous = SelectObject(dc, bitmap); if (previous == IntPtr.Zero || previous == new IntPtr(-1)) return null;
            byte[] pixels = new byte[checked(width * height * 4)]; uint background = GetSysColor(15);
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = (byte)(background >> 16); pixels[i + 1] = (byte)(background >> 8); pixels[i + 2] = (byte)background; pixels[i + 3] = 255; }
            Marshal.Copy(pixels, 0, bits, pixels.Length); var rectangle = new NativeRect { Right = width, Bottom = height };
            if (DrawThemeBackground(theme, dc, part, state, ref rectangle, IntPtr.Zero) < 0 || !GdiFlush()) return null;
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            // BI_RGB GDI does not define the high byte. Native RGB is already
            // composited over our opaque system control surface.
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            var image = BitmapSource.Create(width, height, dpi, dpi, PixelFormats.Bgra32, null, pixels, width * 4); image.Freeze(); return image;
        }
        catch (Exception error) { System.Diagnostics.Trace.TraceWarning("Native Search scrollbar raster unavailable: {0}", error.GetType().Name); return null; }
        finally
        {
            IntPtr restored = previous == IntPtr.Zero || previous == new IntPtr(-1) ? IntPtr.Zero : SelectObject(dc, previous);
            bool selectionRestored = previous == IntPtr.Zero || previous == new IntPtr(-1) || restored != IntPtr.Zero && restored != new IntPtr(-1);
            // Delete the private DC first, so an unsuccessful restore cannot
            // leave our bitmap selected during its deletion.
            bool dcDeleted = dc == IntPtr.Zero || DeleteDC(dc);
            bool bitmapDeleted = bitmap == IntPtr.Zero || DeleteObject(bitmap);
            bool themeClosed = theme == IntPtr.Zero || CloseThemeData(theme) >= 0;
            if (!selectionRestored || !dcDeleted || !bitmapDeleted || !themeClosed)
                System.Diagnostics.Trace.TraceWarning("Native Search scrollbar resource cleanup was incomplete.");
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapHeader { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, ImageSize; public int XPels, YPels; public uint ColorsUsed, ColorsImportant; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo { public BitmapHeader Header; public uint Color; }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetSysColor(int index);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern IntPtr OpenThemeDataForDpi(IntPtr hwnd, string classes, uint dpi);
    [DllImport("uxtheme.dll")] private static extern int CloseThemeData(IntPtr theme);
    [DllImport("uxtheme.dll")] private static extern bool IsThemePartDefined(IntPtr theme, int part, int state);
    [DllImport("uxtheme.dll")] private static extern bool IsThemeBackgroundPartiallyTransparent(IntPtr theme, int part, int state);
    [DllImport("uxtheme.dll")] private static extern int DrawThemeBackground(IntPtr theme, IntPtr dc, int part, int state, ref NativeRect rectangle, IntPtr clip);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
