using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Event-driven, bounded support notifications owned by the common logging provider.</summary>
/// <remarks>Concurrent log producers propose Error/Critical reports; one consumer sends sequentially. Admission
/// suppresses a category/event/template/exception-type repeat for ten minutes and permits three reports/minute.
/// No raw exception is retained after admission/capture, no periodic timer, retry or attachment. Delivery has a
/// ten-second deadline; shutdown drains for three seconds then cancels. Transport failure stays a local Warning.
/// SMTP never runs on the caller/Dispatcher. Tests inject a transport/clock; production composition supplies MailKit.</remarks>
internal sealed class ProductionErrorEmailQueue:IAsyncDisposable
{
    private readonly Channel<ErrorEmailReport> reports=Channel.CreateBounded<ErrorEmailReport>(new BoundedChannelOptions(16)
        {SingleReader=true,SingleWriter=false,FullMode=BoundedChannelFullMode.Wait,AllowSynchronousContinuations=false});
    private readonly IErrorEmailTransport transport;
    private readonly ILogger logger;
    private readonly TimeProvider clock;
    private readonly TimeSpan sendDeadline,shutdownDeadline;
    private readonly CancellationTokenSource lifetime=new();
    private readonly Task consumer;
    // Protects bounded dedup/rate admission and the single shutdown task, never a network operation.
    private readonly object admission=new();
    private readonly Dictionary<string,DateTimeOffset> repeats=new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> admissions=new();
    private Task? shutdown;
    private int stopped;
    private long suppressed,rejected,sent,failed;
    internal long Suppressed=>Interlocked.Read(ref suppressed);
    internal long Rejected=>Interlocked.Read(ref rejected);
    internal long Sent=>Interlocked.Read(ref sent);
    internal long Failed=>Interlocked.Read(ref failed);
    /// <summary>Creates the sole owned consumer; common provider supplies a safe internal logger during file drain.</summary>
    internal ProductionErrorEmailQueue(IErrorEmailTransport transport,ILogger logger,TimeProvider? clock=null,
        TimeSpan? sendDeadline=null,TimeSpan? shutdownDeadline=null)
    {
        this.transport=transport;this.logger=logger;this.clock=clock??TimeProvider.System;
        this.sendDeadline=sendDeadline??TimeSpan.FromSeconds(10);this.shutdownDeadline=shutdownDeadline??TimeSpan.FromSeconds(3);
        consumer=Task.Run(ConsumeAsync);
    }
    /// <summary>Reserves bounded rate/dedup admission, detaches full stacks and enqueues without waiting for SMTP.</summary>
    internal void Publish(string category,LogLevel level,EventId eventId,SafeLogState state,Exception? error,Guid instance)
    {
        if(level is not (LogLevel.Error or LogLevel.Critical))return;
        lock(admission)
        {
            if(stopped!=0){Interlocked.Increment(ref rejected);return;}
            var now=clock.GetUtcNow();
            foreach(string key in repeats.Where(x=>now-x.Value>=TimeSpan.FromMinutes(10)).Select(x=>x.Key).ToArray())repeats.Remove(key);
            while(admissions.TryPeek(out var oldest)&&now-oldest>=TimeSpan.FromMinutes(1))admissions.Dequeue();
            string fingerprint=$"{category}|{eventId.Id}|{state}|{error?.GetType().FullName}";
            if(repeats.ContainsKey(fingerprint)||admissions.Count>=3){Interlocked.Increment(ref suppressed);return;}
            if(repeats.Count>=128)repeats.Remove(repeats.MinBy(x=>x.Value).Key);
            repeats[fingerprint]=now;admissions.Enqueue(now);
        }
        try
        {
            var report=ErrorEmailReport.Capture(category,level,eventId,state,error);
            var context=new Dictionary<string,string>(report.Context,StringComparer.Ordinal)
                {["ApplicationInstanceId"]=instance.ToString(),["ProcessId"]=Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                 ["Version"]=typeof(ProductionErrorEmailQueue).Assembly.GetName().Version?.ToString()??"Unknown"};
            if(!reports.Writer.TryWrite(report with{Context=context}))Interlocked.Increment(ref rejected);
        }
        catch(Exception captureError)
        {
            Interlocked.Increment(ref rejected);
            logger.LogWarning(new EventId(1100,"ErrorReportRejected"),"Support diagnostic rejected: {ExceptionType}",captureError.GetType().Name);
        }
    }
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach(var report in reports.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);deadline.CancelAfter(sendDeadline);
                Task? attempt=null;
                try
                {
                    attempt=transport.SendAsync(report,deadline.Token);
                    await attempt.WaitAsync(deadline.Token).ConfigureAwait(false);Interlocked.Increment(ref sent);
                    logger.LogInformation(new EventId(1101,"ErrorReportSent"),"Support diagnostic delivered: {ReportId}",report.ReportId);
                }
                catch(Exception error)
                {
                    Interlocked.Increment(ref failed);
                    logger.LogWarning(new EventId(1102,"ErrorReportDeliveryFailed"),"Support diagnostic delivery failed: {ReportId}, {ExceptionType}",report.ReportId,error.GetType().Name);
                    if(attempt is {IsCompleted:false})
                    {
                        // A violating adapter cannot create unbounded parallel sends. Retain/observe its task and stop this consumer.
                        _=attempt.ContinueWith(t=>{_ = t.Exception;},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
                        Interlocked.Exchange(ref stopped,1);reports.Writer.TryComplete();break;
                    }
                }
            }
        }
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        finally{while(reports.Reader.TryRead(out _))Interlocked.Increment(ref rejected);}
    }
    /// <summary>Stops producers once, drains/cancels the owned consumer, and exposes final counters locally.</summary>
    public ValueTask DisposeAsync()
    {
        lock(admission)
        {
            return new(shutdown??=StopAsync());
        }
    }
    private async Task StopAsync()
    {
        Interlocked.Exchange(ref stopped,1);reports.Writer.TryComplete();lifetime.CancelAfter(shutdownDeadline);
        await consumer.ConfigureAwait(false);
        logger.LogInformation(new EventId(1103,"ErrorReportsDrained"),
            "Support diagnostics drained; sent {SentCount}, failed {FailureCount}, suppressed {SuppressedCount}, rejected {RejectedCount}",Sent,Failed,Suppressed,Rejected);
        lifetime.Dispose();
    }
}
