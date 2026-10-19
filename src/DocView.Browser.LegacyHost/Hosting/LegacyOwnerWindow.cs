using System.Runtime.InteropServices;
using DocView.Browser.Contracts;

namespace DocView.Browser.LegacyHost;

/// <summary>Только STA узла создаёт, прикрепляет, изменяет размер и освобождает системный элемент WebBrowser.</summary>
/// <remarks>Native embedding scaffolding is not runtime acceptance. External parent deadlines/job handle a native
/// stall. No ObjectForScripting, third-party ActiveX, ShellExecute or certificate/auth bypass is introduced.</remarks>
internal sealed class LegacyOwnerWindow : Form
{
    private readonly BrowserCommand owner;
    private readonly BrowserApplicationIcon58 archiveIcon;
    private readonly HashSet<string> origins;
    private readonly LegacyCookieBrowser browser;
    private readonly Action<BrowserNotice> publish;
    private BrowserBootstrap? selectionSession;
    private bool selectionPublished;
    private Guid pendingNavigation;
    private Guid activeNavigation;
    private HtmlWindow? errorWindow;
    private HtmlDocument? inputDocument;
    private int observedInput;
    private Guid userLinkGesture;
    private bool userLinkDispatched;
    private string? userLinkInputKind;
    private readonly List<LegacyPopupWindow57> popups = [];
    private int diagnostics;
    private int droppedDiagnostics;
    protected override void WndProc(ref Message message)
    {
        // MSHTML может направить запрос закрытия содержащему его дочернему окну операционной системы.
        if (message.Msg == 0x10 && !Disposing && !IsDisposed)
        {
            if (selectionSession is not null) ReadCookieReply(this, EventArgs.Empty);
            Observe("NativeWindowCloseRequested", browser.Url?.AbsoluteUri, true, "EmbeddedChildRetainedForDesktopOwner");
            // Сохраняем документ и транспорт до получения и проверки Application результата cookie.
            // Фактические Close и освобождение владельца по-прежнему штатно освобождают окно операционной системы.
            message.Result = IntPtr.Zero; return;
        }
        base.WndProc(ref message);
    }
    private bool initializing;

