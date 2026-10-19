using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Browser.Contracts;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Browser.Wpf;

/// <summary>Адаптер браузера C# WPF, встраивающий один HWND Chromium во владении родителя без загрузки CEF в DocView.</summary>
/// <remarks>Document/form owner attaches this control then awaits ShowAsync on its Dispatcher; dispose there before
/// closing its window. Viewport/focus events coalesce through a capacity-one queue. All operations have owned tasks.
/// A supplied selection endpoint is borrowed: its draft/window owner must invalidate it on edits/close. This control
/// checks session correlation independently; neither page JSON nor browser state mutates a desktop draft directly.
/// Native airspace applies: WPF overlays cannot be drawn over the Chromium surface.</remarks>
public sealed class NativeBrowserView : HwndHost, IAsyncDisposable
{
    private readonly string hostExecutable;
    private readonly ILogger logger;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim navigationGate = new(1, 1);
    private readonly Channel<bool> updates = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly Task updateTask;
    private readonly TaskCompletionSource<IntPtr> parentReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // Protects the latest physical extent/focus intent and shared process/endpoint publication across UI and consumer.
    private readonly object sync = new();
    private OwnedBrowserProcess? process;
    private WebSelectionEndpoint? endpoint;
    private int wantedWidth = 1, wantedHeight = 1;
    private bool wantedFocus, wantedWait, disposed, browserReady;
    public void SetDesktopWait(bool waiting)
    {
        Dispatcher.VerifyAccess();
        lock (sync) { if (disposed || wantedWait == waiting) return; wantedWait = waiting; }
        updates.Writer.TryWrite(true);
    }
    private IntPtr parent;
    private Task? disposeTask;

    /// <summary>Сообщает безопасные состояния браузера в Dispatcher владельца; названия страниц, URI и возможности доступа исключены.</summary>
    public event EventHandler<BrowserNotice>? StateChanged;
    /// <summary>Необязательный запуск для сборки зависимостей и тестов; ввод страницы не может настроить этот делегат.</summary>
    public Action<Uri>? ExternalLinkLauncher { get; set; }
    public Task<int> WaitForExitAsync(CancellationToken token)
    {
        lock (sync) return (process ?? throw new InvalidOperationException("No attached browser.")).WaitForExitAsync(token);
    }
    /// <summary>Создаёт адаптер с явно настроенным локальным узлом и рабочим журналом.</summary>
    public NativeBrowserView(string hostExecutable, ILogger logger)
    {
        this.hostExecutable = Path.GetFullPath(hostExecutable); this.logger = logger; Focusable = true;
        Loaded += (_, _) => logger.LogInformation("Browser native view attached; parent {BrowserParentHandle}", parent.ToInt64());
        Unloaded += (_, _) => logger.LogInformation("Browser native view unloaded; parent {BrowserParentHandle}, disposing {BrowserDisposing}", parent.ToInt64(), disposed);
        updateTask = ConsumeUpdatesAsync();
    }

