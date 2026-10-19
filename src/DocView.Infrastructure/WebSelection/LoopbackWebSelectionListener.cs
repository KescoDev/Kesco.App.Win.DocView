using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Начальная возможность доступа браузера одного выбора приложения; не сериализуется и не журналируется как диагностика.</summary>
/// <remarks>The View owns/disposes this endpoint when its captured draft closes/changes. Capability is delivered only
/// through the configured browser bootstrap, never in a remote URI query. Session selection itself grants no permissions.</remarks>
public sealed class WebSelectionEndpoint:IAsyncDisposable
{
    private readonly Action<WebSelectionEndpoint> release;
    private readonly byte[] capability;
    private int released;
    /// <summary>Зафиксированный сеанс приложения во владении до закрытия этой конечной точки.</summary>
    public WebSelectionSession Session {get;}
    /// <summary>Маршрут сеанса протокола браузера без секретов.</summary>
    public Uri CallbackUri {get;}
    /// <summary>Точный разрешённый источник страницы; CORS с подстановочным знаком не используется.</summary>
    public string Origin {get;}
    /// <summary>Секретная возможность доступа для разрешённой страницы; не попадает в журналы, URL и произвольный объект JavaScript.</summary>
    public string Capability=>Convert.ToHexString(capability);
    /// <summary>Прежняя конечная точка только cookie; HTTP-слушатель и доступный странице обратный вызов не требуются.</summary>
    public bool CookieResponseOnly { get; }
    internal WebSelectionEndpoint(LoopbackWebSelectionListener owner,WebSelectionSession session,Uri callback,string origin)
    {release=owner.Release;Session=session;CallbackUri=callback;Origin=origin;capability=RandomNumberGenerator.GetBytes(32);}
    internal WebSelectionEndpoint(WebSelectionSession session, string origin, Action<WebSelectionEndpoint> release)
    {
        if (!DocView.Browser.Contracts.BrowserOrigins.IsOrigin(origin) || session.State != WebSelectionState.Pending)
            throw new ArgumentException("Invalid cookie selection origin/session.");
        this.release=release;Session=session;Origin=origin;CookieResponseOnly=true;
        CallbackUri=new("about:blank");capability=RandomNumberGenerator.GetBytes(32);
    }
    internal bool Accepts(string? value)
    {
        if(value is null||value.Length!=64)return false;
        try{return CryptographicOperations.FixedTimeEquals(capability,Convert.FromHexString(value));}
        catch(FormatException){return false;}
    }
    /// <summary>Обратный канал системного браузера: та же зафиксированная проверка Application, что HTTP, с независимыми проверками возможности доступа и источника.</summary>
    /// <remarks>Owned browser consumer calls this for main-frame proposals; no browser implementation enters Application.
    /// The owner still disposes this endpoint on draft change/close. Caller owns and awaits the returned task.</remarks>
    public Task<WebSelectionReply> SubmitEmbeddedAsync(Guid sessionId,string actualOrigin,string capability,
        LookupKind kind,IReadOnlyList<int> ids,bool cancel,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(Volatile.Read(ref released)!=0)return Task.FromResult(new WebSelectionReply(WebSelectionState.Cancelled,"session-closed"));
        if(sessionId!=Session.Id||actualOrigin!=Origin||!Accepts(capability))
            return Task.FromResult(new WebSelectionReply(Session.State,"selection-denied"));
        if(cancel)
        {
            if(kind!=Session.Context.Kind||ids.Count!=0)return Task.FromResult(new WebSelectionReply(Session.State,"invalid-payload"));
            return Task.FromResult(Session.Cancel());
        }
        return Session.SubmitAsync(kind,ids,token);
    }
    /// <summary>Ровно один раз удаляет транспортную возможность доступа и отменяет ожидающий выбор.</summary>
    public async ValueTask DisposeAsync(){if(Interlocked.Exchange(ref released,1)!=0)return;release(this);
        await Session.DisposeAsync().ConfigureAwait(false);CryptographicOperations.ZeroMemory(capability);}
    /// <summary>Безопасное диагностическое представление намеренно исключает возможность доступа и источник страницы.</summary>
    public override string ToString()=>$"WebSelectionEndpoint({Session.Id})";
}

