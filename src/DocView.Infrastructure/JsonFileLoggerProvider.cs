using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Serilog.Formatting;
using Serilog.Formatting.Json;
using Serilog.Sinks.Async;

namespace DocView.Infrastructure;

/// <summary>Common Microsoft logging provider backed by Serilog's bounded async and rolling JSON file sinks.</summary>
/// <remarks>Composition injects ILogger throughout DocView. One daily/size-rolled collection spans runs;
/// ApplicationInstanceId/ProcessId distinguish them. Producers never wait for disk. Normal window close awaits
/// off-Dispatcher drain before HWND closure. Overload/failure/deadline counters are observable and never mask
/// an application exception. Raw exception messages/state objects never reach Serilog. No static logger, polling,
/// network collector or per-feature file. Policy is immutable for the process lifetime.</remarks>
public sealed class JsonFileLoggerProvider:ILoggerProvider,ISupportExternalScope,IAsyncDisposable
{
    private readonly DocViewLoggingOptions options;
    private readonly Logger engine;
    private readonly SerilogLoggerProvider bridge;
    private readonly CollectorHealth health=new();
    private readonly ProductionErrorEmailQueue? mail;
    private IExternalScopeProvider scopes=new LoggerExternalScopeProvider();
    // Publishes one shutdown task; disk cleanup occurs outside the lock on its owned background task.
    private readonly object sync=new();
    private Task? shutdown;
    private int stopped;
    private long rejected;
    /// <summary>Non-secret correlation distinguishing this run in the common collection.</summary>
    public Guid ApplicationInstanceId{get;}=Guid.NewGuid();
    /// <summary>First daily path; date/size rolls create further docview-*.jsonl files in the same directory.</summary>
    public string FilePath{get;}
    /// <summary>Events dropped by saturation/stopped/invalid producers; sink failures have a separate counter.</summary>
    public long DroppedCount=>Interlocked.Read(ref rejected)+health.Dropped;
    /// <summary>Observed sink failure count, without raw error messages.</summary>
    public long WriteFailureCount=>health.Failures;
    /// <summary>Safe last failure type/code, excluding paths, event text and credentials.</summary>
    public string? LastWriteError=>health.LastError;
    /// <summary>True if drain exceeded its deadline; the outstanding task still observes errors.</summary>
    public bool ShutdownTimedOut{get;private set;}
    /// <summary>Successfully delivered production diagnostics, excluding suppressed repeats.</summary>
    public long EmailSentCount=>mail?.Sent??0;
    /// <summary>Failed SMTP attempts; failures stay local and are never automatically retried.</summary>
    public long EmailFailureCount=>mail?.Failed??0;
    /// <summary>Repeat/rate suppressed notifications; their local error events are still collected.</summary>
    public long EmailSuppressedCount=>mail?.Suppressed??0;
    /// <summary>Compatibility constructor; desktop composition supplies the loaded common policy.</summary>
    public JsonFileLoggerProvider(string directory):this(new DocViewLoggingOptions{Directory=directory}){}
    /// <summary>Creates the standard sink pipeline before displaying WPF; caller owns bounded shutdown.</summary>
    public JsonFileLoggerProvider(DocViewLoggingOptions options):this(options,null,null){}
    // Deterministic tests inject a synthetic transport/blocked sink; desktop configuration cannot activate these hooks.
    internal JsonFileLoggerProvider(DocViewLoggingOptions options,IErrorEmailTransport? transport,ILogEventSink? testSink=null)
    {
        options.Validate();this.options=options with{Levels=new Dictionary<string,LogLevel>(options.Levels,StringComparer.OrdinalIgnoreCase)};
        string pattern=Path.Combine(options.Directory,"docview-.jsonl");FilePath=Path.Combine(options.Directory,$"docview-{DateTime.Now:yyyyMMdd}.jsonl");
        bool fileReady=testSink is not null||PrepareFile();
        engine=new LoggerConfiguration().MinimumLevel.Verbose()
            .Enrich.WithProperty("Application","DocView").Enrich.WithProperty("ApplicationInstanceId",ApplicationInstanceId)
            .Enrich.WithProperty("ProcessId",Environment.ProcessId)
            .WriteTo.Async(s=>s.Fallible(file=>
                {
                    if(testSink is not null)file.Sink(testSink);
                    else if(fileReady)file.File(new UtcJsonFormatter(),pattern,rollingInterval:RollingInterval.Day,
                        fileSizeLimitBytes:options.FileSizeLimitBytes,rollOnFileSizeLimit:true,retainedFileCountLimit:options.RetainedFileCount,
                        retainedFileTimeLimit:TimeSpan.FromDays(options.RetentionDays),shared:true,buffered:false);
                },health),
                bufferSize:options.QueueCapacity,blockWhenFull:false,monitor:health).CreateLogger();
        bridge=new(engine,dispose:false);
        if(transport is not null||options.ErrorMail is not null)
            mail=new(transport??new SmtpErrorEmailTransport(options.ErrorMail!),
                new Sink(this,bridge.CreateLogger("DocView.ErrorNotifications"),options.MinimumFor("DocView.ErrorNotifications"),"DocView.ErrorNotifications",true));
    }
    /// <summary>Checks the startup destination before WPF; an unavailable collector must not prevent application startup.</summary>
    private bool PrepareFile()
    {
        try
        {
            System.IO.Directory.CreateDirectory(options.Directory);
            using var probe=new FileStream(FilePath,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete);return true;
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {health.Record(error.GetType().Name);return false;}
    }
    /// <inheritdoc />
    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName)
    {
        if(string.IsNullOrWhiteSpace(categoryName)||categoryName.Length>256)throw new ArgumentException("Invalid logger category.",nameof(categoryName));
        return new Sink(this,bridge.CreateLogger(categoryName),options.MinimumFor(categoryName),categoryName);
    }
    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider)=>scopes=scopeProvider;
    /// <summary>Requests off-UI shutdown without a synchronous disk flush; composition also awaits DisposeAsync.</summary>
    public void Dispose(){_ = BeginShutdown();}
    /// <summary>Awaits the single observed drain for at most the configured deadline; no synchronous UI waits.</summary>
    public async ValueTask DisposeAsync()
    {
        try{await BeginShutdown().WaitAsync(TimeSpan.FromSeconds(options.ShutdownTimeoutSeconds)).ConfigureAwait(false);}
        catch(TimeoutException){ShutdownTimedOut=true;}
    }
    private Task BeginShutdown()
    {
        lock(sync)
        {
            if(shutdown is not null)return shutdown;
            CreateLogger("DocView.LogCollector").LogInformation(new EventId(1090,"LogCollectorDraining"),
                "Log collector draining; dropped {DroppedCount}, write failures {WriteFailureCount}",DroppedCount,WriteFailureCount);
            Interlocked.Exchange(ref stopped,1);return shutdown=Task.Run(async()=>
            {
                try{if(mail is not null)await mail.DisposeAsync().ConfigureAwait(false);}
                catch(Exception error){health.Record(error.GetType().Name);}
                finally{try{bridge.Dispose();engine.Dispose();}catch(Exception error){health.Record(error.GetType().Name);}}
            });
        }
    }
    private sealed class Sink(JsonFileLoggerProvider owner,Microsoft.Extensions.Logging.ILogger target,LogLevel minimum,string category,bool duringDrain=false):Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)where TState:notnull=>owner.scopes.Push(state);
        public bool IsEnabled(LogLevel level)=>(duringDrain||Volatile.Read(ref owner.stopped)==0)&&level!=LogLevel.None&&level>=minimum;
        public void Log<TState>(LogLevel level,EventId eventId,TState state,Exception? exception,Func<TState,Exception?,string> formatter)
        {
            if(!IsEnabled(level)){if(Volatile.Read(ref owner.stopped)!=0&&!duringDrain)Interlocked.Increment(ref owner.rejected);return;}
            try
            {
                var safe=SafeLogState.Create(state,owner.scopes,exception);target.Log(level,eventId,safe,null,(value,_)=>value.ToString());
                if(!duringDrain)owner.mail?.Publish(category,level,eventId,safe,exception,owner.ApplicationInstanceId);
            }
            catch{Interlocked.Increment(ref owner.rejected);}
        }
    }
    /// <summary>Normalizes standard Serilog JSON timestamps to UTC without another disk pipeline.</summary>
    private sealed class UtcJsonFormatter:ITextFormatter
    {
        private readonly JsonFormatter formatter=new(renderMessage:false);
        public void Format(LogEvent value,TextWriter output)
        {
            using var buffer=new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            formatter.Format(new LogEvent(value.Timestamp.ToUniversalTime(),value.Level,value.Exception,value.MessageTemplate,
                value.Properties.Select(x=>new LogEventProperty(x.Key,x.Value)),value.TraceId??default,value.SpanId??default),buffer);
            string line=buffer.ToString();
            if(System.Text.Encoding.UTF8.GetByteCount(line)>64*1024)throw new InvalidDataException("Bounded diagnostic event exceeded its limit.");
            output.Write(line);
        }
    }
    /// <summary>Standard inspector/failure callbacks retain safe counters and type names without a monitor timer.</summary>
    private sealed class CollectorHealth:IAsyncLogEventSinkMonitor,ILoggingFailureListener
    {
        private IAsyncLogEventSinkInspector? inspector;
        private long retiredDrops,failures;
        private string? lastError;
        public long Dropped=>Volatile.Read(ref inspector)?.DroppedMessagesCount??Interlocked.Read(ref retiredDrops);
        public long Failures=>Interlocked.Read(ref failures);
        public string? LastError=>Volatile.Read(ref lastError);
        public void StartMonitoring(IAsyncLogEventSinkInspector value)=>Volatile.Write(ref inspector,value);
        public void StopMonitoring(IAsyncLogEventSinkInspector value){Interlocked.Exchange(ref retiredDrops,value.DroppedMessagesCount);Volatile.Write(ref inspector,null);}
        public void OnLoggingFailed(object sender,LoggingFailureKind kind,string message,IReadOnlyCollection<LogEvent>? events,Exception? exception)
            =>Record(exception?.GetType().Name??kind.ToString());
        public void Record(string error){Interlocked.Increment(ref failures);Volatile.Write(ref lastError,error);}
    }
}