    /// <summary>Открывает одну разрешённую форму через новый принадлежащий владельцу узел; последовательные вызовы отменяются и завершаются через свой контроллер.</summary>
    /// <remarks>Must run on the Dispatcher after attachment. Caller owns the returned task/token. A new navigation
    /// replaces the previous host/profile/bootstrap; no stale JavaScript retains the new selection capability.</remarks>
    public async Task ShowAsync(Uri address, IReadOnlySet<string> origins, WebSelectionEndpoint? selectionEndpoint, CancellationToken token,
        BrowserLookupIntent? intent = null)
    {
        Dispatcher.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed, this);
        intent?.Validate();
        if (intent is not null && (selectionEndpoint is null || intent.Kind != selectionEndpoint.Session.Context.Kind.ToString().ToLowerInvariant() ||
            intent.Multiple != selectionEndpoint.Session.Context.Multiple)) throw new ArgumentException("Selector intent does not match its captured session.", nameof(intent));
        if (!BrowserOrigins.AllowsNavigation(address.AbsoluteUri, origins)) throw new BrowserProcessException("Адрес веб-формы не разрешён настройками.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        // One overall navigation budget includes bounded cold startup and its subsequent command, while close stays cancellable.
        linked.CancelAfter(TimeSpan.FromSeconds(65));
        await navigationGate.WaitAsync(linked.Token);
        OwnedBrowserProcess? created = null;
        try
        {
            IntPtr handle = await parentReady.Task.WaitAsync(linked.Token);
            OwnedBrowserProcess? previous;
            lock (sync) { previous = process; process = null; endpoint = null; browserReady = false; }
            if (previous is not null) await previous.DisposeAsync();
            created = new(hostExecutable, logger, (notice, ct) => PublishForAsync(created, notice, ct), SelectAsync,
                uri => (ExternalLinkLauncher ?? WindowsWebLinkLauncher59.Open)(uri));
            int width, height; lock (sync) { width = wantedWidth; height = wantedHeight; process = created; endpoint = selectionEndpoint; }
            var capturedOrigins = new HashSet<string>(origins, StringComparer.Ordinal) { BrowserOrigins.Origin(address) };
            await created.StartAsync(handle, width, height, capturedOrigins, linked.Token);
            BrowserBootstrap? bootstrap = selectionEndpoint is null ? null : new(selectionEndpoint.Session.Id,
                selectionEndpoint.CookieResponseOnly ? "" : selectionEndpoint.CallbackUri.AbsoluteUri,
                selectionEndpoint.Capability, selectionEndpoint.Origin, intent, selectionEndpoint.CookieResponseOnly);
            await created.NavigateAsync(address, bootstrap, linked.Token);
            lock (sync) { if (ReferenceEquals(process, created)) browserReady = true; }
            updates.Writer.TryWrite(true);
        }
        catch
        {
            if (created is not null) await created.DisposeAsync();
            lock (sync) { if (ReferenceEquals(process, created)) { process = null; endpoint = null; browserReady = false; } }
            throw;
        }
        finally { navigationGate.Release(); }
    }

    /// <summary>Создаёт только системную заглушку STATIC; процесс браузера асинхронно прикрепляет собственный дочерний HWND.</summary>
    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        parent = CreateWindowExW(0, "STATIC", null, 0x40000000 | 0x10000000 | 0x02000000,
            0, 0, 1, 1, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (parent == IntPtr.Zero) throw new InvalidOperationException("Cannot create browser parent.");
        CaptureViewport(false); parentReady.TrySetResult(parent); return new(this, parent);
    }

