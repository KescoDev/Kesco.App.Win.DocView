using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (2 or 3)) throw new ArgumentException("Usage: FixtureHost <fresh-output-directory> <button-shift-DIP> [ArchiveChoice|SearchInitial|DiskInitial|EmailInitial|ArchiveInitial]");
        string output = Path.GetFullPath(args[0]); if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Fresh output required.");
        Directory.CreateDirectory(output); double shift = double.Parse(args[1], CultureInfo.InvariantCulture);
        if (shift is < 0 or > 12) throw new ArgumentOutOfRangeException(nameof(shift));
        string mode = args.Length == 3 ? args[2] : "ArchiveChoice";
        if (mode is not ("ArchiveChoice" or "SearchInitial" or "DiskInitial" or "EmailInitial" or "ArchiveInitial") || mode != "ArchiveChoice" && shift != 0) throw new ArgumentException("Only ArchiveChoice permits a deliberate archive-button shift.");
        bool softwareDiagnostic = Environment.GetEnvironmentVariable("DOCVIEW_QA_SOFTWARE_RENDER") switch
        {
            null or "" or "0" => false,
            "1" => true,
            _ => throw new ArgumentException("Diagnostic software render flag accepts only0/1.")
        };
        // A process-local diagnostic comparison, never a product setting or ordinary-entry PASS.
        if (softwareDiagnostic) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var assembly = typeof(ImageOutputWindow).Assembly; const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        app.Startup += async (_, _) =>
        {
            string settings = Path.Combine(output, "theme.json"); File.WriteAllText(settings, "{\"UserInterface\":{\"Variant\":\"Legacy\"}}");
            assembly.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme", true)!.GetMethod("Initialize", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, [settings]);
            SearchInitialFixture? searchFixture = mode == "SearchInitial" ? CreateSearchInitialFixture(assembly, output) : null;
            OutputInitialFixture? outputFixture = mode is "DiskInitial" or "EmailInitial" ? CreateOutputInitialFixture(mode, output) : null;
            ArchiveInitialFixture? archiveFixture = mode == "ArchiveInitial" ? CreateArchiveInitialFixture(output) : null;
            var type = archiveFixture is not null ? archiveFixture.Window.GetType() : outputFixture is not null ? typeof(ImageOutputWindow) : assembly.GetType(mode == "SearchInitial" ? "DocView.Presentation.Wpf.SourceSearchWindow" : "DocView.Presentation.Wpf.NativeSaveArchiveWindow", true)!;
            var choices = new NativeDocumentSaveArchive[] { new(1, 1, "SyntheticServer", "", "", false), new(2, 1, "SyntheticServer", "", "", false) };
            var window = archiveFixture?.Window ?? outputFixture?.Window ?? searchFixture?.Window ?? (Window)Activator.CreateInstance(type, flags, null, [choices], null)!;
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            // Diagnostic host discovery only: expose this owned product-view fixture to window inventory tools.
            window.ShowInTaskbar = true;
            if (archiveFixture is not null) archiveFixture.Show(); else window.Show(); await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            if (searchFixture is not null) await searchFixture.WaitReadyAsync();
            if (outputFixture is not null) await outputFixture.WaitReadyAsync();
            if (archiveFixture is not null) await archiveFixture.WaitReadyAsync();
            // Deliberate test defect applied to an actual product control, exclusively in this fixture process.
            if (shift != 0) Descendants(window).OfType<Button>().Single(x => AutomationProperties.GetAutomationId(x) == "Save.Native.Archive.Accept").RenderTransform = new TranslateTransform(shift, 0);
            window.UpdateLayout(); await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            var dpi = VisualTreeHelper.GetDpi(window);
            var controls = RuntimeControlFacts(window);
            File.WriteAllText(Path.Combine(output, "ready.json"), JsonSerializer.Serialize(new { Pid = Environment.ProcessId,
                WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(), ProductView = type.FullName, ActualProductView = true,
                ProductAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))), ProductAssemblyPath = assembly.Location,
                LegacyBaseline = false, NormalApplicationComposition = false,
                DiagnosticShowInTaskbarOverride = true,
                FixtureMode = mode, InitialState = mode switch { "ArchiveInitial" => $"Authored {archiveFixture!.State} new-document requisites; pinned three-page TIFF and fixture preferences", "SearchInitial" => $"Authored {searchFixture!.State} search; not saved-edit or review-only", "DiskInitial" => $"Authored {outputFixture!.State} local Disk; no archive or mail authority", "EmailInitial" => $"Authored {outputFixture!.State} Email; synthetic sender, no mail authority", _ => "Synthetic archive choices" },
                DiagnosticSoftwareRenderingOverride = softwareDiagnostic, ProcessRenderMode = System.Windows.Media.RenderOptions.ProcessRenderMode.ToString(),
                SearchFixture = searchFixture?.Facts(), OutputFixture = outputFixture?.Facts(), LocalFixture = outputFixture?.LocalFacts(), ArchiveFixture = archiveFixture?.Facts(), SourcePins = ReviewedViewSourcePins(mode),
                HelperAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Assembly.GetExecutingAssembly().Location))),
                DeliberateButtonShiftDip = shift, Theme = "Legacy", Culture = CultureInfo.CurrentCulture.Name, UICulture = CultureInfo.CurrentUICulture.Name,
                PhysicalDpiScaleX = dpi.DpiScaleX, PhysicalDpiScaleY = dpi.DpiScaleY, TargetVisualDpiScaleX = dpi.DpiScaleX, TargetVisualDpiScaleY = dpi.DpiScaleY,
                DpiNote = "VisualTreeHelper target scale only; not independent physical monitor/session DPI proof", PhysicalMonitorDpi = (double?)null,
                RuntimeGeometrySpace = "Window client-relative WPF DIP; independent physical pixels require Inspector capture", Environment.OSVersion.VersionString, Controls = controls,
                RuntimeControls = RuntimeControlFacts(window, includeUnidentifiedText: true) }, new JsonSerializerOptions { WriteIndented = true }));
            // Owned fixture lifetime; close-file is a test protocol, never a substitute for user keyboard acceptance.
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try { while (window.IsVisible && !File.Exists(Path.Combine(output, "close.request"))) await Task.Delay(50, limit.Token); } catch (OperationCanceledException) { }
            await (Task)type.GetMethod("CloseOwnedAsync", flags)!.Invoke(window, null)!;
            if (searchFixture is not null)
            {
                await searchFixture.DrainObservationsAsync();
                await searchFixture.Controller.DisposeAsync();
            }
            if (archiveFixture is not null) await archiveFixture.ReleaseAsync();
            File.WriteAllText(Path.Combine(output, "closed.json"), JsonSerializer.Serialize(new { Pid = Environment.ProcessId, FixtureMode = mode, SourceWindowClosed = !window.IsVisible,
                SearchFixture = searchFixture?.Facts(), OutputFixture = outputFixture?.Facts(), LocalFixture = outputFixture?.LocalFacts(), ArchiveFixture = archiveFixture?.Facts(), SqlCalls = 0, ActualSqlWrites = 0, ActualArchiveWrites = 0, ActualMailSends = 0, ActualWrites = (int?)null,
                WriteAccounting = "Local private artifacts and explicitly owned local exports are reported in LocalFixture; no global zero-filesystem-write claim", DeadlineExpired = limit.IsCancellationRequested }, new JsonSerializerOptions { WriteIndented = true }));
            app.Shutdown();
        };
        app.Run(); return 0;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject value)
    { yield return value; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(value); i++) foreach (var child in Descendants(VisualTreeHelper.GetChild(value, i))) yield return child; }
}
