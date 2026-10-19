using System.Threading.Channels;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Application;

/// <summary>Captured person/employee lookup intent; its revision and document origin never come from a web callback.</summary>
public sealed record WebSelectionContext(LookupKind Kind,bool Multiple,long DraftRevision,DocumentReadContext? DocumentContext=null,int? DocumentId=null);

/// <summary>Rechecks every proposed ID against the captured authorized lookup; returning values never grants document permissions.</summary>
public interface IWebSelectionValidator
{
    /// <summary>Returns true only when all IDs remain selectable under the captured context; owns no UI or transport state.</summary>
    /// <remarks>Implementation must honor cancellation and finite dependency deadlines. No mutation, caption trust or implicit first selection.</remarks>
    Task<bool> ValidateAsync(WebSelectionContext context,IReadOnlyList<int> ids,CancellationToken token);
}

/// <summary>Terminal and pending states of one finite desktop selection session.</summary>
public enum WebSelectionState
{
    /// <summary>Awaiting an authorized result.</summary>
    Pending,
    /// <summary>Exactly one authorized immutable selection was accepted.</summary>
    Completed,
    /// <summary>The page or owning draft/window cancelled before completion.</summary>
    Cancelled,
    /// <summary>The finite session lifetime ended.</summary>
    Expired
}

/// <summary>Safe application response, independent of HTTP status codes and browser engine.</summary>
public sealed record WebSelectionReply(WebSelectionState State,string? ErrorCode=null);

/// <summary>Immutable terminal selection delivered once to the owning still-current desktop draft.</summary>
public sealed record WebSelectionResult(WebSelectionState State,IReadOnlyList<int> Ids);

/// <summary>Owner of one lookup session; dispose invalidates callbacks and observes a terminal result.</summary>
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
    /// <summary>Opaque routing identity; it does not replace the transport's capability token.</summary>
    public Guid Id {get;}=Guid.NewGuid();
    /// <summary>Trusted desktop context captured before opening the web page.</summary>
    public WebSelectionContext Context {get;}
    /// <summary>Current state after checking the finite deadline.</summary>
    public WebSelectionState State {get{lock(sync){Expire();return result.State;}}}
    internal WebSelectionSession(WebSelectionBroker broker,WebSelectionContext context,TimeProvider time,TimeSpan lifetime)
    {this.broker=broker;Context=context;this.time=time;expires=time.GetUtcNow()+lifetime;}

    /// <summary>Waits for one owned result; owner cancellation invalidates the session before propagating cancellation.</summary>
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

    /// <summary>Queues a bounded proposed selection; retries of the same accepted set are idempotent.</summary>
    public Task<WebSelectionReply> SubmitAsync(LookupKind kind,IReadOnlyList<int> ids,CancellationToken token)
    {
        if(kind!=Context.Kind||ids.Count>100||!Context.Multiple&&ids.Count>1||ids.Any(x=>x<=0)||ids.Distinct().Count()!=ids.Count)
            return Task.FromResult(new WebSelectionReply(State,"invalid-payload"));
        return broker.SubmitAsync(this,ids.ToArray(),token);
    }

    /// <summary>Cancels pending selection; cancellation never replaces an already accepted result.</summary>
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
    /// <summary>Invalidates pending work and removes the session from the bounded broker registry.</summary>
    public ValueTask DisposeAsync(){lock(sync){if(released)return ValueTask.CompletedTask;released=true;Cancel();}broker.Release(this);return ValueTask.CompletedTask;}
}

/// <summary>Bounded single-consumer callback validation, shared by the desktop/web listener's lookup sessions.</summary>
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
    /// <summary>Starts one owned async consumer without accepting unauthenticated transport requests itself.</summary>
    public WebSelectionBroker(IWebSelectionValidator validator,TimeProvider? time=null,ILogger<WebSelectionBroker>? logger=null)
    {this.validator=validator;this.time=time??TimeProvider.System;this.logger=logger??NullLogger<WebSelectionBroker>.Instance;consumer=ConsumeAsync();}

    /// <summary>Creates a finite trusted lookup context; the transport adds origin/capability separately.</summary>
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
    /// <summary>Refuses new sessions, invalidates pending callbacks and drains the owned consumer exactly once.</summary>
    public ValueTask DisposeAsync(){lock(sync)return new(shutdown??=Task.Run(ShutdownAsync));}
    private async Task ShutdownAsync()
    {
        WebSelectionSession[] owned;lock(sync){closed=true;owned=sessions.ToArray();sessions.Clear();queue.Writer.TryComplete();}
        foreach(var session in owned)session.Cancel();await lifetime.CancelAsync().ConfigureAwait(false);await consumer.ConfigureAwait(false);
    }
    private sealed record Proposal(Guid OperationId,WebSelectionSession Session,int[] Ids,TaskCompletionSource<WebSelectionReply> Reply,CancellationToken Token);
}
