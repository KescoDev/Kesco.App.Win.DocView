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
            string sizeDiagnostic = Environment.GetEnvironmentVariable("DOCVIEW_QA_OUTPUT_SIZE") ?? "Ordinary";
            if (sizeDiagnostic is not ("Ordinary" or "Minimum" or "Wide") || sizeDiagnostic != "Ordinary" && outputFixture is null)
                throw new ArgumentException("Output size diagnostic accepts Ordinary/Minimum/Wide for actual output views only.");
            if (sizeDiagnostic == "Minimum")
            {
                if (!double.IsFinite(window.MinWidth) || !double.IsFinite(window.MinHeight) || window.MinWidth <= 0 || window.MinHeight <= 0)
                    throw new InvalidOperationException("The product must declare its supported minimum; no invented dimensions.");
                window.Width = window.MinWidth; window.Height = window.MinHeight;
            }
            else if (sizeDiagnostic == "Wide") window.WindowState = WindowState.Maximized;
            if (archiveFixture is not null) archiveFixture.Show(); else window.Show(); await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            if (outputFixture is not null)
            {
                try
                {
                    using var shown = new FileStream(Path.Combine(output, "shown-not-ready.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    JsonSerializer.Serialize(shown, new { Status = "NOT_READY", ReadyChecksPassed = false, BehaviorAcceptance = false, VisualAcceptance = false,
                        Pid = Environment.ProcessId, ObservedUtc = DateTimeOffset.UtcNow, WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(),
                        ProcessExecutable = Environment.ProcessPath, ProductView = type.FullName, ActualProductView = true, FixtureMode = mode,
                        ProductAssemblyPath = assembly.Location, ProductAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))),
                        HelperAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Assembly.GetExecutingAssembly().Location))),
                        DiagnosticOutputSize = sizeDiagnostic, DiagnosticSoftwareRenderingOverride = softwareDiagnostic,
                        NormalApplicationComposition = false, LegacyBaseline = false, ReadOnlyGettersOnly = true,
                        BeforeExistingWaitReady = true, ActualGeometry = ShownWindowGeometry(window),
                        OutputFixture = outputFixture.Facts(), LocalFixture = outputFixture.LocalFacts(),
                        Scope = "Shown/ContextIdle identity and actual geometry only; admission, frame and strong readiness have not completed. No early ready or PASS." }, new JsonSerializerOptions { WriteIndented = true });
                }
                catch (Exception shownFailure)
                {
                    // Optional evidence must not bypass the existing owned-window cleanup.
                    try { await (Task)type.GetMethod("CloseOwnedAsync", flags)!.Invoke(window, null)!; }
                    catch (Exception cleanupFailure) { throw new AggregateException("Shown-not-ready observation and mandatory owned cleanup both failed.", shownFailure, cleanupFailure); }
                    throw;
                }
            }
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
                DiagnosticOutputSize = sizeDiagnostic, ProductMinWidth = window.MinWidth, ProductMinHeight = window.MinHeight,
                SearchFixture = searchFixture?.Facts(), OutputFixture = outputFixture?.Facts(), LocalFixture = outputFixture?.LocalFacts(), ArchiveFixture = archiveFixture?.Facts(), SourcePins = ReviewedViewSourcePins(mode),
                HelperAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Assembly.GetExecutingAssembly().Location))),
                DeliberateButtonShiftDip = shift, Theme = "Legacy", Culture = CultureInfo.CurrentCulture.Name, UICulture = CultureInfo.CurrentUICulture.Name,
                PhysicalDpiScaleX = dpi.DpiScaleX, PhysicalDpiScaleY = dpi.DpiScaleY, TargetVisualDpiScaleX = dpi.DpiScaleX, TargetVisualDpiScaleY = dpi.DpiScaleY,
                DpiNote = "VisualTreeHelper target scale only; not independent physical monitor/session DPI proof", PhysicalMonitorDpi = (double?)null,
                RuntimeGeometrySpace = "Window client-relative WPF DIP; independent physical pixels require Inspector capture", Environment.OSVersion.VersionString, Controls = controls,
                RuntimeControls = RuntimeControlFacts(window, includeUnidentifiedText: true) }, new JsonSerializerOptions { WriteIndented = true }));
            // Owned fixture lifetime; close-file is a test protocol, never a substitute for user keyboard acceptance.
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            System.Runtime.ExceptionServices.ExceptionDispatchInfo? observationFailure = null;
            bool renderDiagnosticCaptured = false;
            try
            {
                while (window.IsVisible && !File.Exists(Path.Combine(output, "close.request")))
                {
                    if (searchFixture is not null)
                        await ObserveSearchConditionsRequestsAsync(window, output, searchFixture.State, limit.Token);
                    if (!renderDiagnosticCaptured && outputFixture is not null
                        && Environment.GetEnvironmentVariable("DOCVIEW_QA_CAPTURE_RENDER_TREE") == "1")
                    {
                        limit.Token.ThrowIfCancellationRequested();
                        CaptureRenderTreeDiagnostic(window, output);
                        renderDiagnosticCaptured = true;
                    }
                    if (outputFixture is not null && Environment.GetEnvironmentVariable("DOCVIEW_QA_OUTPUT_RESIZE") == "1")
                    {
                        for (int sample = 1; sample <= 24; sample++)
                        {
                            string observation = Path.Combine(output, "observe-layout-" + sample + ".json");
                            if (!File.Exists(Path.Combine(output, "observe-layout-" + sample + ".request")) || File.Exists(observation)) continue;
                            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle, limit.Token);
                            limit.Token.ThrowIfCancellationRequested();
                            WritePublicVisualGeometry(window, observation, new { FixedGetterSample = sample,
                                NoLayoutOrModelMutation = true, OutputFixture = outputFixture.Facts() }, beforeReadiness: false);
                        }
                        foreach (string resize in new[] { "wide", "minimum", "width464", "width465", "width466", "width480", "width492",
                            "width480-return", "width466-return", "width465-return", "width464-return", "width522-height345", "width522-height329", "width522-height329-after345" })
                        {
                            string receipt = Path.Combine(output, "resize-" + resize + ".json");
                            if (!File.Exists(Path.Combine(output, "resize-" + resize + ".request")) || File.Exists(receipt)) continue;
                            limit.Token.ThrowIfCancellationRequested();
                            if (resize == "wide") window.WindowState = WindowState.Maximized;
                            else
                            {
                                window.WindowState = WindowState.Normal;
                                // Fixed F01 low-height observations around the measured widest-control boundary.
                                window.Width = resize switch { "width464" or "width464-return" => 464, "width465" or "width465-return" => 465,
                                    "width466" or "width466-return" => 466, "width480" or "width480-return" => 480, "width492" => 492,
                                    "width522-height345" or "width522-height329" or "width522-height329-after345" => 522, _ => window.MinWidth };
                                window.Height = resize switch { "width522-height345" => 345, "width522-height329" or "width522-height329-after345" => 329, _ => window.MinHeight };
                            }
                            if (Environment.GetEnvironmentVariable("DOCVIEW_QA_LAYOUT_TRACE") == "1")
                                for (int sample = 0; sample < 16; sample++)
                                {
                                    await Task.Delay(40, limit.Token);
                                    limit.Token.ThrowIfCancellationRequested();
                                    WritePublicVisualGeometry(window, Path.Combine(output, "trace-" + resize + "-" + sample + ".json"),
                                        new { Sample = sample, GetterTraceOnly = true, OutputFixture = outputFixture.Facts() }, beforeReadiness: false);
                                }
                            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle, limit.Token);
                            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle, limit.Token);
                            limit.Token.ThrowIfCancellationRequested();
                            WritePublicVisualGeometry(window, receipt, new { FixedDiagnosticResize = resize,
                                ActualProductView = true, PhysicalDpiSimulation = false, NormalApplicationComposition = false,
                                OutputFixture = outputFixture.Facts() }, beforeReadiness: false);
                            await Task.Delay(100, limit.Token);
                            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle, limit.Token);
                            limit.Token.ThrowIfCancellationRequested();
                            WritePublicVisualGeometry(window, Path.Combine(output, "resize-" + resize + "-stable.json"),
                                new { FixedDiagnosticResize = resize, SecondGetterObservation = true,
                                    OutputFixture = outputFixture.Facts() }, beforeReadiness: false);
                        }
                    }
                    await Task.Delay(50, limit.Token);
                }
            }
            catch (OperationCanceledException) when (limit.IsCancellationRequested) { }
            catch (Exception error) { observationFailure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error); }
            try
            {
                if (archiveFixture is not null)
                {
                    // Getter-only evidence before the existing owned cleanup disposes the Save model.
                    using var archiveObservation = new FileStream(Path.Combine(output, "archive-before-close-observation.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    var focused = System.Windows.Input.Keyboard.FocusedElement;
                    JsonSerializer.Serialize(archiveObservation, new { Pid = Environment.ProcessId, ObservedUtc = DateTimeOffset.UtcNow,
                        WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(), ReadOnlyGettersOnly = true,
                        BeforeExistingCloseOwnedAsync = true, ActualProductView = true, NormalApplicationComposition = false,
                        ActualApplicationWindows = ActualApplicationWindowFacts(), ArchiveFixture = archiveFixture.Facts(),
                        Focus = focused is DependencyObject focusedObject ? new {
                            ElementType = focusedObject.GetType().FullName,
                            AutomationId = AutomationProperties.GetAutomationId(focusedObject),
                            IsInsideSaveWindow = Window.GetWindow(focusedObject) == window,
                            OwningWindowAutomationId = Window.GetWindow(focusedObject) is { } focusWindow ? AutomationProperties.GetAutomationId(focusWindow) : null
                        } : null
                    }, new JsonSerializerOptions { WriteIndented = true });
                }
                if (outputFixture is not null)
                {
                    // Preserve actual names/neighbors/navigation/frame before the existing close disposes editors.
                    // No commands, readiness injection or product state assignment are performed here.
                    using var observation = new FileStream(Path.Combine(output, "before-close-observation.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    JsonSerializer.Serialize(observation, new { Pid = Environment.ProcessId, ObservedUtc = DateTimeOffset.UtcNow,
                        WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(), ReadOnlyGettersOnly = true, BeforeExistingCloseOwnedAsync = true,
                        ActualProductView = true, NormalApplicationComposition = false, LegacyBaseline = false,
                        DiagnosticSoftwareRenderingOverride = softwareDiagnostic, StableFrameMustBeReviewed = true,
                        ActualApplicationWindows = ActualApplicationWindowFacts(),
                        OutputFixture = outputFixture.Facts() }, new JsonSerializerOptions { WriteIndented = true });
                }
            }
            catch (Exception error)
            {
                observationFailure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(observationFailure is null
                    ? error : new AggregateException("Diagnostic resize and preclose observation failed.", observationFailure.SourceException, error));
            }
            finally
            {
                try
                {
                    await (Task)type.GetMethod("CloseOwnedAsync", flags)!.Invoke(window, null)!;
                    if (archiveFixture is not null) await archiveFixture.ReleaseAsync();
                    if (searchFixture is not null)
                    {
                        Exception? searchCleanupFailure = null;
                        try { await searchFixture.DrainObservationsAsync(); }
                        catch (Exception error) { searchCleanupFailure = error; }
                        try { await searchFixture.Controller.DisposeAsync(); }
                        catch (Exception error)
                        { searchCleanupFailure = searchCleanupFailure is null ? error : new AggregateException("Search drain and dispose both failed.", searchCleanupFailure, error); }
                        if (searchCleanupFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(searchCleanupFailure).Throw();
                    }
                }
                catch (Exception cleanupFailure) when (observationFailure is not null)
                { throw new AggregateException("Output observation and mandatory owned cleanup both failed.", observationFailure.SourceException, cleanupFailure); }
            }
            observationFailure?.Throw(); // Failed observation never proceeds to a successful closed receipt.
            File.WriteAllText(Path.Combine(output, "closed.json"), JsonSerializer.Serialize(new { Pid = Environment.ProcessId, FixtureMode = mode, SourceWindowClosed = !window.IsVisible,
                SearchFixture = searchFixture?.Facts(), OutputFixture = outputFixture?.Facts(), LocalFixture = outputFixture?.LocalFacts(), ArchiveFixture = archiveFixture?.Facts(), SqlCalls = 0, ActualSqlWrites = 0, ActualArchiveWrites = 0, ActualMailSends = 0, ActualWrites = (int?)null,
                WriteAccounting = "Local private artifacts and explicitly owned local exports are reported in LocalFixture; no global zero-filesystem-write claim", DeadlineExpired = limit.IsCancellationRequested }, new JsonSerializerOptions { WriteIndented = true }));
            app.Shutdown();
        };
        app.Run(); return 0;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject value)
    { yield return value; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(value); i++) foreach (var child in Descendants(VisualTreeHelper.GetChild(value, i))) yield return child; }

    private static object[] ActualApplicationWindowFacts() => System.Windows.Application.Current.Windows.Cast<Window>().Select(candidate => (object)new
    {
        WindowType = candidate.GetType().FullName, AutomationId = AutomationProperties.GetAutomationId(candidate), candidate.Title,
        candidate.IsVisible, candidate.IsActive, candidate.IsEnabled,
        ExistingWindowHandle = new WindowInteropHelper(candidate).Handle.ToInt64(), // Handle getter only; never EnsureHandle.
        OwnerReference = candidate.Owner is { } owner ? new
        {
            WindowType = owner.GetType().FullName, AutomationId = AutomationProperties.GetAutomationId(owner),
            ExistingWindowHandle = new WindowInteropHelper(owner).Handle.ToInt64()
        } : null
    }).ToArray();

    private static object ShownWindowGeometry(Window window)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        bool clientAvailable = GetFixtureClientRect(new WindowInteropHelper(window).Handle, out var client);
        return new
        {
            window.ActualWidth, window.ActualHeight, ProductMinWidth = window.MinWidth, ProductMinHeight = window.MinHeight,
            WindowState = window.WindowState.ToString(), window.IsVisible,
            NativeClientRectAvailable = clientAvailable,
            NativeClientWidthPx = clientAvailable ? (int?)(client.Right - client.Left) : null,
            NativeClientHeightPx = clientAvailable ? (int?)(client.Bottom - client.Top) : null,
            ClientWidthDip = clientAvailable ? (double?)((client.Right - client.Left) / dpi.DpiScaleX) : null,
            ClientHeightDip = clientAvailable ? (double?)((client.Bottom - client.Top) / dpi.DpiScaleY) : null,
            TargetVisualDpiScaleX = dpi.DpiScaleX, TargetVisualDpiScaleY = dpi.DpiScaleY,
            ClientDipDerivation = "Native GetClientRect divided by target VisualTreeHelper DPI; independent physical session DPI still requires external evidence."
        };
    }
    [StructLayout(LayoutKind.Sequential)] private struct FixtureClientRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetClientRect")] private static extern bool GetFixtureClientRect(IntPtr hwnd, out FixtureClientRect rectangle);
}