    /// <summary>Запросы курсора системного дочернего окна сохраняют общее владение занятостью диспетчера.</summary>
    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x20 && Mouse.OverrideCursor == Cursors.Wait)
        {
            SetCursor(LoadCursorW(IntPtr.Zero, new IntPtr(32514))); handled = true; return new IntPtr(1);
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }
    /// <summary>Аварийная защита срока жизни системного объекта; обычные владельцы ожидают DisposeAsync до удаления визуального элемента.</summary>
    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        logger.LogInformation("Browser parent destruction requested; parent {BrowserParentHandle}, disposing {BrowserDisposing}, reason {BrowserReason}", hwnd.Handle.ToInt64(), disposed, "WpfDestroyWindowCore");
        lock (sync) { process?.Abort(); }
        DestroyWindow(hwnd.Handle); parent = IntPtr.Zero;
    }
    /// <summary>Ставит последний размер видимой области в очередь вместо блокирующих межпроцессных системных вызовов изменения размера.</summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo) { base.OnRenderSizeChanged(sizeInfo); CaptureViewport(false); }
    /// <summary>Объединяет передачу клавиатурного фокуса с текущим размером; сам клавиатурный ввод направляется системному HWND Chromium.</summary>
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs args) { base.OnGotKeyboardFocus(args); CaptureViewport(true); }
    /// <summary>Навигация клавишей Tab в WPF должна явно передавать фокус встроенному системному процессу.</summary>
    protected override bool TabIntoCore(TraversalRequest request) { CaptureViewport(true); return true; }
    private void CaptureViewport(bool focus)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        lock (sync)
        {
            wantedWidth = Math.Clamp((int)Math.Ceiling(Math.Max(1, ActualWidth) * dpi.DpiScaleX), 1, 16384);
            wantedHeight = Math.Clamp((int)Math.Ceiling(Math.Max(1, ActualHeight) * dpi.DpiScaleY), 1, 16384);
            wantedFocus |= focus;
        }
        updates.Writer.TryWrite(true);
    }

    /// <summary>Обработчик очереди ёмкостью один сохраняет последние размер и фокус; таймер и отдельная задача каждого изменения размера не создаются.</summary>
    private async Task ConsumeUpdatesAsync()
    {
        OwnedBrowserProcess? appliedProcess = null; bool? appliedWait = null;
        try
        {
            await foreach (bool _ in updates.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                OwnedBrowserProcess? current; int width, height; bool focus, wait;
                lock (sync)
                {
                    current = browserReady ? process : null; width = wantedWidth; height = wantedHeight; focus = wantedFocus; wait = wantedWait;
                    if (current is not null) wantedFocus = false;
                }
                if (current is null) continue;
                try
                {
                    await current.ResizeAsync(width, height, lifetime.Token).ConfigureAwait(false);
                    if (!ReferenceEquals(appliedProcess, current)) { appliedProcess = current; appliedWait = null; }
                    if (appliedWait != wait) { await current.SetDesktopWaitAsync(wait, lifetime.Token).ConfigureAwait(false); appliedWait = wait; }
                    if (focus) await current.FocusAsync(lifetime.Token).ConfigureAwait(false);
                }
                catch (Exception error) when (!lifetime.IsCancellationRequested)
                {
                    logger.LogWarning("Browser viewport update failed: {ExceptionType}", error.GetType().Name);
                    await PublishForAsync(current, new(BrowserProtocol.Version, Guid.Empty, BrowserState.Failed, "ViewportFailure"), lifetime.Token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    private async ValueTask PublishForAsync(OwnedBrowserProcess? owner, BrowserNotice notice, CancellationToken token)
    {
        lock (sync) { if (!ReferenceEquals(owner, process) || disposed) return; }
        await Dispatcher.InvokeAsync(() =>
        {
            lock (sync) { if (!ReferenceEquals(owner, process) || disposed) return; }
            StateChanged?.Invoke(this, notice);
        }, System.Windows.Threading.DispatcherPriority.DataBind, token).Task.ConfigureAwait(false);
    }
    /// <summary>Передаёт предложение основного фрейма, зафиксированное CefSharp, тому же сеансу приложения, который использует HTTP.</summary>
    private async Task<EmbeddedSelectionReply> SelectAsync(EmbeddedSelectionProposal proposal, CancellationToken token)
    {
        WebSelectionEndpoint? current; lock (sync) current = endpoint;
        if (current is null || current.Session.Id != proposal.SessionId)
            return new(proposal.MessageId, proposal.SessionId, "cancelled", "session-closed");
        var reply = await current.SubmitEmbeddedAsync(proposal.SessionId, proposal.Origin, proposal.Capability,
            proposal.Kind == "person" ? LookupKind.Person : LookupKind.Employee, proposal.Ids, proposal.Action == "cancel", token).ConfigureAwait(false);
        return new(proposal.MessageId, proposal.SessionId, reply.State.ToString().ToLowerInvariant(), reply.ErrorCode);
    }

    /// <summary>Дожидается переходов, системных обновлений и завершения браузера до уничтожения системного HWND элемента.</summary>
    public ValueTask DisposeAsync()
    {
        Dispatcher.VerifyAccess(); return new(disposeTask ??= DisposeCoreAsync());
    }
    private async Task DisposeCoreAsync()
    {
        logger.LogInformation("Browser native view dispose requested; parent {BrowserParentHandle}, reason {BrowserReason}", parent.ToInt64(), "NativeBrowserViewOwnerDispose");
        disposed = true; lifetime.Cancel(); updates.Writer.TryComplete(); parentReady.TrySetCanceled(lifetime.Token);
        await navigationGate.WaitAsync();
        try
        {
            OwnedBrowserProcess? current; lock (sync) { current = process; process = null; endpoint = null; browserReady = false; }
            if (current is not null) await current.DisposeAsync();
            await updateTask; base.Dispose(); StateChanged = null;
        }
        finally { navigationGate.Release(); }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint exStyle, string className, string? name, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool DestroyWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
}