/// <summary>Адаптер HTTP-слушателя версионированного контракта обратного вызова приложения, лица и сотрудника, привязанный только к локальному IPv4.</summary>
/// <remarks>Composition owns Start/Dispose and supplies the application broker's sessions. One accept task and one
/// bounded consumer own at most sixteen queued requests; overload gets 503, never unbounded handler tasks.
/// Payloads are at most 16KiB; read/response deadlines are five seconds and application validation has its own deadline.
/// Exact Origin plus a random capability protects callbacks independently of CORS. HttpListener requires the
/// host's existing URL-prefix permission; this adapter never changes URL ACLs/firewall or falls back to wildcard binding.
/// Shutdown aborts network reads, cancels endpoints and drains owned tasks. No SQL, user captions or page content are logged.</remarks>
public sealed class LoopbackWebSelectionListener:IAsyncDisposable
{
    private readonly HttpListener listener=new();
    private readonly ILogger<LoopbackWebSelectionListener> logger;
    private readonly CancellationTokenSource lifetime=new();
    private readonly Channel<HttpListenerContext> requests=Channel.CreateBounded<HttpListenerContext>(
        new BoundedChannelOptions(16){SingleReader=true,SingleWriter=true,FullMode=BoundedChannelFullMode.Wait});
    // Protects endpoint/capability registration against owner close and transport shutdown.
    private readonly object sync=new();
    private readonly Dictionary<Guid,WebSelectionEndpoint> endpoints=[];
    private Task? accepting,consuming,shutdown;
    private bool started,closed;
    /// <summary>База протокола только локального интерфейса; слушатель не обслуживает HTML рабочих форм.</summary>
    public Uri BaseUri {get;}
    /// <summary>Создаёт незапущенный транспорт с явно выбранным высоким портом.</summary>
    public LoopbackWebSelectionListener(int port,ILogger<LoopbackWebSelectionListener> logger)
    {
        if(port is <1024 or >65535)throw new ArgumentOutOfRangeException(nameof(port));
        this.logger=logger;BaseUri=new($"http://127.0.0.1:{port}/docview/v1/");listener.Prefixes.Add(BaseUri.AbsoluteUri);
    }
    /// <summary>Привязывает существующий локальный префикс и запускает собственных асинхронных сетевых обработчиков; ошибка привязки явна.</summary>
    public void Start()
    {
        lock(sync){ObjectDisposedException.ThrowIf(closed,this);if(started)return;listener.Start();started=true;
            consuming=ConsumeAsync();accepting=AcceptAsync();}
    }
    /// <summary>Регистрирует один доверенный сеанс приложения и точный источник HTTP(S); возвращённой конечной точкой владеет вызывающая сторона.</summary>
    public WebSelectionEndpoint Register(WebSelectionSession session,Uri origin)
    {
        if(!origin.IsAbsoluteUri||origin.Scheme is not("http" or "https")||origin.UserInfo.Length!=0
            ||origin.AbsolutePath!="/"||origin.Query.Length!=0||origin.Fragment.Length!=0||session.State!=WebSelectionState.Pending)
            throw new ArgumentException("Invalid web selection origin/session.");
        lock(sync)
        {
            ObjectDisposedException.ThrowIf(closed,this);if(!started)throw new InvalidOperationException("Listener is not started.");
            if(endpoints.Count>=16||endpoints.ContainsKey(session.Id))throw new InvalidOperationException("Too many or duplicate endpoints.");
            var endpoint=new WebSelectionEndpoint(this,session,new(BaseUri,$"sessions/{session.Id:D}"),origin.GetLeftPart(UriPartial.Authority));
            endpoints.Add(session.Id,endpoint);return endpoint;
        }
    }
    internal void Release(WebSelectionEndpoint endpoint){lock(sync)endpoints.Remove(endpoint.Session.Id);}

