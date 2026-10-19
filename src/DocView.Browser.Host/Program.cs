using System.IO;
using System.Threading.Channels;
using System.Windows;
using CefSharp;
using CefSharp.Wpf.HwndHost;
using DocView.Browser.Contracts;

namespace DocView.Browser.Host;

/// <summary>Управляемая точка входа узла браузера; не принимает БД, рабочий URL и произвольный сценарий.</summary>
/// <remarks>Only this isolated STA initializes/shuts down CEF. Parent deadlines/job terminate native stalls.
/// RunAsync owns input/output tasks and observes failures before stopping the dispatcher. No UI error dialogs.</remarks>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1 || args[0] != "--stdio") return 2;
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        ConfigurePrivateSubprocessRuntime();
        CefSharpSettings.ShutdownOnExit = false;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var state = new HostLifetime();
        app.Startup += (_, _) => state.Run = RunAsync(app, state);
        try { app.Run(); return state.ExitCode; }
        catch { return 1; }
        finally { if (Cef.IsInitialized == true) Cef.Shutdown(); }
    }

    /// <summary>Позволяет упакованному приложению запуска CEF наследовать ту же частную среду выполнения, которую выбрало наше приложение запуска.</summary>
    /// <remarks>Only the current browser-host process environment changes. Ordinary builds keep system discovery.
    /// The runtime marker is distributed with our stand package; paths are never accepted over IPC or logged.</remarks>
    private static void ConfigurePrivateSubprocessRuntime()
    {
        string runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var frameworkVersion = new DirectoryInfo(runtime);
        string? root = frameworkVersion.Parent?.Parent?.Parent?.FullName;
        if (root is null || !File.Exists(Path.Combine(root, "docview-private-runtime.json"))) return;
        Environment.SetEnvironmentVariable("DOTNET_ROOT", root);
        Environment.SetEnvironmentVariable("DOTNET_ROOT_X64", root);
    }

    /// <summary>Обрабатывает не более одной команды одновременно; переполнение очереди и неверная межпроцессная передача завершают узел.</summary>
    private static async Task RunAsync(System.Windows.Application app, HostLifetime state)
    {
        using var lifetime = new CancellationTokenSource();
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        var notices = Channel.CreateBounded<BrowserNotice>(new BoundedChannelOptions(32)
        { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });
        int queuedDiagnostics = 0, droppedDiagnostics = 0;
        Task writer = WriteAsync(output, notices.Reader, lifetime, () => Interlocked.Decrement(ref queuedDiagnostics));
        BrowserOwnerWindow? window = null;
        void Publish(BrowserNotice notice)
        {
            if (notice.Diagnostic is not null)
            {
                if (Interlocked.Increment(ref queuedDiagnostics) > 8)
                { Interlocked.Decrement(ref queuedDiagnostics); Interlocked.Increment(ref droppedDiagnostics); return; }
                if (!notices.Writer.TryWrite(notice)) { Interlocked.Decrement(ref queuedDiagnostics); Interlocked.Increment(ref droppedDiagnostics); }
                return;
            }
            if (!notices.Writer.TryWrite(notice)) lifetime.Cancel();
        }
        try
        {
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(40));
            var open = await BrowserProtocol.ReadAsync<BrowserCommand>(input, startup.Token)
                ?? throw new InvalidDataException("Missing browser owner.");
            open.Validate(); if (open.Kind != BrowserCommandKind.Open) throw new InvalidDataException("Missing browser owner.");
            BrowserOwnerWindow.ValidateOwner(open);
            Publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Starting, "RuntimeInitialization"));
            string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DocView", "Browser", $"host-{open.Id:N}");
            var settings = new CefSettings
            {
                RootCachePath = profile,
                LogSeverity = LogSeverity.Disable,
                PersistSessionCookies = false
            };
            settings.CefCommandLineArgs.Add("renderer-process-limit", "4");
            settings.CefCommandLineArgs.Add("disable-background-networking");
            if (!Cef.Initialize(settings, performDependencyCheck: true, browserProcessHandler: null))
                throw new InvalidOperationException("Browser initialization failed.");
            Publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Starting, "RuntimeInitialized"));
            window = new BrowserOwnerWindow(open, Publish); window.Show();
            Publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Starting, "WindowAttached"));
            while (!lifetime.IsCancellationRequested)
            {
                var command = await BrowserProtocol.ReadAsync<BrowserCommand>(input, lifetime.Token);
                if (command is null) break;
                command.Validate();
                if (command.Kind == BrowserCommandKind.Close)
                { Publish(new(BrowserProtocol.Version, command.Id, BrowserState.Closed)); break; }
                window.Apply(command);
            }
            state.ExitCode = 0;
        }
        catch (Exception error) when (error is not StackOverflowException and not OutOfMemoryException)
        {
            Console.Error.WriteLine($"BrowserHost command loop: {error.GetType().FullName}; HResult={error.HResult:X8}; {error.Message[..Math.Min(error.Message.Length,2048)]}");
            state.ExitCode = 1; string code = "HostFailure_" + error.GetType().Name;
            code = new string(code.Where(x => char.IsAsciiLetterOrDigit(x) || x == '_').Take(64).ToArray());
            Publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Failed, code));
        }
        finally
        {
            // Освобождение собственного механизма может зависнуть, но затронет только процесс, принадлежащий родителю.
            window?.DisposeBrowser(); window?.Close(); notices.Writer.TryComplete();
            try { await writer; } catch { state.ExitCode = 1; }
            if (droppedDiagnostics > 0) Console.Error.WriteLine("DroppedBrowserDiagnostics=" + droppedDiagnostics);
            lifetime.Cancel(); app.Shutdown(state.ExitCode);
        }
    }

    /// <summary>Единственный владелец stdout с пятисекундной записью; перегрузка отправителей прерывает узел, а не теряет подтверждения.</summary>
    private static async Task WriteAsync(Stream output, ChannelReader<BrowserNotice> notices, CancellationTokenSource lifetime, Action diagnosticRead)
    {
        try
        {
            await foreach (var notice in notices.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                if (notice.Diagnostic is not null) diagnosticRead();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                await BrowserProtocol.WriteAsync(output, notice, deadline.Token).ConfigureAwait(false);
            }
        }
        catch { lifetime.Cancel(); throw; }
    }

    /// <summary>Владеет асинхронным циклом команд до остановки диспетчера WPF; ни одна задача не остаётся вне владения узла.</summary>
    private sealed class HostLifetime { internal Task? Run; internal int ExitCode = 1; }
}
