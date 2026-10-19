using System.Threading.Channels;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Application;

/// <summary>Зафиксированное намерение выбора лица или сотрудника; его версия и источник документа не поступают из веб-ответа.</summary>
public sealed record WebSelectionContext(LookupKind Kind,bool Multiple,long DraftRevision,DocumentReadContext? DocumentContext=null,int? DocumentId=null);

/// <summary>Перепроверяет все предложенные идентификаторы по зафиксированному разрешённому поиску; возврат значений не даёт прав документа.</summary>
public interface IWebSelectionValidator
{
    /// <summary>Возвращает true, только если все идентификаторы всё ещё доступны для выбора в зафиксированном контексте; состоянием интерфейса и транспорта не владеет.</summary>
    /// <remarks>Implementation must honor cancellation and finite dependency deadlines. No mutation, caption trust or implicit first selection.</remarks>
    Task<bool> ValidateAsync(WebSelectionContext context,IReadOnlyList<int> ids,CancellationToken token);
}

/// <summary>Конечные и ожидающие состояния одного ограниченного сеанса выбора рабочего приложения.</summary>
public enum WebSelectionState
{
    /// <summary>Ожидается разрешённый результат.</summary>
    Pending,
    /// <summary>Принят ровно один разрешённый неизменный выбор.</summary>
    Completed,
    /// <summary>Страница либо владеющие черновик или окно отменили действие до завершения.</summary>
    Cancelled,
    /// <summary>Конечный срок сеанса истёк.</summary>
    Expired
}

/// <summary>Безопасный ответ приложения, независимый от кодов HTTP и движка браузера.</summary>
public sealed record WebSelectionReply(WebSelectionState State,string? ErrorCode=null);

/// <summary>Неизменный окончательный выбор, однократно переданный владеющему им всё ещё актуальному черновику приложения.</summary>
public sealed record WebSelectionResult(WebSelectionState State,IReadOnlyList<int> Ids);

/// <summary>Владелец сеанса выбора; освобождение аннулирует обратные вызовы и наблюдает конечный результат.</summary>
/// <remarks>Transport owns tokens/origins. This application object owns only captured business scope and result state.
/// Lifetime defaults to two minutes through injected TimeProvider. No polling timer; expiry is checked on calls
/// and while the owner awaits the result. Broker serializes callback validation and observes its consumer task.</remarks>
public sealed class WebSelectionSession:IAsyncDisposable
{
    private readonly WebSelectionBroker broker;
    private readonly TimeProvider time;
    private readonly DateTimeOffset expires;
    // Protects the single terminal result from cancellation/expiry racing asynchronous validation.
    private readonly object sync=new();
    private readonly TaskCompletionSource<WebSelectionResult> completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WebSelectionResult result=new(WebSelectionState.Pending,[]);
    private bool released;
    /// <summary>Непрозрачный идентификатор маршрута; не заменяет токен возможностей транспорта.</summary>
    public Guid Id {get;}=Guid.NewGuid();
    /// <summary>Доверенный контекст приложения, зафиксированный до открытия веб-страницы.</summary>
    public WebSelectionContext Context {get;}
    /// <summary>Текущее состояние после проверки конечного срока.</summary>
    public WebSelectionState State {get{lock(sync){Expire();return result.State;}}}
    internal WebSelectionSession(WebSelectionBroker broker,WebSelectionContext context,TimeProvider time,TimeSpan lifetime)
    {this.broker=broker;Context=context;this.time=time;expires=time.GetUtcNow()+lifetime;}

    /// <summary>Ожидает один управляемый результат; отмена владельца аннулирует сеанс до передачи отмены дальше.</summary>
    public async Task<WebSelectionResult> WaitAsync(CancellationToken token)
    {
        lock(sync)Expire();var remaining=expires-time.GetUtcNow();
        try
        {
            if(remaining<=TimeSpan.Zero){lock(sync)Expire();return await completion.Task.ConfigureAwait(false);}
            var value=await completion.Task.WaitAsync(remaining,time,token).ConfigureAwait(false);
            return value with{Ids=value.Ids.ToArray()};
        }
        catch(TimeoutException){lock(sync){Set(new(WebSelectionState.Expired,[]));return result;}}
        catch(OperationCanceledException)when(token.IsCancellationRequested){Cancel();throw;}
    }

