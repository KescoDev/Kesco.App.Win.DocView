using CefSharp;
using CefSharp.Handler;
using DocView.Browser.Contracts;

namespace DocView.Browser.Host;

/// <summary>Проверяет источники переходов и ресурсов всех фреймов; использует стандартный отказ CEF для сертификатов и аутентификации.</summary>
/// <remarks>Runs on CEF callbacks, with immutable configured origins and a lock-protected captured bootstrap accessor.
/// No SQL or desktop actions are exposed. Origin policy is an application restriction, not an OS sandbox.</remarks>
internal sealed class RestrictedRequestHandler(IReadOnlySet<string> origins,Func<BrowserBootstrap?> bootstrap,
    Action<string> blocked, Action<string> externalLink):RequestHandler
{
    protected override bool OnBeforeBrowse(IWebBrowser chromiumWebBrowser,IBrowser browser,IFrame frame,IRequest request,
        bool userGesture,bool isRedirect)
    {
        if (frame.IsMain && userGesture && !isRedirect && request.Method == "GET" &&
            (request.TransitionType & TransitionType.SourceMask) == TransitionType.LinkClicked &&
            BrowserWebLinks59.TryResolve(request.Url, frame.Url, out var link) && !BrowserWebLinks59.IsSelectionCallback(link, bootstrap()))
        { externalLink(link.AbsoluteUri); return true; }
        bool denied=request.Url!="about:blank"&&!BrowserOrigins.AllowsNavigation(request.Url,origins);
        if(denied)blocked("OriginDenied");return denied;
    }
    protected override bool OnOpenUrlFromTab(IWebBrowser chromiumWebBrowser,IBrowser browser,IFrame frame,string targetUrl,
        WindowOpenDisposition targetDisposition,bool userGesture)
    {
        if (userGesture && BrowserWebLinks59.TryResolve(targetUrl, frame.Url, out var link) && !BrowserWebLinks59.IsSelectionCallback(link, bootstrap())) externalLink(link.AbsoluteUri);
        return true;
    }
    protected override IResourceRequestHandler GetResourceRequestHandler(IWebBrowser chromiumWebBrowser,IBrowser browser,
        IFrame frame,IRequest request,bool isNavigation,bool isDownload,string requestInitiator,ref bool disableDefaultHandling)=>
        new RestrictedResources(origins,bootstrap);
    protected override void OnRenderProcessTerminated(IWebBrowser chromiumWebBrowser,IBrowser browser,
        CefTerminationStatus status,int errorCode,string errorMessage)=>blocked("RendererTerminated");
}

/// <summary>Разрешает настроенные ресурсы HTTP(S) и точный активный маршрут обратного вызова, но не другие локальные службы.</summary>
internal sealed class RestrictedResources(IReadOnlySet<string> origins,Func<BrowserBootstrap?> bootstrap):ResourceRequestHandler
{
    protected override CefReturnValue OnBeforeResourceLoad(IWebBrowser chromiumWebBrowser,IBrowser browser,IFrame frame,
        IRequest request,IRequestCallback callback)
    {
        string address=request.Url;
        bool allowed=BrowserOrigins.AllowsNavigation(address,origins)||address=="about:blank"||
            address.StartsWith("data:",StringComparison.OrdinalIgnoreCase)||
            address.StartsWith("blob:",StringComparison.OrdinalIgnoreCase)&&BrowserOrigins.AllowsNavigation(address[5..],origins);
        if(!allowed&&bootstrap() is { } session&&Uri.TryCreate(address,UriKind.Absolute,out var uri))
        {
            var target=new Uri(session.CallbackUri);
            allowed=BrowserOrigins.IsHttp(uri)&&BrowserOrigins.Origin(uri)==BrowserOrigins.Origin(target)&&
                uri.Query.Length==0&&(uri.AbsolutePath==target.AbsolutePath||
                uri.AbsolutePath==target.AbsolutePath+"/result"||uri.AbsolutePath==target.AbsolutePath+"/cancel");
        }
        return allowed?CefReturnValue.Continue:CefReturnValue.Cancel;
    }
    protected override bool OnProtocolExecution(IWebBrowser chromiumWebBrowser,IBrowser browser,IFrame frame,IRequest request)=>false;
}

/// <summary>Подавляет отдельные всплывающие окна; настроенные переходы формы остаются в представлении документа-владельца.</summary>
internal sealed class RestrictedLifeSpanHandler(Action<string> blocked, Func<BrowserBootstrap?> bootstrap, Action<string> externalLink):LifeSpanHandler
{
    protected override bool OnBeforePopup(IWebBrowser chromiumWebBrowser,IBrowser browser,IFrame frame,string targetUrl,
        string targetFrameName,WindowOpenDisposition targetDisposition,bool userGesture,IPopupFeatures popupFeatures,
        IWindowInfo windowInfo,IBrowserSettings browserSettings,ref bool noJavascriptAccess,out IWebBrowser newBrowser)
    {
        newBrowser=null!;noJavascriptAccess=true;
        if (userGesture && BrowserWebLinks59.TryResolve(targetUrl, frame.Url, out var link) && !BrowserWebLinks59.IsSelectionCallback(link, bootstrap())) externalLink(link.AbsoluteUri);
        else blocked("PopupDenied");
        return true;
    }
}

/// <summary>Предотвращает неявные загрузки браузера; выгрузка документа остаётся отдельной разрешённой операцией.</summary>
internal sealed class RestrictedDownloadHandler:DownloadHandler
{
    protected override bool CanDownload(IWebBrowser chromiumWebBrowser,IBrowser browser,string url,string requestMethod)=>false;
    protected override bool OnBeforeDownload(IWebBrowser chromiumWebBrowser,IBrowser browser,DownloadItem downloadItem,
        IBeforeDownloadCallback callback)=>false;
}
