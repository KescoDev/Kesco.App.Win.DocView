using System.Diagnostics;
using System.Threading.Channels;
using DocView.Browser.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Safe user-facing browser failure, deliberately excluding page URI, capability and native diagnostics.</summary>
public sealed class BrowserProcessException(string message) : Exception(message);

/// <summary>Owns a single native Chromium host and its bounded IPC/state consumer; portable business code never references it.</summary>
/// <remarks>Created by the desktop browser adapter, disposed by its owning view. At most four hosts globally.
/// One acknowledged command, one pipe writer and one bounded 32-event consumer. The reader remains independent of
/// Application selection validation, preventing reply/ack deadlock. Native-cold startup has a forty-second deadline,
/// subsequent commands twenty seconds; validated progress codes identify the startup phase without exposing page data.
/// cancellation invalidates the entire partial transport. Cleanup kills only this owned job/tree and observes tasks.</remarks>
public sealed class OwnedBrowserProcess : IAsyncDisposable
{
    private static readonly SemaphoreSlim HostSlots = new(4, 4);
    private readonly string executable;
    private readonly ILogger logger;
    private readonly Func<BrowserNotice, CancellationToken, ValueTask> stateChanged;
    private readonly Func<EmbeddedSelectionProposal, CancellationToken, Task<EmbeddedSelectionReply>> selection;
    private readonly CancellationTokenSource lifetime = new();
    // Command serialization protects the single pending acknowledgement; writer serialization also covers selection replies.
    private readonly SemaphoreSlim commandGate = new(1, 1), writerGate = new(1, 1);
    private readonly Channel<BrowserNotice> notices = Channel.CreateBounded<BrowserNotice>(new BoundedChannelOptions(32)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    // Protects lifecycle publication and pending command correlation; cancellation is always signalled outside this lock.
    private readonly object sync = new();
    private Process? process;
    private BrowserProcessJob? job;
    private Task? startTask, disposeTask, readerTask, consumerTask, stderrTask;
    private TaskCompletionSource<BrowserNotice>? pending;
    private Guid pendingId;
    private Guid profileId;
    private bool slotHeld, closing;

    /// <summary>Supplies the local host executable and owned asynchronous callbacks; never pass page input as an executable path.</summary>
    public OwnedBrowserProcess(string executable, ILogger logger,
        Func<BrowserNotice, CancellationToken, ValueTask> stateChanged,
        Func<EmbeddedSelectionProposal, CancellationToken, Task<EmbeddedSelectionReply>> selection)
    { this.executable = Path.GetFullPath(executable); this.logger = logger; this.stateChanged = stateChanged; this.selection = selection; }

    /// <summary>Starts and attaches the host once. Caller owns this task and its token; repeated calls share initialization.</summary>
    public Task StartAsync(IntPtr parentHandle, int width, int height, IReadOnlySet<string> origins, CancellationToken token)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            return startTask ??= StartCoreAsync(parentHandle, width, height, origins, token);
        }
    }
    private async Task StartCoreAsync(IntPtr parentHandle, int width, int height, IReadOnlySet<string> origins, CancellationToken token)
    {
        var operation = Guid.NewGuid(); var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object> { { "OperationId", operation }, { "Operation", "BrowserStart" } });
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        // Native-cold CEF initialization measured 18.4 seconds on the stand; preserve finite startup with headroom.
        deadline.CancelAfter(TimeSpan.FromSeconds(40));
        logger.LogInformation("Browser initialization started");
        try
        {
            var open = new BrowserCommand(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Open,
                parentHandle.ToInt64(), Environment.ProcessId, width, height, origins.ToArray()); open.Validate();
            profileId = open.Id;
            await HostSlots.WaitAsync(deadline.Token).ConfigureAwait(false); slotHeld = true;
            // Process creation/dependency access stays off the desktop Dispatcher; the host waits for its first command.
            await Task.Run(StartProcess, CancellationToken.None).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            readerTask = ReadAsync(); consumerTask = ConsumeAsync(); stderrTask = DrainStderrAsync();
            await SendAsync(open, deadline.Token).ConfigureAwait(false);
            logger.LogInformation("Browser initialized: process {ProcessId}, elapsed {ElapsedMs} ms", process!.Id, watch.ElapsedMilliseconds);
        }
        catch (Exception error)
        {
            Abort(); logger.LogWarning("Browser initialization failed: {ExceptionType}, elapsed {ElapsedMs} ms", error.GetType().Name, watch.ElapsedMilliseconds);
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            throw new BrowserProcessException("Не удалось запустить встроенный браузер. Проверьте установленный runtime.");
        }
    }

    /// <summary>Loads a trusted form; page/bootstrap data travel only through inherited private pipes, not arguments/logs.</summary>
    public Task NavigateAsync(Uri address, BrowserBootstrap? bootstrap, CancellationToken token) =>
        SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Navigate, Address: address.AbsoluteUri, Bootstrap: bootstrap), token);
    /// <summary>Applies a coalesced physical viewport update; callers serialize or coalesce size events before this boundary.</summary>
    public Task ResizeAsync(int width, int height, CancellationToken token) =>
        SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Resize, Width: width, Height: height), token);
    /// <summary>Transfers keyboard focus using an acknowledged host command, without a synchronous cross-process UI wait.</summary>
    public Task FocusAsync(CancellationToken token) => SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Focus), token);

    /// <summary>Only one request may await an acknowledgement; cancellation quarantines rather than reusing a partial frame.</summary>
    private async Task SendAsync(BrowserCommand command, CancellationToken token)
    {
        command.Validate(); var watch = Stopwatch.StartNew(); bool acquired = false;
        using var scope = logger.BeginScope(new Dictionary<string, object> { { "OperationId", command.Id }, { "Operation", "BrowserCommand" } });
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(command.Kind == BrowserCommandKind.Open ? 40 : 20));
        try
        {
            await commandGate.WaitAsync(deadline.Token).ConfigureAwait(false); acquired = true;
            var completion = new TaskCompletionSource<BrowserNotice>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (sync) { pending = completion; pendingId = command.Id; }
            await WriteAsync(command, deadline.Token).ConfigureAwait(false);
            var reply = await completion.Task.WaitAsync(deadline.Token).ConfigureAwait(false);
            if (reply.State is BrowserState.Failed or BrowserState.Blocked)
                throw new BrowserProcessException("Веб-страница недоступна или её открытие запрещено настройками.");
            logger.LogDebug("Browser command {Command} completed in {ElapsedMs} ms", command.Kind, watch.ElapsedMilliseconds);
        }
        catch (Exception error)
        {
            Abort(); logger.LogWarning("Browser command {Command} failed: {ExceptionType}, elapsed {ElapsedMs} ms",
                command.Kind, error.GetType().Name, watch.ElapsedMilliseconds);
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            if (error is BrowserProcessException) throw;
            throw new BrowserProcessException("Встроенный браузер не ответил. Повторите открытие формы.");
        }
        finally
        {
            if (acquired) { lock (sync) { pending = null; pendingId = Guid.Empty; } commandGate.Release(); }
        }
    }

    private async Task WriteAsync(BrowserCommand command, CancellationToken token)
    {
        await writerGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var owner = process ?? throw new BrowserProcessException("Встроенный браузер закрыт.");
            await BrowserProtocol.WriteAsync(owner.StandardInput.BaseStream, command, token).ConfigureAwait(false);
        }
        finally { writerGate.Release(); }
    }

    /// <summary>Reads acknowledgements independently of state/selection callbacks, rejecting malformed or uncorrelated replies.</summary>
    private async Task ReadAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var notice = await BrowserProtocol.ReadAsync<BrowserNotice>(process!.StandardOutput.BaseStream, lifetime.Token).ConfigureAwait(false);
                if (notice is null) throw new EndOfStreamException(); notice.Validate();
                // Only validated state/code are diagnostic; bootstrap, URI, proposals and capabilities never enter the log.
                if (notice.Selection is null)
                    logger.Log(notice.State is BrowserState.Starting or BrowserState.Loaded or BrowserState.Blocked or BrowserState.Failed ? LogLevel.Information : LogLevel.Debug,
                        "Browser host state {State}; code {Code}", notice.State, notice.Code);
                if (notice.CommandId != Guid.Empty)
                {
                    lock (sync)
                    {
                        if (pending is null || pendingId != notice.CommandId) throw new InvalidDataException("Uncorrelated browser acknowledgement.");
                        pending.TrySetResult(notice);
                    }
                }
                if (!notices.Writer.TryWrite(notice)) throw new InvalidDataException("Browser event queue is full.");
            }
        }
        catch (Exception error)
        {
            if (!lifetime.IsCancellationRequested)
            {
                logger.LogWarning("Browser transport stopped: {ExceptionType}", error.GetType().Name);
                lock (sync) { pending?.TrySetResult(new(BrowserProtocol.Version, pendingId, BrowserState.Failed, "TransportFailure")); }
                notices.Writer.TryWrite(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Failed, "TransportFailure"));
                Abort();
            }
        }
        finally { notices.Writer.TryComplete(); }
    }

    /// <summary>Serial bounded selection/state consumer; validation and replies use the same endpoint/session as HTTP.</summary>
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var notice in notices.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                if (notice.Selection is { } proposal)
                {
                    EmbeddedSelectionReply reply;
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(15));
                    try { reply = await selection(proposal, deadline.Token).ConfigureAwait(false); reply.Validate(); }
                    catch (Exception error) when (!lifetime.IsCancellationRequested)
                    {
                        logger.LogWarning("Embedded selection failed: {ExceptionType}", error.GetType().Name);
                        reply = new(proposal.MessageId, proposal.SessionId, "pending", "selection-failed");
                    }
                    await WriteAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.SelectionReply, SelectionReply: reply), deadline.Token).ConfigureAwait(false);
                }
                else await stateChanged(notice, lifetime.Token).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            if (!lifetime.IsCancellationRequested) { logger.LogWarning("Browser event consumer failed: {ExceptionType}", error.GetType().Name); Abort(); }
        }
    }

    /// <summary>Creates only the configured local host with a minimal OS environment, excluding every database credential.</summary>
    private void StartProcess()
    {
        var elapsed = Stopwatch.StartNew(); logger.LogInformation("Browser process launch started");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in new[]{"PATH","SystemRoot","WINDIR","TEMP","TMP","LOCALAPPDATA","APPDATA","USERPROFILE",
            "ProgramFiles","ProgramFiles(x86)","ProgramW6432","COMSPEC","SystemDrive","PROCESSOR_ARCHITECTURE"})
            if (start.Environment.TryGetValue(name, out string? value)) environment[name] = value;
        start.Environment.Clear(); foreach (var entry in environment) start.Environment[entry.Key] = entry.Value;
        start.ArgumentList.Add("--stdio");
        process = Process.Start(start) ?? throw new InvalidOperationException("Browser host did not start.");
        logger.LogInformation("Browser process launched: {ProcessId}, elapsed {ElapsedMs} ms", process.Id, elapsed.ElapsedMilliseconds);
        try { job = new BrowserProcessJob(process); }
        catch { try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } throw; }
    }
    private async Task DrainStderrAsync()
    {
        // Dependency diagnostics may contain page data: drain with a fixed buffer, never forward or retain their contents.
        byte[] buffer = new byte[1024];
        try { while (await process!.StandardError.BaseStream.ReadAsync(buffer, lifetime.Token).ConfigureAwait(false) != 0) { } }
        catch (Exception error) when (lifetime.IsCancellationRequested || error is IOException or ObjectDisposedException) { }
    }

    /// <summary>Signals cancellation and closes only the owned job immediately; safe to call before destroying the parent's HWND.</summary>
    public void Abort() { lifetime.Cancel(); Interlocked.Exchange(ref job, null)?.Dispose(); }

    /// <summary>Shares one observed teardown task; callers must await it before destroying their native parent view.</summary>
    public ValueTask DisposeAsync()
    {
        lock (sync) { closing = true; return new(disposeTask ??= Task.Run(DisposeCoreAsync)); }
    }
    private async Task DisposeCoreAsync()
    {
        if (startTask?.IsCompletedSuccessfully == true && process is not null && !lifetime.IsCancellationRequested)
        {
            using var closeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Close), closeDeadline.Token).ConfigureAwait(false);
                await process.WaitForExitAsync(closeDeadline.Token).ConfigureAwait(false);
            }
            catch { }
        }
        Abort();
        if (startTask is not null) try { await startTask.ConfigureAwait(false); } catch { }
        // Initialization can race cancellation before publishing the job; close that late-created job as well.
        Interlocked.Exchange(ref job, null)?.Dispose();
        if (process is { } owned)
        {
            try
            {
                if (!owned.HasExited) owned.Kill(entireProcessTree: true);
                await owned.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
            { logger.LogWarning("Browser cleanup failed: {ExceptionType}", error.GetType().Name); }
            finally { owned.StandardInput.Dispose(); owned.StandardOutput.Dispose(); owned.StandardError.Dispose(); }
        }
        notices.Writer.TryComplete();
        foreach (var task in new[] { readerTask, consumerTask, stderrTask }) if (task is not null) try { await task.ConfigureAwait(false); } catch { }
        process?.Dispose(); process = null; if (slotHeld) { slotHeld = false; HostSlots.Release(); }
        CleanupProfile();
        logger.LogDebug("Owned browser resources released");
    }

    /// <summary>Removes only this host's generated ephemeral profile after its process exit; a locked leftover is reported.</summary>
    private void CleanupProfile()
    {
        if (profileId == Guid.Empty) return;
        string root = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "Browser"));
        string target = Path.GetFullPath(Path.Combine(root, $"host-{profileId:N}"));
        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid owned browser profile.");
        try { if (Directory.Exists(target)) Directory.Delete(target, recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { logger.LogWarning("Owned browser profile cleanup deferred: {ExceptionType}", error.GetType().Name); }
    }
}