    /// <summary>Ставит ограниченный предложенный выбор в очередь; повтор того же принятого набора идемпотентен.</summary>
    public Task<WebSelectionReply> SubmitAsync(LookupKind kind,IReadOnlyList<int> ids,CancellationToken token)
    {
        if(kind!=Context.Kind||ids.Count>100||!Context.Multiple&&ids.Count>1||ids.Any(x=>x<=0)||ids.Distinct().Count()!=ids.Count)
            return Task.FromResult(new WebSelectionReply(State,"invalid-payload"));
        return broker.SubmitAsync(this,ids.ToArray(),token);
    }

    /// <summary>Отменяет ожидающий выбор; отмена не заменяет уже принятый результат.</summary>
    public WebSelectionReply Cancel(){lock(sync){Expire();if(result.State==WebSelectionState.Pending)Set(new(WebSelectionState.Cancelled,[]));return new(result.State);}}
    internal WebSelectionReply? Check(int[] ids)
    {
        lock(sync)
        {
            Expire();return result.State switch
            {
                WebSelectionState.Pending=>null,
                WebSelectionState.Completed=>new(result.State,result.Ids.SequenceEqual(ids)?null:"conflict"),
                _=>new(result.State,"session-ended")
            };
        }
    }
    internal WebSelectionReply Accept(int[] ids)
    {
        lock(sync){var existing=Check(ids);if(existing is not null)return existing;Set(new(WebSelectionState.Completed,ids.ToArray()));return new(result.State);}
    }
    private void Expire(){if(result.State==WebSelectionState.Pending&&time.GetUtcNow()>=expires)Set(new(WebSelectionState.Expired,[]));}
    private void Set(WebSelectionResult value){if(result.State!=WebSelectionState.Pending)return;result=value;completion.TrySetResult(value);}
    /// <summary>Аннулирует ожидающую работу и удаляет сеанс из ограниченного реестра посредника.</summary>
    public ValueTask DisposeAsync(){lock(sync){if(released)return ValueTask.CompletedTask;released=true;Cancel();}broker.Release(this);return ValueTask.CompletedTask;}
}

/// <summary>Ограниченная проверка обратных вызовов единственным обработчиком, общая для сеансов выбора слушателя приложения и веб-форм.</summary>
/// <remarks>At most sixteen live sessions and sixteen queued proposals. Producers await backpressure/results;
/// one consumer validates IDs using captured scope, never HTTP-provided authority. Each proposal has a ten-second
/// cooperative dependency deadline. Lifetime cancels/drains the queue; no retries or unobserved background work.
/// Validation may run on any thread and captures no WPF Dispatcher.</remarks>
public sealed class WebSelectionBroker:IAsyncDisposable
{
    private readonly IWebSelectionValidator validator;
    private readonly TimeProvider time;
    private readonly ILogger<WebSelectionBroker> logger;
    private readonly Channel<Proposal> queue=Channel.CreateBounded<Proposal>(new BoundedChannelOptions(16){SingleReader=true,FullMode=BoundedChannelFullMode.Wait});
    private readonly CancellationTokenSource lifetime=new();
    // Protects bounded registry/closing state; no external dependency executes while this lock is held.
    private readonly object sync=new();
    private readonly HashSet<WebSelectionSession> sessions=[];
    private readonly Task consumer;
    private Task? shutdown;
    private bool closed;
    /// <summary>Запускает один управляемый асинхронный обработчик, самостоятельно не принимая неаутентифицированные транспортные запросы.</summary>
    public WebSelectionBroker(IWebSelectionValidator validator,TimeProvider? time=null,ILogger<WebSelectionBroker>? logger=null)
    {this.validator=validator;this.time=time??TimeProvider.System;this.logger=logger??NullLogger<WebSelectionBroker>.Instance;consumer=ConsumeAsync();}

