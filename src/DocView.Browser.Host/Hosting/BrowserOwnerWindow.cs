using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using CefSharp;
using CefSharp.Wpf.HwndHost;
using DocView.Browser.Contracts;

namespace DocView.Browser.Host;

/// <summary>Дочернее системное окно одной формы во владении родителя. Обработчики CEF выдают безопасное состояние протокола, не обращаясь к интерфейсу DocView.</summary>
/// <remarks>Created by host startup on its STA. Main DocView does not perform cross-process SetParent/resize waits.
/// Navigation is serialized by the parent; this window stores only one pending load and its exact bootstrap.</remarks>
internal sealed class BrowserOwnerWindow:Window
{
    private readonly ChromiumWebBrowser browser;
    private readonly Action<BrowserNotice> publish;
    private readonly HashSet<string> origins;
    private readonly BrowserCommand open;
    // Protects the pending load identity/bootstrap shared between STA commands and CEF callback threads.
    private readonly object navigationLock=new();
    private BrowserCommand? navigation;
    private Guid activeNavigation;
    private BrowserBootstrap? bootstrap;
    private readonly HashSet<Guid> pendingSelections=[];
    private bool disposed;
    private readonly NativeWaitDisplayHandler desktopCursor = new();

    internal BrowserOwnerWindow(BrowserCommand open,Action<BrowserNotice> publish)
    {
        this.open=open;this.publish=publish;origins=new(open.Origins!,StringComparer.Ordinal);
        Icon = BrowserApplicationIcon58.Source;
        ShowInTaskbar=false;ShowActivated=false;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        Width=open.Width;Height=open.Height;
        browser=new ChromiumWebBrowser("about:blank")
        {
            RequestHandler=new RestrictedRequestHandler(origins,GetBootstrap,NoticeBlocked,ExternalLink59),
            LifeSpanHandler=new RestrictedLifeSpanHandler(NoticeBlocked,GetBootstrap,ExternalLink59),
            DownloadHandler=new RestrictedDownloadHandler(),
            DisplayHandler=desktopCursor,
            BrowserSettings=new BrowserSettings{Javascript=CefState.Enabled}
        };
        Content=browser;
        browser.IsBrowserInitializedChanged+=(_,_)=>
        {if(browser.IsBrowserInitialized)publish(new(BrowserProtocol.Version,open.Id,BrowserState.Ready));};
        browser.FrameLoadEnd+=OnFrameLoadEnd;
        browser.LoadError+=OnLoadError;
        browser.ConsoleMessage += OnConsoleMessage;
        browser.JavascriptMessageReceived+=OnJavascriptMessage;
        SourceInitialized+=(_,_)=>Embed();
    }

    /// <summary>Проверяет принадлежность переданного системного родителя точному процессу, владеющему представлением приложения.</summary>
    internal static void ValidateOwner(BrowserCommand command)
    {
        if(!IsWindow((IntPtr)command.ParentHandle)||GetWindowThreadProcessId((IntPtr)command.ParentHandle,out uint process)==0||
            process!=command.ParentProcessId)throw new InvalidDataException("Invalid browser parent.");
    }

    /// <summary>Только STA узла выполняет системное прикрепление, локализуя возможное зависание внутри принадлежащего ему процесса.</summary>
    private void Embed()
    {
        ValidateOwner(open);IntPtr handle=new WindowInteropHelper(this).Handle;
        int style=GetWindowLongW(handle,-16);SetWindowLongW(handle,-16,(style|0x40000000|0x04000000)&~unchecked((int)0x80000000));
        Marshal.SetLastPInvokeError(0);
        if(SetParent(handle,(IntPtr)open.ParentHandle)==IntPtr.Zero&&Marshal.GetLastPInvokeError()!=0)
            throw new InvalidOperationException("Cannot attach browser child.");
        Resize(open.Width,open.Height);
    }

