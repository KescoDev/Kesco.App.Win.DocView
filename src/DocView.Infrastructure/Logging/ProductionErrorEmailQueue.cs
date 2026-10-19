using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Событийные ограниченные уведомления поддержки во владении общего поставщика журналирования.</summary>
/// <remarks>Concurrent log producers propose Error/Critical reports; one consumer sends sequentially. Admission
/// suppresses host/user/function/subject repeats for twenty minutes and permits three reports/minute.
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
    private readonly Dictionary<string,DateTimeOffset> repeats=new(StringComparer.InvariantCultureIgnoreCase);
    private readonly bool domainPresent = LegacyErrorMailPolicy60.DomainPresent();
    private readonly Queue<DateTimeOffset> admissions=new();
    private Task? shutdown;
    private int stopped;
    private long suppressed,rejected,sent,failed;
    internal long Suppressed=>Interlocked.Read(ref suppressed);
    internal long Rejected=>Interlocked.Read(ref rejected);
    internal long Sent=>Interlocked.Read(ref sent);
    internal long Failed=>Interlocked.Read(ref failed);
    /// <summary>Создаёт единственного собственного обработчика; общий поставщик предоставляет безопасный внутренний журнал на время завершения файловой записи.</summary>
    internal ProductionErrorEmailQueue(IErrorEmailTransport transport,ILogger logger,TimeProvider? clock=null,
        TimeSpan? sendDeadline=null,TimeSpan? shutdownDeadline=null)
    {
        this.transport=transport;this.logger=logger;this.clock=clock??TimeProvider.System;
        this.sendDeadline=sendDeadline??TimeSpan.FromSeconds(10);this.shutdownDeadline=shutdownDeadline??TimeSpan.FromSeconds(3);
        consumer=Task.Run(ConsumeAsync);
    }
    /// <summary>Резервирует ограниченный допуск частоты и дубликатов, отделяет полные стеки и ставит в очередь без ожидания SMTP.</summary>
    internal void Publish(string category,LogLevel level,EventId eventId,SafeLogState state,Exception? error,Guid instance)
    {
        if (!LegacyErrorMailPolicy60.Allows(level,eventId,state,error,domainPresent)) return;
        lock(admission)
        {
            if(stopped!=0){Interlocked.Increment(ref rejected);return;}
            var now=clock.GetUtcNow();
            foreach(string key in repeats.Where(x=>now-x.Value>=TimeSpan.FromMinutes(20)).Select(x=>x.Key).ToArray())repeats.Remove(key);
            while(admissions.TryPeek(out var oldest)&&now-oldest>=TimeSpan.FromMinutes(1))admissions.Dequeue();
            var method = error is null ? null : new System.Diagnostics.StackTrace(error,false).GetFrame(0)?.GetMethod();
            string function = method is System.Reflection.MethodBase frame ? $"{frame.DeclaringType?.FullName}.{frame.Name}" : category;
            string subject = LegacyErrorEmailFormatter.Subject(new(Guid.Empty,now,category,level,eventId.Id,state.ToString(),new Dictionary<string,string>(),""));
            // Ошибка ключа пользователя исходной системы читает Computer дважды; значения текста и идентификаторы событий не определяют дубликат.
            string fingerprint=$"{Environment.MachineName}\n{Environment.MachineName}\n{function}\n{subject}";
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
                        // Нарушающий договор адаптер не может создавать неограниченные параллельные отправки. Удерживаем и наблюдаем его задачу, останавливаем этот обработчик.
                        _=attempt.ContinueWith(t=>{_ = t.Exception;},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
                        Interlocked.Exchange(ref stopped,1);reports.Writer.TryComplete();break;
                    }
                }
            }
        }
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        finally{while(reports.Reader.TryRead(out _))Interlocked.Increment(ref rejected);}
    }
    /// <summary>Однократно останавливает отправителей, завершает или отменяет собственного обработчика и локально предоставляет окончательные счётчики.</summary>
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
