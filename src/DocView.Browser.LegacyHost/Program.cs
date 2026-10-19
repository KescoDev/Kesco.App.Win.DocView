using System.Threading.Channels;
using DocView.Browser.Contracts;

namespace DocView.Browser.LegacyHost;

/// <summary>Временный узел совместимости Windows; COM существует только в STA этого процесса.</summary>
/// <remarks>Inherited private stdio reuses protocol v1 and the parent's existing job/deadlines. No page data enters
/// argv or logs. Navigation remains explicitly blocked until the independent resource-boundary gate is established.
/// This reviewed scaffold can be removed without changing Application/Domain or selector transports.</remarks>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is not ["--stdio"]) return 2;
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        AppDomain.CurrentDomain.FirstChanceException += LegacySecurityObservation60.OnFirstChance;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception error) LegacyHostFatal59.Record("UnhandledException", error);
        };
        TaskScheduler.UnobservedTaskException += (_, args) => LegacyHostFatal59.Record("UnobservedTask", args.Exception);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var dispatcher = new Control();
        dispatcher.CreateControl();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        int exit = 1;
        Task? run = null;
        EventHandler? initialize = null;
        initialize = (_, _) =>
        {
            Application.Idle -= initialize;
            run = RunAsync(result => { exit = result; Application.ExitThread(); });
        };
        Application.Idle += initialize;
        try { Application.Run(); return run?.IsCompleted == true ? exit : 1; }
        catch (Exception error) { ReportFailure("MessageLoop", error); return 1; }
        finally { Application.Idle -= initialize; }
    }

    /// <summary>Владеет одним системным дочерним окном и ограниченной передачей ввода-вывода, включая завершение входа при запуске и неверные пакеты.</summary>
    private static async Task RunAsync(Action<int> finish)
    {
        using var lifetime = new CancellationTokenSource();
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        var notices = Channel.CreateBounded<BrowserNotice>(new BoundedChannelOptions(32)
        { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });
        int queuedDiagnostics = 0, droppedDiagnostics = 0;
        Task writer = WriteAsync(output, notices.Reader, lifetime, () => Interlocked.Decrement(ref queuedDiagnostics));
        LegacyOwnerWindow? window = null;
        nint previousDpiContext = 0;
        int exit = 1;
        void Publish(BrowserNotice notice)
        {
            if (notice.Diagnostic is not null)
            {
                if (Interlocked.Increment(ref queuedDiagnostics) > 8)
                { Interlocked.Decrement(ref queuedDiagnostics); Interlocked.Increment(ref droppedDiagnostics); return; }
                if (!notices.Writer.TryWrite(notice)) { Interlocked.Decrement(ref queuedDiagnostics); Interlocked.Increment(ref droppedDiagnostics); }
                return;
            }
            if (!notices.Writer.TryWrite(notice)) { Console.Error.WriteLine("AcknowledgementQueueOverflow"); lifetime.Cancel(); }
        }
        void OwnerClosed(object? sender, FormClosedEventArgs args)
        { Console.Error.WriteLine("Legacy owner closed: " + args.CloseReason); lifetime.Cancel(); }
        try
        {
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(40));
            var open = await BrowserProtocol.ReadAsync<BrowserCommand>(input, startup.Token)
                ?? throw new InvalidDataException("Missing browser owner.");
            open.Validate();
            if (open.Kind != BrowserCommandKind.Open) throw new InvalidDataException("Missing legacy Open.");
            if (open.Bootstrap is not null || open.SelectionReply is not null)
            {
                Publish(new(BrowserProtocol.Version, open.Id, BrowserState.Blocked, "LegacySelectionUnsupported"));
                exit = 0;
                return;
            }
            previousDpiContext = LegacyOwnerWindow.EnterOwnerDpi(open);
            window = new LegacyOwnerWindow(open, Publish);
            window.FormClosed += OwnerClosed;
            window.Show();
            window.VerifyAttachment();
            await window.InitializeAsync(startup.Token);
            Publish(new(BrowserProtocol.Version, open.Id, BrowserState.Ready));
            while (!lifetime.IsCancellationRequested)
            {
                var command = await BrowserProtocol.ReadAsync<BrowserCommand>(input, lifetime.Token);
                if (command is null) break;
                command.Validate();
                if (command.Kind == BrowserCommandKind.Close)
                { Publish(new(BrowserProtocol.Version, command.Id, BrowserState.Closed)); break; }
                Publish(window.Apply(command));
            }
            exit = 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            ReportFailure("CommandLoop", error);
            string code = "LegacyHostFailure_" + error.GetType().Name;
            Publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Failed, code[..Math.Min(code.Length, 64)]));
        }
        finally
        {
            if (window is not null) { window.FormClosed -= OwnerClosed; window.Dispose(); }
            if (previousDpiContext != 0) LegacyOwnerWindow.RestoreDpi(previousDpiContext);
            notices.Writer.TryComplete();
            try { await writer; } catch { exit = 1; }
            if (droppedDiagnostics > 0) Console.Error.WriteLine("DroppedBrowserDiagnostics=" + droppedDiagnostics);
            lifetime.Cancel();
            finish(exit);
        }
    }
    private static void ReportFailure(string stage, Exception error) => LegacyHostFatal59.Record(stage, error);

    /// <summary>Единственный писатель stdout; заблокированные каналы и переполнение очереди не оставляют скрытый процесс без срока.</summary>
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
}