    /// <summary>Принимает одну уже ограниченную команду; подтверждает переход только после загрузки или ошибки основного фрейма.</summary>
    internal void Apply(BrowserCommand command)
    {
        switch(command.Kind)
        {
            case BrowserCommandKind.Navigate:
                if(command.Bootstrap?.CookieResponseOnly==true)
                {publish(new(BrowserProtocol.Version,command.Id,BrowserState.Blocked,"CookieResponseRequiresLegacy"));return;}
                if(!BrowserOrigins.AllowsNavigation(command.Address!,origins)||command.Bootstrap is not null&&
                    (!origins.Contains(command.Bootstrap.Origin)||
                     BrowserOrigins.Origin(new Uri(command.Address!))!=command.Bootstrap.Origin))
                {publish(new(BrowserProtocol.Version,command.Id,BrowserState.Blocked,"OriginDenied"));return;}
                lock(navigationLock){navigation=command;activeNavigation=command.Id;bootstrap=command.Bootstrap;pendingSelections.Clear();}
                browser.Address=command.Address;
                publish(new(BrowserProtocol.Version,command.Id,BrowserState.Ready,"NavigationAccepted"));break;
            case BrowserCommandKind.Resize:
                Resize(command.Width,command.Height);publish(new(BrowserProtocol.Version,command.Id,BrowserState.Ready));break;
            case BrowserCommandKind.DesktopCursor:
                desktopCursor.SetWaiting(command.DesktopWaiting!.Value);
                Observe("DesktopCursor", null, null, command.DesktopWaiting.Value ? "Wait" : "Default");
                publish(new(BrowserProtocol.Version,command.Id,BrowserState.Ready));break;
            case BrowserCommandKind.Focus:
                browser.Focus();publish(new(BrowserProtocol.Version,command.Id,BrowserState.Ready));break;
            case BrowserCommandKind.SelectionReply:
                DeliverSelectionReply(command.SelectionReply!);break;
            default:throw new InvalidDataException("Unexpected browser command.");
        }
    }

    /// <summary>Меняет размер дочернего HWND в физических пикселях без вызова системного метода из Dispatcher приложения DocView.</summary>
    private void Resize(int width,int height)
    {
        if(!SetWindowPos(new WindowInteropHelper(this).Handle,IntPtr.Zero,0,0,width,height,0x0004|0x0010))
            throw new InvalidOperationException("Cannot resize browser child.");
    }
    private BrowserBootstrap? GetBootstrap(){lock(navigationLock)return bootstrap;}
    private void ExternalLink59(string address) => publish(new(BrowserProtocol.Version, Guid.Empty, BrowserState.Ready,
        ExternalLink: new(Guid.NewGuid(), address)));
    private void NoticeBlocked(string code)=>publish(new(BrowserProtocol.Version,Guid.Empty,
        code=="RendererTerminated"?BrowserState.Failed:BrowserState.Blocked,code));

    /// <summary>Передаёт начальные данные только точному источнику основного фрейма; постоянный сценарий postMessage не содержит исполняемого ввода страницы.</summary>
    private void OnFrameLoadEnd(object? sender,FrameLoadEndEventArgs args)
    {
        Observe("FrameLoaded", args.Frame.Url, args.Frame.IsMain, status: args.HttpStatusCode);
        if(!args.Frame.IsMain||args.Frame.Url=="about:blank")return;
        BrowserCommand? command;lock(navigationLock){command=navigation;navigation=null;}
        if(command is null)return;
        if(!BrowserOrigins.AllowsNavigation(args.Frame.Url,origins)||args.HttpStatusCode>=400)
        {publish(new(BrowserProtocol.Version,Guid.Empty,BrowserState.Failed,"NavigationFailed",NavigationId:command.Id));return;}
        if(command.Bootstrap is { } selected)
        {
            if(BrowserOrigins.Origin(new Uri(args.Frame.Url))!=selected.Origin)
            {publish(new(BrowserProtocol.Version,Guid.Empty,BrowserState.Blocked,"BootstrapOriginDenied",NavigationId:command.Id));return;}
            string payload=JsonSerializer.Serialize(new{type="docview-bootstrap",version=1,sessionId=selected.SessionId,
                callbackUrl=selected.CallbackUri,capability=selected.Capability,intent=selected.Intent is {} intent?
                    new{kind=intent.Kind,multiple=intent.Multiple,query=intent.Query,messageParties=intent.MessageParties,secondList=intent.SecondList}:null,
                transports=new[]{"http","embedded-stdio"}});
            args.Frame.ExecuteJavaScriptAsync($"window.postMessage({payload},{JsonSerializer.Serialize(selected.Origin)});");
        }
        publish(new(BrowserProtocol.Version,Guid.Empty,BrowserState.Loaded,NavigationId:command.Id));
    }
    private void OnLoadError(object? sender,LoadErrorEventArgs args)
    {
        Observe("ResourceError", args.FailedUrl, args.Frame.IsMain, args.ErrorText, (int)args.ErrorCode);
        if(!args.Frame.IsMain||args.ErrorCode==CefErrorCode.Aborted)return;
        BrowserCommand? command;lock(navigationLock){command=navigation;navigation=null;}
        publish(new(BrowserProtocol.Version,Guid.Empty,BrowserState.Failed,"NavigationFailed",NavigationId:command?.Id??Guid.Empty));
    }
    private void OnConsoleMessage(object? sender,ConsoleMessageEventArgs args) =>
        Observe("ScriptConsole", args.Source, null, args.Message, line: args.Line);
    private void Observe(string action, string? address, bool? main, string? reason = null, int? status = null, int? line = null)
    {
        Guid id; lock(navigationLock) id = activeNavigation;
        publish(new(BrowserProtocol.Version,Guid.Empty,BrowserState.Ready,Diagnostic:new(action,id,
            BrowserDiagnostic.Bound(address,4096),main,BrowserDiagnostic.Bound(reason,2048),status,line)));
    }

