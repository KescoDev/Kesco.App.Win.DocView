using DocView.Application;
using DocView.Browser.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Сеансы выбора приложения только через cookie и повторная проверка справочников.</summary>
/// <remarks>No HTTP listener, port or URL ACL is needed. Desktop draft owners close their views/endpoints
/// before runtime shutdown. Each cookie reply belongs to one captured session and exact page origin.</remarks>
public sealed class DesktopWebSelectionRuntime : IAsyncDisposable
{
    private readonly IReadOnlySet<string> origins;
    private readonly ILogger logger;
    // Protects startup/shutdown publication; cancellation and native prefix operations never run inside this lock.
    private readonly object sync = new();
    private Task<bool>? startup;
    private Task? shutdown;
    private bool closed;
    private int available;
    private readonly Dictionary<Guid, WebSelectionEndpoint> cookieEndpoints = [];
    /// <summary>Заимствованный ограниченный посредник Application, общий для HTTP и встроенных стандартных потоков; вызывающая сторона напрямую не освобождает.</summary>
    public WebSelectionBroker Broker { get; }
    /// <summary>True после доступности регистрации cookie-сеансов; готовность рабочей страницы не подразумевается.</summary>
    public bool IsAvailable => Volatile.Read(ref available) == 1;

    /// <summary>Создаёт бездействующий транспорт и владеет посредником переданной проверки; проверка и фабрика журнала остаются заимствованными.</summary>
    public DesktopWebSelectionRuntime(WebFormConfiguration configuration, IWebSelectionValidator validator, ILoggerFactory logging)
    {
        origins = new HashSet<string>(configuration.AllowedOrigins, StringComparer.Ordinal); logger = logging.CreateLogger<DesktopWebSelectionRuntime>();
        Broker = new(validator, logger: logging.CreateLogger<WebSelectionBroker>());
        // Прежние средства выбора отвечают только через cookie и stdin. HTTP.sys и настроенный порт не нужны.
    }
    /// <summary>Однократно пытается запуститься без блокировки интерфейса; недоступная конфигурация и привязка явно дают false.</summary>
    public async Task<bool> StartAsync(CancellationToken token = default)
    {
        Task<bool> owned;
        lock (sync) { ObjectDisposedException.ThrowIf(closed, this); owned = startup ??= Task.Run(StartCore); }
        return await owned.WaitAsync(token).ConfigureAwait(false);
    }
    private bool StartCore()
    {
        Volatile.Write(ref available, 1); logger.LogInformation("Legacy cookie selection transport ready; no HTTP listener"); return true;
    }
    /// <summary>Создаёт возможность доступа только для ожидающего сеанса приложения и явно разрешённого адреса страницы.</summary>
    /// <remarks>Caller owns/disposes endpoint on draft edits/close; registration canonicalizes the page to its HTTP(S) authority, never opens a browser or grants database authority.</remarks>
    public WebSelectionEndpoint Register(WebSelectionSession session, Uri origin)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (!IsAvailable) throw new InvalidOperationException("Web selection transport is unavailable.");
            if (!BrowserOrigins.AllowsNavigation(origin.AbsoluteUri, origins)) throw new ArgumentException("Web selection origin is not configured.", nameof(origin));
            if (cookieEndpoints.Count >= 16 || cookieEndpoints.ContainsKey(session.Id)) throw new InvalidOperationException("Too many or duplicate cookie endpoints.");
            var endpoint = new WebSelectionEndpoint(session, origin.GetLeftPart(UriPartial.Authority), ReleaseCookieEndpoint);
            cookieEndpoints.Add(session.Id, endpoint); return endpoint;
        }
    }
    private void ReleaseCookieEndpoint(WebSelectionEndpoint endpoint) { lock (sync) cookieEndpoints.Remove(endpoint.Session.Id); }
    /// <summary>Отклоняет конечные точки, дожидается запуска, завершает слушатель и сеансы и однократно закрывает общего посредника.</summary>
    public ValueTask DisposeAsync()
    {
        lock (sync) { closed = true; Volatile.Write(ref available, 0); return new(shutdown ??= Task.Run(ShutdownAsync)); }
    }
    private async Task ShutdownAsync()
    {
        Task<bool>? started; lock (sync) started = startup;
        try { if (started is not null) await started.ConfigureAwait(false); }
        finally
        {
            Volatile.Write(ref available, 0);
            try
            {
                WebSelectionEndpoint[] endpoints; lock (sync) endpoints = cookieEndpoints.Values.ToArray();
                foreach (var endpoint in endpoints) await endpoint.DisposeAsync().ConfigureAwait(false);
            }
            finally { await Broker.DisposeAsync().ConfigureAwait(false); }
        }
    }
}