    private async Task AcceptAsync()
    {
        try
        {
            while(!lifetime.IsCancellationRequested)
            {
                var context=await listener.GetContextAsync().ConfigureAwait(false);
                if(!requests.Writer.TryWrite(context))await Respond(context,503,new{version=1,code="busy"},null).ConfigureAwait(false);
            }
        }
        catch(Exception error)when(lifetime.IsCancellationRequested||error is HttpListenerException or ObjectDisposedException)
        {if(!lifetime.IsCancellationRequested)logger.LogError(error,"Web listener stopped: {ExceptionType}",error.GetType().Name);}
        finally{requests.Writer.TryComplete();}
    }
    private async Task ConsumeAsync()
    {
        await foreach(var context in requests.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try{await Handle(context).ConfigureAwait(false);}
            catch(Exception error)
            {logger.LogWarning("Web callback failed: {ExceptionType}",error.GetType().Name);
                try{await Respond(context,500,new{version=1,code="adapter-failure"},null).ConfigureAwait(false);}catch(Exception){context.Response.Abort();}}
        }
    }

    private async Task Handle(HttpListenerContext context)
    {
        var request=context.Request;var raw=request.RawUrl??"";
        if(raw.Length>256||request.Url is null||request.Url.Host!="127.0.0.1"||request.Url.Port!=BaseUri.Port||request.Url.Query.Length!=0)
        {await Error(context,404,"unknown-route").ConfigureAwait(false);return;}
        var parts=request.Url.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length is <4 or >5||parts[0]!="docview"||parts[1]!="v1"||parts[2]!="sessions"||!Guid.TryParseExact(parts[3],"D",out var id))
        {await Error(context,404,"unknown-route").ConfigureAwait(false);return;}
        WebSelectionEndpoint? endpoint;lock(sync)endpoints.TryGetValue(id,out endpoint);
        if(endpoint is null){await Error(context,404,"unknown-session").ConfigureAwait(false);return;}
        string? origin=request.Headers["Origin"];
        if(origin!=endpoint.Origin){await Error(context,403,"origin-denied").ConfigureAwait(false);return;}
        string route=parts.Length==4?"":parts[4];
        if(route is not("" or "result" or "cancel")){await Error(context,404,"unknown-route",origin).ConfigureAwait(false);return;}
        if(request.HttpMethod=="OPTIONS")
        {
            var method=request.Headers["Access-Control-Request-Method"];
            var headers=(request.Headers["Access-Control-Request-Headers"]??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            if(method is not("GET" or "POST")||headers.Any(x=>!x.Equals("Content-Type",StringComparison.OrdinalIgnoreCase)&&!x.Equals("X-DocView-Session",StringComparison.OrdinalIgnoreCase)))
            {await Error(context,403,"preflight-denied",origin).ConfigureAwait(false);return;}
            context.Response.Headers["Access-Control-Allow-Methods"]="GET, POST";
            context.Response.Headers["Access-Control-Allow-Headers"]="Content-Type, X-DocView-Session";
            await Respond(context,204,null,origin).ConfigureAwait(false);return;
        }
        if(!endpoint.Accepts(request.Headers["X-DocView-Session"]))
        {await Error(context,401,"capability-denied",origin).ConfigureAwait(false);return;}
        if(request.HttpMethod=="GET"&&route=="")
        {
            var session=endpoint.Session;await Respond(context,200,new{version=1,sessionId=session.Id,
                kind=session.Context.Kind==LookupKind.Person?"person":"employee",multiple=session.Context.Multiple,state=State(session.State)},origin).ConfigureAwait(false);return;
        }
        if(request.HttpMethod!="POST"||route==""){await Error(context,404,"unknown-route",origin).ConfigureAwait(false);return;}
        if(request.ContentLength64>16384){await Error(context,413,"oversized-payload",origin).ConfigureAwait(false);return;}
        if(!string.Equals(request.ContentType?.Split(';')[0].Trim(),"application/json",StringComparison.OrdinalIgnoreCase))
        {await Error(context,415,"content-type",origin).ConfigureAwait(false);return;}
        byte[] payload;
        using(var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        using(var linked=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,deadline.Token))
        {
            var buffer=new byte[16385];int count=0;
            while(count<buffer.Length)
            {int read=await request.InputStream.ReadAsync(buffer.AsMemory(count),linked.Token).ConfigureAwait(false);if(read==0)break;count+=read;}
            if(count>16384){await Error(context,413,"oversized-payload",origin).ConfigureAwait(false);return;}
            payload=buffer.AsSpan(0,count).ToArray();
        }
        WebSelectionReply reply;
        try
        {
            using var json=JsonDocument.Parse(payload,new(){MaxDepth=8});var root=json.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)throw new JsonException();var names=root.EnumerateObject().Select(x=>x.Name).ToArray();
            if(names.Distinct(StringComparer.Ordinal).Count()!=names.Length||!root.TryGetProperty("version",out var version)||!version.TryGetInt32(out int number)||number!=1)
                throw new JsonException();
            if(route=="cancel")
            {if(names.Length!=1)throw new JsonException();reply=endpoint.Session.Cancel();}
            else
            {
                if(names.Length!=3||!root.TryGetProperty("kind",out var kind)||!root.TryGetProperty("ids",out var ids)||ids.ValueKind!=JsonValueKind.Array||ids.GetArrayLength()>100)
                    throw new JsonException();
                var selection=ids.EnumerateArray().Select(x=>x.GetInt32()).ToArray();
                LookupKind lookup=kind.GetString() switch{"person"=>LookupKind.Person,"employee"=>LookupKind.Employee,_=>throw new JsonException()};
                reply=await endpoint.Session.SubmitAsync(lookup,selection,lifetime.Token).ConfigureAwait(false);
            }
        }
        catch(Exception error)when(error is JsonException or InvalidOperationException or FormatException or OverflowException)
        {await Error(context,400,"invalid-payload",origin).ConfigureAwait(false);return;}
        int status=reply.ErrorCode switch{null=>200,"invalid-payload"=>400,"denied"=>403,"conflict"=>409,"session-ended"=>410,_=>500};
        if(reply.ErrorCode is not null)await Error(context,status,reply.ErrorCode,origin).ConfigureAwait(false);
        else await Respond(context,status,new{version=1,state=State(reply.State)},origin).ConfigureAwait(false);
    }

    private Task Error(HttpListenerContext context,int status,string code,string? origin=null)=>Respond(context,status,new{version=1,code},origin);
    private static string State(WebSelectionState state)=>state.ToString().ToLowerInvariant();
    private async Task Respond(HttpListenerContext context,int status,object? value,string? origin)
    {
        var response=context.Response;response.StatusCode=status;response.KeepAlive=false;
        response.Headers["Cache-Control"]="no-store";response.Headers["X-Content-Type-Options"]="nosniff";
        if(origin is not null){response.Headers["Access-Control-Allow-Origin"]=origin;response.Headers["Vary"]="Origin";}
        byte[] bytes=value is null?[]:JsonSerializer.SerializeToUtf8Bytes(value);response.ContentLength64=bytes.Length;
        if(bytes.Length>0)
        {
            response.ContentType="application/json; charset=utf-8";
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,deadline.Token);
            await response.OutputStream.WriteAsync(bytes,linked.Token).ConfigureAwait(false);
        }
        response.Close();
    }

    /// <summary>Прекращает приём, аннулирует возможности доступа и дожидается обеих собственных задач; одновременные вызовы разделяют очистку.</summary>
    public ValueTask DisposeAsync(){lock(sync)return new(shutdown??=ShutdownAsync());}
    private async Task ShutdownAsync()
    {
        WebSelectionEndpoint[] owned;Task? accept,consume;
        lock(sync){closed=true;owned=endpoints.Values.ToArray();endpoints.Clear();accept=accepting;consume=consuming;}
        await lifetime.CancelAsync().ConfigureAwait(false);listener.Abort();requests.Writer.TryComplete();
        foreach(var endpoint in owned)await endpoint.DisposeAsync().ConfigureAwait(false);
        if(accept is not null)await accept.ConfigureAwait(false);if(consume is not null)await consume.ConfigureAwait(false);listener.Close();
    }
}
