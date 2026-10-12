using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

internal static partial class Program
{
    private static int Paused53(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "DocView own paused dispatcher diagnostic proof", Width = 420, Height = 280 };
        using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs") });
        using var logging = DocViewLoggingComposition.CreateFactory(provider);
        var type = Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.DesktopExceptionObserver")!;
        int closeRequests = 0; string? failure = null;
        var observer = (IDisposable)Activator.CreateInstance(type, Hidden, null,
            [app, window, logging.CreateLogger("DocView.Presentation.Wpf.DesktopExceptionObserver"),
             new Action(() => { closeRequests++; window.Close(); app.Shutdown(1); }),
             new Func<Task>(() => provider.DisposeAsync().AsTask()), null, TimeSpan.FromSeconds(10)], null)!;
        window.Loaded += (_, _) => app.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                // Test-only reflection of THIS dispatcher's hidden HWND; no global/native enumeration.
                object wrapper = typeof(Dispatcher).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app.Dispatcher)!;
                IntPtr target = (IntPtr)wrapper.GetType().GetProperty("Handle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(wrapper)!;
                try { throw new InvalidOperationException("Unrelated caught UI exception must not consume origin capture"); } catch (InvalidOperationException) { }
                var panel = new PausedMeasureProof(target);
                window.Content = panel; panel.Measure(new Size(120, 120));
            }
            catch (Exception error) { failure = error.ToString(); app.Shutdown(2); }
        }));
        int exit = app.Run(window); observer.Dispose();
        provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
        var detail = new System.Text.StringBuilder(); int origins = 0, fatal = 0, originLength = -1;
        int errorContexts = 0; bool contextComplete = true;
        foreach (string path in Directory.EnumerateFiles(Path.Combine(root, "logs"), "*.jsonl", SearchOption.AllDirectories))
            foreach (string line in File.ReadLines(path))
            {
                using var json = JsonDocument.Parse(line);
                var properties = json.RootElement.GetProperty("Properties");
                if (!properties.TryGetProperty("EventId", out var id)) continue;
                int number = id.GetProperty("Id").GetInt32();
                if (number == 1015) { origins++; originLength = properties.GetProperty("OriginLength").GetInt32(); }
                if (number == 1003) fatal++;
                if (number == 1016) detail.Append(properties.GetProperty("OriginDetail").GetString());
                if (number is 1017 or 1018 or 1019)
                {
                    errorContexts++;
                    contextComplete &= json.RootElement.GetProperty("Level").GetString() == "Error";
                    string[] required = number switch
                    {
                        1017 => ["IncidentId", "FailureStage", "FailureNumber", "FailureTarget", "RuntimeVersion", "WpfVersion", "NativeThreadId", "ThreadState", "SynchronizationContextType", "DispatcherShutdownFinished"],
                        1018 => ["IncidentId", "FailureStage", "FailureNumber", "DatabaseActiveCount", "ViewPageScopeIds", "ResizeGeneration", "ManagedBytes", "HighMemoryLoadThresholdBytes"],
                        _ => ["IncidentId", "FailureStage", "FailureNumber", "WindowHandle", "WindowLoaded", "MeasureValid", "ArrangeValid", "KeyboardFocusType", "MouseCaptureType", "ResizeDeferred", "DesktopContext"]
                    };
                    foreach (string field in required) contextComplete &= properties.TryGetProperty(field, out _);
                }
            }
        bool beforeUnwind = detail.ToString().Contains("PausedMeasureProof.MeasureOverride", StringComparison.Ordinal);
        bool frameworkThrow = detail.ToString().Contains("Dispatcher.WndProcHook", StringComparison.Ordinal);
        bool complete = originLength == detail.Length;
        bool passed = exit == 1 && closeRequests == 1 && origins == 1 && fatal >= 1 && beforeUnwind && frameworkThrow && complete && contextComplete && errorContexts == (fatal + origins) * 3 && failure is null;
        File.WriteAllText(Path.Combine(root, "paused53.json"), JsonSerializer.Serialize(new { Passed = passed, AppExit = exit, CloseRequests = closeRequests,
            Origins = origins, Fatal = fatal, OriginLength = originLength, RecoveredOriginLength = detail.Length, CompleteOriginRoundtrip = complete,
            InitiatingMeasureCallerCaptured = beforeUnwind, ActualFrameworkWndProcThrow = frameworkThrow,
            ErrorContextEvents = errorContexts, ErrorContextFieldsComplete = contextComplete, ExtraInformationDebugEvents = 0,
            OriginalIncidentReproduced = false, SyntheticNativeReentry = true, ForeignHandlesTouched = false, Failure = failure }));
        return passed ? 0 : 1;
    }
    private sealed class PausedMeasureProof(IntPtr target) : FrameworkElement
    {
        protected override Size MeasureOverride(Size available)
        {
            // Deliberately reproduce the framework condition, NOT a suspected production source fix.
            using (Dispatcher.DisableProcessing()) SendOwnDispatcherMessage(target, 0, IntPtr.Zero, IntPtr.Zero);
            return new Size(100, 100);
        }
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendOwnDispatcherMessage(IntPtr target, uint message, IntPtr wParam, IntPtr lParam);
}
