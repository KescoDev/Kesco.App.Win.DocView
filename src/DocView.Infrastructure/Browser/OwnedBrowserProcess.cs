using System.Diagnostics;
using System.Threading.Channels;
using DocView.Browser.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Безопасная пользовательская ошибка браузера, намеренно исключающая URI страницы, возможность доступа и системную диагностику.</summary>
public sealed class BrowserProcessException(string message) : Exception(message);

/// <summary>Владеет одним системным процессом Chromium и его ограниченным обработчиком протокола и состояния; переносимый предметный код на него не ссылается.</summary>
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
    private readonly Action<Uri> externalLinkLauncher;
    private readonly HashSet<Guid> externalLinks = [];
    private readonly Queue<Guid> externalLinkOrder = [];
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
    private readonly Guid browserSessionId = Guid.NewGuid();
    private Guid navigationId;
    private TaskCompletionSource<BrowserNotice>? documentLoaded;
    private string? abortReason;
    private bool closeRequested;
    private Task<int>? exitObservation;
    public Task<int> WaitForExitAsync(CancellationToken token) =>
        (exitObservation ?? throw new InvalidOperationException("Browser has not started.")).WaitAsync(token);
    private bool slotHeld, closing;

    /// <summary>Задаёт локальный исполняемый файл браузера и управляемые асинхронные обработчики; ввод страницы нельзя передавать как путь запуска.</summary>
    public OwnedBrowserProcess(string executable, ILogger logger,
        Func<BrowserNotice, CancellationToken, ValueTask> stateChanged,
        Func<EmbeddedSelectionProposal, CancellationToken, Task<EmbeddedSelectionReply>> selection, Action<Uri>? externalLinkLauncher = null)
    { this.executable = Path.GetFullPath(executable); this.logger = logger; this.stateChanged = stateChanged; this.selection = selection;
        this.externalLinkLauncher = externalLinkLauncher ?? WindowsWebLinkLauncher59.Open; }

    /// <summary>Однократно запускает и прикрепляет процесс. Задача и токен принадлежат вызывающей стороне; повторные вызовы разделяют инициализацию.</summary>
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
        // Холодная инициализация неуправляемого CEF на стенде заняла 18.4 секунды; сохраняем конечный срок запуска с запасом.
        deadline.CancelAfter(TimeSpan.FromSeconds(40));
        logger.LogInformation("Browser initialization started");
        try
        {
            var open = new BrowserCommand(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Open,
                parentHandle.ToInt64(), Environment.ProcessId, width, height, origins.ToArray()); open.Validate();
            profileId = open.Id;
            await HostSlots.WaitAsync(deadline.Token).ConfigureAwait(false); slotHeld = true;
            // Создание процесса и доступ к зависимостям выполняются вне Dispatcher рабочего стола; узел размещения ожидает первую команду.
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

    /// <summary>Загружает доверенную форму; данные страницы и начальной настройки передаются только по унаследованным закрытым каналам, не аргументами и журналом.</summary>
    public async Task NavigateAsync(Uri address, BrowserBootstrap? bootstrap, CancellationToken token)
    {
        var command = new BrowserCommand(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Navigate, Address: address.AbsoluteUri, Bootstrap: bootstrap);
        var completion = new TaskCompletionSource<BrowserNotice>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (sync) { navigationId = command.Id; documentLoaded = completion; }
        using var loadDeadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        loadDeadline.CancelAfter(TimeSpan.FromSeconds(40));
        var elapsed = Stopwatch.StartNew();
        LogLifecycle("NavigationStart", command.Id, address.AbsoluteUri);
        try
        {
            // Срок команды измеряет приём узлом размещения, а не задержку удалённого документа или сети.
            await SendAsync(command, token).ConfigureAwait(false);
            var result = await completion.Task.WaitAsync(loadDeadline.Token).ConfigureAwait(false);
            if (result.State != BrowserState.Loaded) throw new BrowserProcessException("Не удалось загрузить основную страницу электронной формы.");
            LogLifecycle("NavigationEnd", command.Id, "Loaded", elapsed.ElapsedMilliseconds);
        }
        catch (Exception error)
        {
            string reason = token.IsCancellationRequested ? "CallerCancellation" : lifetime.IsCancellationRequested ? abortReason ?? "TransportFailure" :
                loadDeadline.IsCancellationRequested ? "MainDocumentDeadline40s" : "NavigationFailure";
            LogLifecycle("NavigationEnd", command.Id, reason + ": " + error.Message, elapsed.ElapsedMilliseconds);
            Abort(reason);
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            throw;
        }
        finally { lock (sync) { if (ReferenceEquals(documentLoaded, completion)) documentLoaded = null; } }
    }
    /// <summary>Применяет объединённое обновление физической видимой области; до этой границы вызывающая сторона упорядочивает или объединяет изменения размеров.</summary>
    public Task ResizeAsync(int width, int height, CancellationToken token) =>
        SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Resize, Width: width, Height: height), token);
    /// <summary>Передаёт клавиатурный фокус подтверждаемой командой процесса без синхронного ожидания межпроцессного интерфейса.</summary>
    public Task FocusAsync(CancellationToken token) => SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.Focus), token);
    public Task SetDesktopWaitAsync(bool waiting, CancellationToken token) => SendAsync(new(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.DesktopCursor, DesktopWaiting: waiting), token);

    /// <summary>Только один запрос ожидает подтверждения; отмена изолирует неполный пакет вместо повторного использования.</summary>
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
            Abort(token.IsCancellationRequested ? "CommandCallerCancellation" : deadline.IsCancellationRequested ? "CommandDeadline" : "CommandFailure"); logger.LogWarning("Browser command {Command} failed: {ExceptionType}, elapsed {ElapsedMs} ms",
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

    /// <summary>Читает подтверждения независимо от обработчиков состояния и выбора, отклоняя неверные и несвязанные ответы.</summary>
    private async Task ReadAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var notice = await BrowserProtocol.ReadAsync<BrowserNotice>(process!.StandardOutput.BaseStream, lifetime.Token).ConfigureAwait(false);
                if (notice is null) throw new EndOfStreamException(); notice.Validate();
                if (notice.ExternalLink is not null)
                {
                    if (!notices.Writer.TryWrite(notice)) throw new InvalidDataException("Browser event queue is full.");
                    continue;
                }
                if (notice.Diagnostic is { } diagnostic)
                {
                    logger.LogInformation("Browser diagnostic {BrowserEvent}; session {BrowserSessionId}, navigation {NavigationId}, app {AppProcessId}, host {BrowserProcessId}; address {BrowserAddress}, main {MainFrame}, reason {BrowserReason}, status {HttpStatus}, native {NativeErrorCode}, line {ScriptLine}, column {ScriptColumn}, mode {DocumentMode}, compatibility {CompatMode}, availability {Availability}",
                        diagnostic.Event, browserSessionId, diagnostic.NavigationId, Environment.ProcessId, process.Id,
                        diagnostic.Address, diagnostic.MainFrame, diagnostic.Reason, diagnostic.Status is >= 100 and <= 599 ? diagnostic.Status : null,
                        diagnostic.Status is not null and not (>= 100 and <= 599) ? diagnostic.Status : null, diagnostic.Line,
                        diagnostic.Column, diagnostic.DocumentMode, diagnostic.CompatMode, diagnostic.Availability);
                    continue;
                }
                lock (sync)
                {
                    if (notice.NavigationId == navigationId && notice.State is BrowserState.Loaded or BrowserState.Failed or BrowserState.Blocked)
                        documentLoaded?.TrySetResult(notice);
                }
                // В диагностике только проверенные состояние и код; начальные данные, URI, предложения и полномочия не журналируются.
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
                if (closeRequested && error is EndOfStreamException) { LogLifecycle("ExpectedEof", navigationId, "ParentClose"); return; }
                logger.LogError(error, "Browser transport stopped unexpectedly; session {BrowserSessionId}, navigation {NavigationId}, app {AppProcessId}, host {BrowserProcessId}; reason {BrowserReason}",
                    browserSessionId, navigationId, Environment.ProcessId, process?.Id, error.Message);
                lock (sync) { pending?.TrySetResult(new(BrowserProtocol.Version, pendingId, BrowserState.Failed, "TransportFailure")); }
                notices.Writer.TryWrite(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Failed, "TransportFailure"));
                Abort("UnexpectedTransportFailure");
            }
        }
        finally { notices.Writer.TryComplete(); }
    }

    /// <summary>Последовательный ограниченный обработчик выбора и состояния; проверка и ответы используют те же конечную точку и сеанс, что HTTP.</summary>
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var notice in notices.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                if (notice.ExternalLink is { } link)
                {
                    if (!externalLinks.Add(link.Id)) continue;
                    externalLinkOrder.Enqueue(link.Id);
                    if (externalLinkOrder.Count > 256) externalLinks.Remove(externalLinkOrder.Dequeue());
                    try { externalLinkLauncher(link.Validate()); logger.LogInformation("User web link dispatched through Windows association; intent {LinkIntentId}", link.Id); }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
                    { logger.LogWarning("User web link launch failed; intent {LinkIntentId}, type {ExceptionType}", link.Id, error.GetType().Name); }
                    continue;
                }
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

    /// <summary>Создаёт только настроенный локальный процесс с минимальным окружением ОС, исключающим все учётные данные БД.</summary>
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
        try
        {
            var version = FileVersionInfo.GetVersionInfo(executable);
            using var file = File.OpenRead(executable);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
            logger.LogInformation("Browser runtime identity; session {BrowserSessionId}, host {BrowserProcessId}, executable {BrowserExecutable}, version {BrowserVersion}, sha256 {BrowserSha256}, contracts {BrowserContractsVersion}, protocol {BrowserProtocolVersion}",
                browserSessionId, process.Id, executable, version.FileVersion, hash, typeof(BrowserProtocol).Assembly.ManifestModule.ModuleVersionId, BrowserProtocol.Version);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { logger.LogWarning("Browser runtime identity unavailable: {ExceptionType}", error.GetType().Name); }
        exitObservation = ObserveProcessExitAsync(process);
        logger.LogInformation("Browser process launched: {ProcessId}, elapsed {ElapsedMs} ms", process.Id, elapsed.ElapsedMilliseconds);
        try { job = new BrowserProcessJob(process); }
        catch { try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } throw; }
    }
    private async Task<int> ObserveProcessExitAsync(Process owned)
    {
        var started = owned.StartTime.ToUniversalTime(); int id = owned.Id;
        await owned.WaitForExitAsync().ConfigureAwait(false);
        int code = owned.ExitCode;
        logger.Log(closeRequested || lifetime.IsCancellationRequested ? LogLevel.Information : LogLevel.Error,
            "Browser process exit; session {BrowserSessionId}, navigation {NavigationId}, app {AppProcessId}, host {BrowserProcessId}, start {BrowserStartTime}, code {BrowserExitCode}, requested {CloseRequested}, abort {BrowserReason}",
            browserSessionId, navigationId, Environment.ProcessId, id, started, code, closeRequested, abortReason);
        return code;
    }
    private async Task DrainStderrAsync()
    {
        // Непрерывно вычитываем даже после исчерпания лимита захвата. Не используем ReadLine для неограниченного неуправляемого текста.
        char[] buffer = new char[1024]; long total = 0, captured = 0;
        try
        {
            int read;
            while ((read = await process!.StandardError.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false)) != 0)
            {
                total += read; int take = (int)Math.Min(read, Math.Max(0, 16384 - captured));
                if (take > 0)
                {
                    logger.LogWarning("Browser native stderr; session {BrowserSessionId}, navigation {NavigationId}, host {BrowserProcessId}, text {BrowserStderr}",
                        browserSessionId, navigationId, process.Id, new string(buffer, 0, take));
                    captured += take;
                }
            }
        }
        catch (Exception error) when (lifetime.IsCancellationRequested || error is IOException or ObjectDisposedException) { }
        finally { LogLifecycle("StderrDrain", navigationId, $"Captured={captured};Discarded={total - captured}"); }
    }

    /// <summary>Немедленно подаёт отмену и закрывает только собственное задание; безопасно вызывать до уничтожения родительского HWND.</summary>
    public void Abort() => Abort("OwnerAbort");
    private void Abort(string reason)
    {
        if (Interlocked.CompareExchange(ref abortReason, reason, null) is null) LogLifecycle("Abort", navigationId, reason);
        lifetime.Cancel(); Interlocked.Exchange(ref job, null)?.Dispose();
    }
    private void LogLifecycle(string action, Guid navigation, string? reason, long? elapsed = null) =>
        logger.LogInformation("Browser lifecycle {BrowserEvent}; session {BrowserSessionId}, navigation {NavigationId}, app {AppProcessId}, host {BrowserProcessId}, reason {BrowserReason}, elapsed {ElapsedMs}",
            action, browserSessionId, navigation, Environment.ProcessId, process?.Id, BrowserDiagnostic.Bound(reason, 4096), elapsed);

    /// <summary>Разделяет единственную наблюдаемую задачу завершения; вызывающие стороны ожидают её до уничтожения системного родительского представления.</summary>
    public ValueTask DisposeAsync()
    {
        lock (sync) { closing = true; return new(disposeTask ??= Task.Run(DisposeCoreAsync)); }
    }
    private async Task DisposeCoreAsync()
    {
        closeRequested = true; LogLifecycle("Dispose", navigationId, "OwnerDispose");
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
        // Инициализация может совпасть с отменой до публикации задания; закрываем и это поздно созданное задание.
        Interlocked.Exchange(ref job, null)?.Dispose();
        if (process is { } owned)
        {
            try
            {
                if (!owned.HasExited) owned.Kill(entireProcessTree: true);
                await owned.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                LogLifecycle("ProcessExit", navigationId, $"Code={owned.ExitCode};Requested={closeRequested};Abort={abortReason};Started={owned.StartTime.ToUniversalTime():O}");
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
            { logger.LogWarning("Browser cleanup failed: {ExceptionType}", error.GetType().Name); }
        }
        notices.Writer.TryComplete();
        foreach (var task in new Task?[] { readerTask, consumerTask, stderrTask, exitObservation }) if (task is not null) try { await task.ConfigureAwait(false); } catch { }
        if (process is { } drained) { drained.StandardInput.Dispose(); drained.StandardOutput.Dispose(); drained.StandardError.Dispose(); }
        process?.Dispose(); process = null; if (slotHeld) { slotHeld = false; HostSlots.Release(); }
        CleanupProfile();
        logger.LogDebug("Owned browser resources released");
    }

    /// <summary>Удаляет только временный профиль этого процесса после его выхода; заблокированный остаток явно сообщается.</summary>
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
