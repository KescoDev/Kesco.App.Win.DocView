using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DocView.UiUnification.Probe;

/// <summary>Owned visual observer around the existing synthetic feature proof; changes no View/VM state.</summary>
/// <remarks>Only test-process WPF windows are observed, never another process. Raster scales are explicitly
/// separate from measured native DPI. No global application resources, style injection or reflection patches.</remarks>
internal static partial class Launcher
{
    private static string directory = "";
    private static readonly List<object> evidence = [];
    private static bool baselineCapture;
    private static bool followup;
    private static string scenario = "";
    private static uint expectedDpi = 96;
    private static bool verifyNames;
    [DllImport("user32.dll")] private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--native-print-worker")
            return DocView.Presentation.Wpf.NativePrintWorker.Run(args[1]);
        if (args.Length != 2 || Console.ReadLine() != "RUN") return 2;
        var modeParts = args[1].Split('@');
        if (modeParts.Length > 3 || modeParts.Length >= 2 && !uint.TryParse(modeParts[1], out expectedDpi)) return 2;
        verifyNames = modeParts.Length == 3 && modeParts[2] == "names";
        args[1] = modeParts[0];
        followup = args[1].EndsWith("-keyboard", StringComparison.Ordinal);
        if (followup) args[1] = args[1][..^9];
        baselineCapture = args[1].EndsWith("-before", StringComparison.Ordinal);
        if (baselineCapture) args[1] = args[1][..^7];
        bool remaining = args[1] is "search" or "people" or "catalog" or "folders" or "metadata" or "panes";
        followup |= remaining;
        if (!remaining && args[1] is not ("features" or "scanner" or "dialogs")) return 2;
        directory = Path.GetFullPath(args[0]);
        if (!directory.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(directory)) return 2;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.CurrentCulture;
        if (remaining) return Remaining(args[1]);
        if (args[1] == "dialogs") return Dialogs();
        // Invoke the unchanged existing proof entry only after our supervisor assigned its process job.
        Console.SetIn(new StringReader("RUN\n"));
        var main = typeof(DocView.B15B18.GuiProof.Program).GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic)!;
        string[] proofArgs = args[1] == "scanner" ? [directory, "--completion-devices"] : [directory];
        int result = (int)main.Invoke(null, [proofArgs])!;
        File.WriteAllText(Path.Combine(directory, "visual-captures.json"), JsonSerializer.Serialize(evidence));
        return result;
    }

    /// <summary>Finite paint settling between geometry changes; the fixture awaits this seam before its next action.</summary>
    internal static async Task CaptureOwnedAsync(Window window)
    {
        await SettleAsync(window);
        uint actualDpi = GetDpiForWindow(new WindowInteropHelper(window).Handle);
        if (followup && actualDpi != expectedDpi)
        {
            File.WriteAllText(Path.Combine(directory, "dpi-blocked.json"), JsonSerializer.Serialize(new { Status = "BLOCKED_ENV", expectedDpi, actualDpi }));
            throw new InvalidOperationException("Native DPI mismatch.");
        }
        Capture(window, "normal");
        if (followup) await AuditKeyboardAsync(window);
        if (window.MinWidth <= 0 || window.MinHeight <= 0 || window.SizeToContent != SizeToContent.Manual) return;
        double width = window.Width, height = window.Height;
        try
        {
            window.Width = window.MinWidth; window.Height = window.MinHeight;
            await SettleAsync(window); Capture(window, "minimum");
            if (followup && window.GetType().Name is "FolderRuleEditorWindow" or "SearchDocumentPickerWindow" or "DocumentPropertiesWindow" or "PrintWindow" or "ScannerWindow" or "FaxWindow") await AuditKeyboardAsync(window);
        }
        finally { window.Width = width; window.Height = height; await SettleAsync(window); }
    }

    private static async Task SettleAsync(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(180); // Test-only bounded wait for the owned HWND/DWM repaint after resize.
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static void Capture(Window window, string size)
    {
        if (!window.IsVisible || window.Content is not FrameworkElement root) return;
        root.UpdateLayout();
        bool layoutPassed = true;
        try { CheckLayout(window, root); }
        catch (InvalidDataException) when (baselineCapture) { layoutPassed = false; }
        int width = (int)Math.Ceiling(root.ActualWidth), height = (int)Math.Ceiling(root.ActualHeight);
        if (width <= 0 || height <= 0 || width > 2400 || height > 1800) throw new InvalidDataException("Capture dimensions exceeded bound.");
        string name = window.GetType().Name + "-" + evidence.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var nativeImage = NativeCapture(window, name);
        var images = new List<object>();
        foreach (double scale in new[] { 1d, 1.25d, 1.5d, 2d })
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale),
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            {
                var bounds = new Rect(0, 0, width, height);
                drawing.DrawRectangle(window.Background ?? SystemColors.WindowBrush, null, bounds);
                drawing.DrawRectangle(new VisualBrush(root)
                {
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(root), bounds.Size),
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = bounds,
                    Stretch = Stretch.None
                }, null, bounds);
            }
            bitmap.Render(visual); bitmap.Freeze();
            string file = name + "-raster" + ((int)(100 * scale)).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(Path.Combine(directory, file))) encoder.Save(stream);
            images.Add(new { File = file, Scale = scale, Kind = "WPF_CLIENT_RASTER_SCALE_NOT_NATIVE_DPI", Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, file)))) });
        }
        evidence.Add(new
        {
            View = window.GetType().Name,
            Scenario = scenario,
            BaselineCapture = baselineCapture,
            LayoutPassed = layoutPassed,
            Size = size,
            NativeDpi = GetDpiForWindow(new WindowInteropHelper(window).Handle),
            DpiAwareness = GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(new WindowInteropHelper(window).Handle)),
            width,
            height,
            window.MinWidth,
            window.MinHeight,
            Font = window.FontFamily.Source,
            window.FontSize,
            Fields = Descendants(root).OfType<TextBox>().Where(x => AutomationProperties.GetAutomationId(x).Length > 0).Select(x => new
            {
                Id = AutomationProperties.GetAutomationId(x),
                x.ActualHeight,
                x.ActualWidth,
                VerticalAlignment = x.VerticalAlignment.ToString(),
                x.MinLines,
                x.MaxLines
            }).ToArray(),
            WorkArea = new { SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height },
            Commands = Descendants(root).OfType<Button>().Where(x => AutomationProperties.GetAutomationId(x).Length > 0).Select(x => new
            {
                Id = AutomationProperties.GetAutomationId(x),
                x.IsEnabled,
                x.IsDefault,
                x.IsCancel,
                TabIndex = KeyboardNavigation.GetTabIndex(x),
                x.ActualWidth,
                x.ActualHeight,
                Bounds = Bounds(x, root)
            }).ToArray(),
            Lists = Descendants(root).OfType<ItemsControl>().Where(x => x is DataGrid or ListBox).Select(x => new
            {
                Id = AutomationProperties.GetAutomationId(x),
                x.ActualWidth,
                x.ActualHeight,
                Count = x.Items.Count,
                Virtualized = VirtualizingPanel.GetIsVirtualizing(x)
            }).ToArray(),
            ActualVisibleWindow = true,
            SyntheticData = true,
            Images = images
            ,
            NativeImage = nativeImage
        });
        File.WriteAllText(Path.Combine(directory, "visual-captures.json"), JsonSerializer.Serialize(evidence));
    }

    private static object Bounds(FrameworkElement child, FrameworkElement root)
    {
        var bounds = child.TransformToAncestor(root).TransformBounds(new Rect(child.RenderSize));
        return new { bounds.X, bounds.Y, bounds.Width, bounds.Height };
    }

    /// <summary>Regression for disappearing history rows and footer commands displaced by fixed settings.</summary>
    private static void CheckLayout(Window window, FrameworkElement root)
    {
        var controls = Descendants(root).OfType<FrameworkElement>().ToArray();
        if (window.GetType().Name == "MailHistoryWindow")
        {
            var rows = controls.Single(x => AutomationProperties.GetAutomationId(x) == "B15.Conversations");
            if (rows.ActualHeight < 40 || rows.ActualWidth < 100) throw new InvalidDataException("History list displaced.");
        }
        string[] footer = window.GetType().Name switch
        {
            "PrintWindow" => ["B16.Preview", "B16.Submit", "B16.Reconcile", "B16.Reprint", "B16.CancelJob", "B16.Cleanup", "B16.Return", "B16.Close"],
            "ScannerWindow" => ["B17.ScannerStart", "B17.ScannerCancel", "B17.ScannerClose"],
            _ => []
        };
        foreach (var id in footer)
        {
            var control = controls.Single(x => AutomationProperties.GetAutomationId(x) == id);
            var bounds = control.TransformToAncestor(root).TransformBounds(new Rect(control.RenderSize));
            if (bounds.Width < 24 || bounds.Height < 12 || bounds.Left < -1 || bounds.Top < -1 ||
                bounds.Right > root.ActualWidth + 1 || bounds.Bottom > root.ActualHeight + 1)
                throw new InvalidDataException("Footer outside viewport.");
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