    internal LegacyOwnerWindow(BrowserCommand owner, Action<BrowserNotice> publish)
    {
        ValidateOwner(owner);
        this.owner = owner;
        this.publish = publish;
        archiveIcon = BrowserApplicationIcon58.Load(); Icon = archiveIcon.Original;
        origins = new(owner.Origins!, StringComparer.Ordinal);
        // Иначе Form.Show повторно назначает владельца верхнего уровня после OnHandleCreated/SetParent.
        // WinForms также должен знать, что окно дочернее; одного системного стиля недостаточно.
        TopLevel = false;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new(owner.Width, owner.Height);
        browser = new LegacyCookieBrowser
        {
            Dock = DockStyle.Fill,
            AllowWebBrowserDrop = false,
            IsWebBrowserContextMenuEnabled = false,
            WebBrowserShortcutsEnabled = false,
            // Сохраняем поведение системных диалогов исходной системы. Ошибки наблюдаются отдельно,
            // включая событие DOM onerror в MSHTML, не зависящее от этого флага.
            ScriptErrorsSuppressed = true
        };
        browser.BeforeNavigation59 += DenyNavigation59;
        browser.NewWindow += DenyNewWindow;
        browser.PageClosing += ReadCookieReply;
        browser.Completed59 += NavigationCompleted59;
        browser.Navigated59 += Navigated59;
        browser.NavigationError += NavigationError;
        browser.CursorQuery += CursorQueried;
        browser.ScriptCloseRequested += ScriptCloseRequested;
        browser.NativeInput += NativeInput;
        browser.PopupRequested += OpenPopup;
        Controls.Add(browser);
        ObserveEngineConfiguration();
    }
    private void ObserveEngineConfiguration()
    {
        string? engineVersion = null, emulation = null, availability = null;
        try
        {
            engineVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(Environment.SystemDirectory, "mshtml.dll")).FileVersion;
            string key = @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION";
            string name = Path.GetFileName(Environment.ProcessPath);
            using var user = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key);
            using var machine = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key);
            emulation = Convert.ToString(user?.GetValue(name) ?? machine?.GetValue(name));
            availability = string.IsNullOrEmpty(emulation) ? "EmulationNotConfigured;ActualModeReportedAfterLoad" : "EmulationRegistryReadOnly;ActualModeReportedAfterLoad";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { availability = error.GetType().Name; }
        Observe("EngineConfiguration", reason: "Legacy;MSHTML=" + engineVersion + ";Emulation=" + emulation, availability: availability);
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>Ready выдаётся только после Form.Show с сохранением точного системного родителя WS_CHILD.</summary>
    internal void VerifyAttachment()
    {
        ValidateOwner(owner);
        if (GetParent(Handle) != (nint)owner.ParentHandle || (GetWindowLongW(Handle, -16) & 0x40000000) == 0)
            throw new InvalidOperationException("Legacy child attachment was not preserved.");
    }

    /// <summary>Создаёт документ MSHTML в текущем STA только из постоянной внутренней пустой страницы до Ready.</summary>
    /// <remarks>No IPC/page input can grant this exception. The finite startup token bounds event completion;
    /// external owner/job deadline handles a non-returning COM call. Events are detached on this owning STA.</remarks>
    internal async Task InitializeAsync(CancellationToken token)
    {
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Completed(object? sender, WebBrowserDocumentCompletedEventArgs args)
        {
            if (args.Url?.AbsoluteUri == "about:blank" && browser.Url?.AbsoluteUri == "about:blank" &&
                browser.ReadyState == WebBrowserReadyState.Complete) complete.TrySetResult();
        }
        initializing = true;
        browser.DocumentCompleted += Completed;
        try { browser.Navigate("about:blank"); await complete.Task.WaitAsync(token); }
        finally { initializing = false; browser.DocumentCompleted -= Completed; }
    }

    /// <summary>Принадлежность системного окна перепроверяется при прикреплении; владелец окна не является родителем WS_CHILD.</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ValidateOwner(owner);
        if (!AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(Handle),
            GetWindowDpiAwarenessContext((nint)owner.ParentHandle)))
            throw new InvalidOperationException("Legacy child DPI context differs from owner.");
        int style = GetWindowLongW(Handle, -16);
        Marshal.SetLastPInvokeError(0);
        int previous = SetWindowLongW(Handle, -16,
            (style | 0x40000000 | 0x04000000 | 0x02000000) & ~unchecked((int)0x80000000));
        if (previous == 0 && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException("Cannot set legacy child style.");
        Marshal.SetLastPInvokeError(0);
        if (SetParent(Handle, (IntPtr)owner.ParentHandle) == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException("Cannot attach legacy child.");
        ResizeNative(owner.Width, owner.Height);
        archiveIcon.Apply(Handle);
        Observe("WindowIcon", reason: "OriginalArchiveIco;Small=" + (SendMessageW(Handle, 0x7F, 0, 0) != 0)
            + ";Big=" + (SendMessageW(Handle, 0x7F, 1, 0) != 0));
    }

    /// <summary>Начинает системный переход HTTP(S) с необязательным закрытым контекстом выбора через cookie.</summary>
    internal BrowserNotice Apply(BrowserCommand command)
    {
        switch (command.Kind)
        {
            case BrowserCommandKind.DesktopCursor:
                browser.SetDesktopWait(command.DesktopWaiting!.Value);
                Observe("DesktopCursor", reason: command.DesktopWaiting.Value ? "Wait" : "Default");
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready);
            case BrowserCommandKind.Navigate:
                selectionSession = null; selectionPublished = false;
                if (command.Bootstrap is { } captured)
                {
                    if (!captured.CookieResponseOnly || captured.Intent is null || !origins.Contains(captured.Origin) ||
                        BrowserOrigins.Origin(new Uri(command.Address!)) != captured.Origin)
                        return new(BrowserProtocol.Version, command.Id, BrowserState.Blocked, "LegacyCookieSessionDenied");
                    // Закрытый контекст сеанса узла размещения. Не передаём эту возможность или обратный вызов в MSHTML.
                    selectionSession = captured;
                }
                if (!BrowserOrigins.AllowsNavigation(command.Address!, origins))
                    return new(BrowserProtocol.Version, command.Id, BrowserState.Blocked, "OriginDenied");
                pendingNavigation = command.Id;
                activeNavigation = command.Id; diagnostics = 0; droppedDiagnostics = 0; observedInput = 0;
                browser.IsLoading = true;
                browser.Navigate(command.Address!);
                Observe("MainDocumentStart", command.Address, true);
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready, "NavigationAccepted");
            case BrowserCommandKind.SelectionReply:
                // Подтверждение только для Application; перехода подтверждения JavaScript со стороны страницы нет.
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready);
            case BrowserCommandKind.Resize:
                ResizeNative(command.Width, command.Height);
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready);
            case BrowserCommandKind.Focus:
                bool focused = browser.Focus();
                Observe("FocusRequested", reason: "FocusResult=" + focused + ";ContainsFocus=" + browser.ContainsFocus);
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready);
            default: throw new InvalidDataException("Unexpected legacy command.");
        }
    }

    private void NavigationCompleted59(string address, bool main, nint frame)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return;
        var args = new WebBrowserDocumentCompletedEventArgs(uri);
        browser.AttachCursorWindows();
        Observe("DocumentCompleted", address, main,
            "Dispatch=" + frame.ToString("X") + ";ReadyState=" + browser.ReadyState + ";Pending=" + (pendingNavigation != Guid.Empty));
        if (initializing || pendingNavigation == Guid.Empty || browser.ReadyState != WebBrowserReadyState.Complete
            || !main) return;
        var command = pendingNavigation; pendingNavigation = Guid.Empty;
        browser.IsLoading = false;
        publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Loaded, NavigationId: command));
        AttachScriptDiagnostics(browser, new WebBrowserNavigatedEventArgs(args.Url));
        AttachInputDiagnostics();
        string? mode = null, compatibility = null, availability = null;
        try
        {
            object? document = browser.Document?.DomDocument;
            if (document is not null)
            {
                mode = Convert.ToString(document.GetType().InvokeMember("documentMode", System.Reflection.BindingFlags.GetProperty, null, document, null));
                compatibility = Convert.ToString(document.GetType().InvokeMember("compatMode", System.Reflection.BindingFlags.GetProperty, null, document, null));
            }
        }
        catch (Exception error) when (error is COMException or System.Reflection.TargetInvocationException or MissingMemberException or InvalidCastException)
        { availability = error.GetType().Name; }
        Observe("MainDocumentLoaded", args.Url?.AbsoluteUri, true, documentMode: mode, compatMode: compatibility,
            availability: availability ?? "HTTPStatusUnavailable;SignalRTransportNotObservable;ResourceFailuresUnavailable");
    }

    private void Navigated59(string address, bool main, nint frame)
    {
        Observe("DocumentNavigated", address, main, "Dispatch=" + frame.ToString("X"));
        if (!main || !Uri.TryCreate(address, UriKind.Absolute, out var uri)) return;
        AttachScriptDiagnostics(browser, new WebBrowserNavigatedEventArgs(uri));
    }

    private void AttachScriptDiagnostics(object? sender, WebBrowserNavigatedEventArgs args)
    {
        browser.AttachCursorWindows();
        if (initializing) return;
        Observe("DocumentNavigated", args.Url?.AbsoluteUri, browser.Url == args.Url);
        if (browser.Url != args.Url || browser.Document?.Window is not { } window) return;
        if (window == errorWindow) return;
        errorWindow?.DetachEventHandler("onerror", DomScriptError);
        if (errorWindow is not null) errorWindow.Error -= ManagedScriptError;
        errorWindow = window;
        window.Error += ManagedScriptError;
        window.AttachEventHandler("onerror", DomScriptError);
        Observe("ScriptDiagnosticsAttached", args.Url?.AbsoluteUri, true);
    }
    private void DomScriptError(object? sender, EventArgs args) =>
        Observe("ScriptError", browser.Url?.AbsoluteUri, true, "NativeWindowErrorEvent",
            availability: "NativeDomEventDescriptionLineUnavailable");
    private void AttachInputDiagnostics()
    {
        if (inputDocument == browser.Document) return;
        if (inputDocument is not null) inputDocument.Click -= DocumentClick;
        inputDocument = browser.Document;
        if (inputDocument is not null) inputDocument.Click += DocumentClick;
    }
    private void DocumentClick(object? sender, HtmlElementEventArgs args)
    {
        var clicked = args.ToElement ?? (userLinkInputKind == "KeyDown" ? inputDocument?.ActiveElement : inputDocument?.GetElementFromPoint(args.ClientMousePosition))
            ?? inputDocument?.ActiveElement;
        for (var element = clicked; element is not null; element = element.Parent)
        {
            if (!string.Equals(element.TagName, "A", StringComparison.OrdinalIgnoreCase)) continue;
            string address = element.GetAttribute("href");
            // Действия сценариев выполняются в форме. Пользовательский window.open обрабатывается ниже в NewWindow3.
            if (userLinkDispatched) { args.ReturnValue = false; break; }
            if (element.GetAttribute("onclick").Length == 0 && userLinkGesture != Guid.Empty &&
                TryExternalLink(address, browser.Url?.AbsoluteUri, "Anchor")) args.ReturnValue = false;
            break;
        }
        if (++observedInput <= 32) Observe("DocumentInput", reason: "Click;Element=" + args.FromElement?.TagName,
            availability: "HandlerExecutionAndNetworkResultUnavailable");
    }
    private void NativeInput(string kind)
    {
        if (kind is "MouseButton" or "KeyDown")
        {
            userLinkGesture = Guid.NewGuid(); userLinkDispatched = false;
            userLinkInputKind = kind;
            var gesture = userLinkGesture;
            BeginInvoke((Action)(() => { if (userLinkGesture == gesture) userLinkGesture = Guid.Empty; }));
        }
        if (++observedInput <= 32) Observe("NativeInput", reason: kind + ";ContainsFocus=" + browser.ContainsFocus);
    }
    private bool TryExternalLink(string address, string? context, string input)
    {
        if (userLinkDispatched || !BrowserWebLinks59.TryResolve(address, context, out var uri)) return false;
        // Сохраняем точный маршрут обратного вызова Application; это внутренний обмен выбором.
        if (BrowserWebLinks59.IsSelectionCallback(uri, selectionSession)) return false;
        if (userLinkGesture == Guid.Empty) userLinkGesture = Guid.NewGuid();
        userLinkDispatched = true;
        publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Ready, ExternalLink: new(userLinkGesture, uri.AbsoluteUri)));
        Observe("ExternalLinkRequested", reason: input); return true;
    }
    private void ManagedScriptError(object? sender, HtmlElementErrorEventArgs args)
    { args.Handled = true; ScriptError(args.Description, args.Url?.AbsoluteUri ?? "", args.LineNumber); }
    private void ScriptError(string description, string address, int line)
    {
        Observe("ScriptError", address, true, description, line: line,
            availability: "ColumnStackCodeUnavailable");
    }
    private void NavigationError(string address, bool main, int status)
    {
        Observe("NavigationError", address, main, status: status);
        if (main && pendingNavigation != Guid.Empty)
        {
            var command = pendingNavigation; pendingNavigation = Guid.Empty;
            browser.IsLoading = false;
            publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Failed, "NavigationFailed", NavigationId: command));
        }
    }
    private void CursorQueried(bool waiting, bool actualWait) =>
        Observe("NativeCursorQuery", reason: "requestedWait=" + waiting + ";actualWait=" + actualWait, availability: "ActualOwnedNativeWM_SETCURSOR");
    private void ScriptCloseRequested(bool child) => Observe("ScriptCloseRequested", browser.Url?.AbsoluteUri, !child,
        selectionSession is null ? "EmbeddedDocumentCloseRetainedForDesktopOwner" : "CookieReplyReadBeforeOwnerClose");
    private void Observe(string action, string? address = null, bool? main = null, string? reason = null,
        int? status = null, int? line = null, string? documentMode = null, string? compatMode = null, string? availability = null)
    {
        if (++diagnostics > 64 && action is "ScriptError" or "FrameNavigation") { droppedDiagnostics++; return; }
        publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Ready, Diagnostic: new(action, activeNavigation,
            BrowserDiagnostic.Bound(address, 4096), main, BrowserDiagnostic.Bound(reason, 2048), status, line,
            DocumentMode: documentMode, CompatMode: compatMode, Availability: availability)));
    }

    private void ReadCookieReply(object? sender, EventArgs args)
    {
        if (selectionPublished || selectionSession is not { } session) return;
        try
        {
            if (browser.Url is not { } uri || !BrowserOrigins.IsHttp(uri) ||
                BrowserOrigins.Origin(uri) != session.Origin)
                throw new InvalidDataException("Legacy cookie origin mismatch.");
            var proposal = LegacyCookieSelection.Read(browser.Document?.Cookie, session, BrowserOrigins.Origin(uri));
            selectionPublished = true;
            publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Ready, Selection: proposal));
        }
        catch (Exception error) when (error is InvalidDataException or System.Text.RegularExpressions.RegexMatchTimeoutException
            or COMException or InvalidOperationException)
        {
            publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Blocked, "LegacyCookieReplyDenied"));
        }
    }

    private void DenyNavigation59(string address, bool main, nint frame, bool post, ref bool cancel)
    {
        // Начальный пустой документ iframe относится к текущей странице, а не к новому назначению верхнего уровня.
        bool blank = address == "about:blank" && (initializing || !main);
        cancel = !blank && !BrowserOrigins.AllowsNavigation(address, origins);
        if (!initializing) Observe("FrameNavigation", address, main,
            (cancel ? "Denied" : "Allowed") + ";Dispatch=" + frame.ToString("X") + ";Post=" + post);
    }
    private void DenyNewWindow(object? sender, System.ComponentModel.CancelEventArgs e)
    { e.Cancel = true; Observe("PopupDenied", availability: "PopupAddressUnavailableInNewWindowEvent"); }

    private void OpenPopup(ref object dispatch, ref bool cancel, uint flags, string context, string address)
    {
        // NWMF_USERINITED / NWMF_USERREQUESTED означают реальное действие пользователя, а не транспортный кадр.
        if ((flags & 0x82) != 0)
        {
            userLinkGesture = Guid.NewGuid(); userLinkDispatched = false;
            if (TryExternalLink(address, context, "NewWindow3")) { cancel = true; return; }
        }
        if (BrowserWebLinks59.TryResolve(address, context, out _))
        { cancel = true; Observe("PopupDenied", reason: "NoUserWebLinkIntent"); return; }
        // Исходная система разрешает открытие нового окна MSHTML. Сохраняем системный путь (ppDisp/opener),
        // но с владельцем и ограничениями; не вызываем ShellExecute для каждой ссылки и не разрешаем произвольное взаимодействие страницы.
        if (selectionSession is not null || popups.Count >= 2 || !Uri.TryCreate(context, UriKind.Absolute, out var origin) ||
            !BrowserOrigins.IsHttp(origin) || !origins.Contains(BrowserOrigins.Origin(origin)) ||
            !Uri.TryCreate(address, UriKind.Absolute, out var target) ||
            !(address == "about:blank" || BrowserOrigins.IsHttp(target) && origins.Contains(BrowserOrigins.Origin(target))))
        { Observe("PopupDenied", address, false, "ContextOriginTargetOrCapacityDenied"); return; }
        LegacyPopupWindow57? popup = null;
        try
        {
            popup = new(origins, (nint)owner.ParentHandle, (action, url, reason) => Observe(action, url, false, reason));
            popup.FormClosed += (_, _) => { popups.Remove(popup); Observe("PopupClosed", reason: "OwnedPopupClose"); };
            popups.Add(popup);
            dispatch = popup.NativeBrowser;
            cancel = false;
            Observe("PopupOpened", address, false, "NativePpDisp;Flags=" + flags);
            // MSHTML выполняет навигацию после возврата NewWindow3, сохраняя opener и cookie.
            popup.Show();
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { cancel = true; popup?.Dispose(); if (popup is not null) popups.Remove(popup); Observe("PopupFailed", address, false, error.GetType().Name); }
    }

    private static void ValidateOwner(BrowserCommand command)
    {
        if (!IsWindow((IntPtr)command.ParentHandle) ||
            GetWindowThreadProcessId((IntPtr)command.ParentHandle, out uint id) == 0 || id != command.ParentProcessId)
            throw new InvalidDataException("Invalid legacy parent.");
    }

    /// <summary>Сопоставляет контекст создания дочерних окон STA с проверенным владельцем до создания любого дочернего HWND и элемента COM.</summary>
    /// <remarks>Thread-only adjustment prevents cross-process SetParent DPI reset; process/global DPI is not changed.
    /// The bootstrap dispatcher already exists and keeps its original context. Teardown restores this thread's context.</remarks>
    internal static nint EnterOwnerDpi(BrowserCommand command)
    {
        ValidateOwner(command);
        nint context = GetWindowDpiAwarenessContext((nint)command.ParentHandle);
        if (context == 0) throw new InvalidOperationException("Owner DPI context unavailable.");
        nint previous = SetThreadDpiAwarenessContext(context);
        if (previous == 0) throw new InvalidOperationException("Cannot match owner DPI context.");
        return previous;
    }

    /// <summary>Восстанавливает только принадлежащий владельцу STA после освобождения всех дочерних окон и элементов COM.</summary>
    internal static void RestoreDpi(nint context) => SetThreadDpiAwarenessContext(context);

    private void ResizeNative(int width, int height)
    {
        if (!SetWindowPos(Handle, IntPtr.Zero, 0, 0, width, height, 0x0004 | 0x0010))
            throw new InvalidOperationException("Cannot resize legacy child.");
    }

    /// <summary>Освобождает подписки системных событий и оболочку COM только в создавшем их потоке цикла сообщений.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            browser.BeforeNavigation59 -= DenyNavigation59;
            browser.NewWindow -= DenyNewWindow;
            browser.PageClosing -= ReadCookieReply;
            browser.Completed59 -= NavigationCompleted59;
            browser.Navigated59 -= Navigated59;
            browser.NavigationError -= NavigationError;
            browser.CursorQuery -= CursorQueried;
            browser.ScriptCloseRequested -= ScriptCloseRequested;
            browser.NativeInput -= NativeInput;
            browser.PopupRequested -= OpenPopup;
            foreach (var popup in popups.ToArray()) popup.Dispose(); popups.Clear();
            if (inputDocument is not null) inputDocument.Click -= DocumentClick;
            inputDocument = null;
            errorWindow?.DetachEventHandler("onerror", DomScriptError);
            if (errorWindow is not null) errorWindow.Error -= ManagedScriptError;
            errorWindow = null;
            Observe("Detach", reason: "OwnerDispose;DroppedDiagnostics=" + droppedDiagnostics);
            selectionSession = null;
        }
        base.Dispose(disposing);
        if (disposing) archiveIcon.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, uint message, nint parameter, nint data);
    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindowDpiAwarenessContext(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AreDpiAwarenessContextsEqual(nint first, nint second);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowLongW(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLongW(IntPtr window, int index, int value);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after,
        int x, int y, int width, int height, uint flags);
}