    /// <summary>Принимает ограниченный JSON только фактического доверенного основного фрейма; направляет оба канала одному сеансу приложения.</summary>
    private void OnJavascriptMessage(object? sender,JavascriptMessageReceivedEventArgs args)
    {
        if(!args.Frame.IsMain||args.Message is not string json||!Uri.TryCreate(args.Frame.Url,UriKind.Absolute,out var frame))return;
        try
        {
            var proposal=EmbeddedSelectionProposal.Parse(json,BrowserOrigins.Origin(frame));
            lock(navigationLock)
            {
                if(bootstrap is null||proposal.SessionId!=bootstrap.SessionId||proposal.Origin!=bootstrap.Origin||
                    !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(proposal.Capability),Convert.FromHexString(bootstrap.Capability)))
                {NoticeBlocked("SelectionDenied");return;}
                if(pendingSelections.Count>=16||!pendingSelections.Add(proposal.MessageId))
                {NoticeBlocked("SelectionBusy");return;}
            }
            publish(new(BrowserProtocol.Version,Guid.Empty,BrowserState.Ready,Selection:proposal));
        }
        catch(Exception error)when(error is JsonException or InvalidDataException or FormatException or InvalidOperationException or OverflowException)
        {NoticeBlocked("InvalidSelection");}
    }

    /// <summary>Отправляет ответ приложения только всё ещё текущим сеансу и основному фрейму; поздние ответы не меняют новый черновик.</summary>
    private void DeliverSelectionReply(EmbeddedSelectionReply reply)
    {
        BrowserBootstrap? target;
        lock(navigationLock)
        {
            target=bootstrap;if(target is null||reply.SessionId!=target.SessionId||!pendingSelections.Remove(reply.MessageId))return;
        }
        using var frame=browser.GetMainFrame();
        if(frame is null||!Uri.TryCreate(frame.Url,UriKind.Absolute,out var uri)||BrowserOrigins.Origin(uri)!=target.Origin)return;
        string payload=JsonSerializer.Serialize(new{type="docview-selection-reply",version=1,messageId=reply.MessageId,
            state=reply.State,code=reply.Code});
        frame.ExecuteJavaScriptAsync($"window.postMessage({payload},{JsonSerializer.Serialize(target.Origin)});");
    }

    /// <summary>Освобождает обработчики CEF и браузер в их STA до Cef.Shutdown.</summary>
    internal void DisposeBrowser()
    {
        if(disposed)return;disposed=true;
        browser.FrameLoadEnd-=OnFrameLoadEnd;browser.LoadError-=OnLoadError;
        browser.ConsoleMessage -= OnConsoleMessage;
        browser.JavascriptMessageReceived-=OnJavascriptMessage;
        lock(navigationLock){navigation=null;bootstrap=null;pendingSelections.Clear();}
        browser.Dispose();Content=null;
    }

    [DllImport("user32.dll")]private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr handle,out uint process);
    [DllImport("user32.dll",SetLastError=true)]private static extern IntPtr SetParent(IntPtr child,IntPtr parent);
    [DllImport("user32.dll",SetLastError=true)]private static extern int GetWindowLongW(IntPtr handle,int index);
    [DllImport("user32.dll",SetLastError=true)]private static extern int SetWindowLongW(IntPtr handle,int index,int value);
    [DllImport("user32.dll",SetLastError=true)]private static extern bool SetWindowPos(IntPtr handle,IntPtr after,
        int x,int y,int width,int height,uint flags);
}