    /// <summary>Создаёт ограниченный доверенный контекст выбора; транспорт отдельно добавляет источник и возможность доступа.</summary>
    public WebSelectionSession Create(WebSelectionContext context,TimeSpan? lifetime=null)
    {
        var duration=lifetime??TimeSpan.FromMinutes(2);
        if(context.Kind is not(LookupKind.Person or LookupKind.Employee)||context.DraftRevision<0
            ||context.DocumentId is <=0||(context.DocumentContext is null)!=(context.DocumentId is null)
            ||duration<=TimeSpan.Zero||duration>TimeSpan.FromMinutes(5))throw new ArgumentException("Invalid selection context.");
        lock(sync){ObjectDisposedException.ThrowIf(closed,this);if(sessions.Count>=16)throw new InvalidOperationException("Too many web selections.");
            var session=new WebSelectionSession(this,context,time,duration);sessions.Add(session);
            logger.LogInformation("Web selection created: session {SessionId}, kind {Kind}, lifetime {LifetimeSeconds} seconds",session.Id,context.Kind,duration.TotalSeconds);
            return session;}
    }
    internal async Task<WebSelectionReply> SubmitAsync(WebSelectionSession session,int[] ids,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();bool ended;lock(sync)ended=closed||!sessions.Contains(session);
        if(ended)return new(session.State,"session-ended");
        var immediate=session.Check(ids);if(immediate is not null)return immediate;
        var reply=new TaskCompletionSource<WebSelectionReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);
        await queue.Writer.WriteAsync(new(Guid.NewGuid(),session,ids,reply,linked.Token),linked.Token).ConfigureAwait(false);
        return await reply.Task.WaitAsync(linked.Token).ConfigureAwait(false);
    }
    internal void Release(WebSelectionSession session){lock(sync)sessions.Remove(session);}
    private async Task ConsumeAsync()
    {
        await foreach(var proposal in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var watch=Stopwatch.StartNew();string outcome="failed";
            using var scope=logger.BeginScope(new Dictionary<string,object>{{"OperationId",proposal.OperationId},
                {"Operation","WebSelectionValidate"},{"SessionId",proposal.Session.Id}});
            logger.LogDebug("Web selection validation started: kind {Kind}",proposal.Session.Context.Kind);
            try
            {
                proposal.Token.ThrowIfCancellationRequested();var existing=proposal.Session.Check(proposal.Ids);
                if(existing is not null){outcome="terminal";proposal.Reply.TrySetResult(existing);continue;}
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10),time);
                using var linked=CancellationTokenSource.CreateLinkedTokenSource(proposal.Token,deadline.Token);
                bool allowed=await validator.ValidateAsync(proposal.Session.Context,proposal.Ids,linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
                outcome=allowed?"accepted":"denied";
                proposal.Reply.TrySetResult(allowed?proposal.Session.Accept(proposal.Ids):new(proposal.Session.State,"denied"));
            }
            catch(OperationCanceledException){outcome="cancelled";proposal.Reply.TrySetCanceled(proposal.Token.IsCancellationRequested?proposal.Token:new CancellationToken(true));}
            catch(Exception error){logger.LogWarning("Web selection adapter failed: {ExceptionType}",error.GetType().Name);
                proposal.Reply.TrySetResult(new(proposal.Session.State,"adapter-failure"));}
            finally{logger.LogInformation("Web selection validation ended: {Outcome}, elapsed {ElapsedMs} ms",outcome,watch.ElapsedMilliseconds);}
        }
    }
    /// <summary>Отклоняет новые сеансы, аннулирует ожидающие обратные вызовы и ровно один раз дожидается своего обработчика.</summary>
    public ValueTask DisposeAsync(){lock(sync)return new(shutdown??=Task.Run(ShutdownAsync));}
    private async Task ShutdownAsync()
    {
        WebSelectionSession[] owned;lock(sync){closed=true;owned=sessions.ToArray();sessions.Clear();queue.Writer.TryComplete();}
        foreach(var session in owned)session.Cancel();await lifetime.CancelAsync().ConfigureAwait(false);await consumer.ConfigureAwait(false);
    }
    private sealed record Proposal(Guid OperationId,WebSelectionSession Session,int[] Ids,TaskCompletionSource<WebSelectionReply> Reply,CancellationToken Token);
}
