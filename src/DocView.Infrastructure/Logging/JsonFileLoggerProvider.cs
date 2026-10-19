using Microsoft.Extensions.Logging;
using DocView.Application;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Serilog.Formatting;
using Serilog.Formatting.Json;
using Serilog.Sinks.Async;

namespace DocView.Infrastructure;

/// <summary>Common Microsoft logging provider backed by Serilog's bounded async and rolling JSON file sinks.</summary>
/// <remarks>Composition injects ILogger throughout DocView. Shared size-rolled collections live in daily directories;
/// ApplicationInstanceId/ProcessId distinguish them. Producers never wait for disk. Normal window close awaits
/// off-Dispatcher drain before HWND closure. Overload/failure/deadline counters are observable and never mask
/// an application exception. File policy controls bounded scalar/exception values; arbitrary state objects are not serialized. No static logger, polling,
/// network collector or per-feature file. Policy is immutable for the process lifetime.</remarks>
public sealed class JsonFileLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable
{
    private readonly DocViewLoggingOptions options;
    private readonly Logger engine;
    private readonly SerilogLoggerProvider bridge;
    private readonly CollectorHealth health = new();
    private readonly CollectorHealth consoleHealth = new();
    private readonly SwitchableDiagnosticConsoleSink console;
    private readonly ProductionErrorEmailQueue? mail;
    private IExternalScopeProvider scopes = new LoggerExternalScopeProvider();
    // Publishes one shutdown task; disk cleanup occurs outside the lock on its owned background task.
    private readonly object sync = new();
    private Task? shutdown;
    private int stopped;
    private long rejected;
    /// <summary>Non-secret correlation distinguishing this run in the common collection.</summary>
    public Guid ApplicationInstanceId { get; }
    /// <summary>Independent bounded safe observer stream; retiring its history never drops file events.</summary>
    public DiagnosticEventBuffer Diagnostics { get; } = new();
    /// <summary>Bounded raw console stream with an independent protected export projection.</summary>
    public DiagnosticEventBuffer RawDiagnostics { get; } = new(1024);
    /// <summary>Common factory and final compatibility boundary use the same immutable redaction mode.</summary>
    public bool DisableAnonymization => options.DisableAnonymization;
    /// <summary>First part in the startup day's directory; size rolls create further docview_nnn.jsonl parts.</summary>
    public string FilePath { get; }
    /// <summary>Events dropped by saturation/stopped/invalid producers; sink failures have a separate counter.</summary>
    public long DroppedCount => Interlocked.Read(ref rejected) + health.Dropped + consoleHealth.Dropped;
    /// <summary>Optional console queue overflow, counted separately from the file consumer.</summary>
    public long ConsoleDroppedCount => consoleHealth.Dropped;
    /// <summary>Console initialization/output failures; never disable or delay file logging.</summary>
    public long ConsoleWriteFailureCount => consoleHealth.Failures;
    /// <summary>Whether the explicit console sink opened successfully.</summary>
    public bool ConsoleAvailable => console.Enabled;
    /// <summary>Source Console launch changes only the existing sanitized console destination; disk policy is retained.</summary>
    public Task<bool> SetConsoleEnabledAsync(bool enabled) => Task.Run(() => Volatile.Read(ref stopped) == 0 && console.SetEnabled(enabled));
    /// <summary>Observed sink failure count, without raw error messages.</summary>
    public long WriteFailureCount => health.Failures;
    /// <summary>Safe last failure type/code, excluding paths, event text and credentials.</summary>
    public string? LastWriteError => health.LastError;
    /// <summary>True if drain exceeded its deadline; the outstanding task still observes errors.</summary>
    public bool ShutdownTimedOut { get; private set; }
    /// <summary>Successfully delivered production diagnostics, excluding suppressed repeats.</summary>
    public long EmailSentCount => mail?.Sent ?? 0;
    /// <summary>Failed SMTP attempts; failures stay local and are never automatically retried.</summary>
    public long EmailFailureCount => mail?.Failed ?? 0;
    /// <summary>Repeat/rate suppressed notifications; their local error events are still collected.</summary>
    public long EmailSuppressedCount => mail?.Suppressed ?? 0;
    /// <summary>Compatibility constructor; desktop composition supplies the loaded common policy.</summary>
    public JsonFileLoggerProvider(string directory) : this(new DocViewLoggingOptions { Directory = directory }) { }
    /// <summary>Creates the standard sink pipeline before displaying WPF; caller owns bounded shutdown.</summary>
    public JsonFileLoggerProvider(DocViewLoggingOptions options) : this(options, null, null) { }
    // Deterministic tests inject a synthetic transport/blocked sink; desktop configuration cannot activate these hooks.
    internal JsonFileLoggerProvider(DocViewLoggingOptions options, IErrorEmailTransport? transport, ILogEventSink? testSink = null, ILogEventSink? testConsoleSink = null)
    {
        options.Validate(); options = options with { ApplicationInstanceId = Guid.NewGuid() }; ApplicationInstanceId = options.ApplicationInstanceId;
        this.options = options with { Levels = new Dictionary<string, LogLevel>(options.Levels, StringComparer.OrdinalIgnoreCase) };
        FilePath = DailyDirectoryFileSink.FirstPath(options, DateOnly.FromDateTime(DateTime.Now));
        bool fileReady = testSink is not null || PrepareFile();
        var configuration = new LoggerConfiguration().MinimumLevel.Verbose()
            .WriteTo.Sink(Diagnostics)
            .Enrich.WithProperty("Application", "DocView").Enrich.WithProperty("ApplicationInstanceId", ApplicationInstanceId)
            .Enrich.WithProperty("ProcessId", Environment.ProcessId)
            .WriteTo.Logger(filtered => filtered.Filter.ByIncludingOnly(FileAllows).WriteTo.Async(s => s.Fallible(file =>
                {
                    var target = testSink ?? new DailyDirectoryFileSink(options, new UtcJsonFormatter(), health.Record);
                    file.Sink(new CollectorRecoverySink(target, () => (health.Dropped, health.Failures)));
                }, health),
                bufferSize: options.QueueCapacity, blockWhenFull: false, monitor: health));
        console = new(consoleHealth.Record,testConsoleSink);
        if(options.DebugConsole) _ = console.SetEnabled(true);
        configuration.WriteTo.Logger(filtered => filtered.Filter.ByIncludingOnly(value => ConsoleAvailable && value.Level >= LogEventLevel.Debug)
            .WriteTo.Async(s => s.Fallible(target => target.Sink(console), consoleHealth),
            bufferSize: options.ConsoleQueueCapacity, blockWhenFull: false, monitor: consoleHealth));
        engine = configuration.CreateLogger();
        bridge = new(engine, dispose: false);
        var mailTransport = transport ?? (options.ErrorMail is not null ? new SmtpErrorEmailTransport(options.ErrorMail) : LegacyArchiveErrorMailTransport60.FromRegistry());
        if (mailTransport is not null)
            mail = new(mailTransport,
                new Sink(this, bridge.CreateLogger("DocView.ErrorNotifications"), options.MinimumFor("DocView.ErrorNotifications"), "DocView.ErrorNotifications", true));
        if (options.DebugConsole && !ConsoleAvailable) CreateLogger("DocView.LogCollector").LogWarning("Diagnostic console unavailable; failures {FailureCount}", ConsoleWriteFailureCount);
        if (!fileReady) CreateLogger("DocView.LogCollector").LogWarning("File logging unavailable; failures {FailureCount}", WriteFailureCount);
    }
    /// <summary>File-category policy runs before its queue; enabling Debug console must not widen disk collection.</summary>
    private bool FileAllows(LogEvent value)
    {
        return true; // Trace..Critical file admission is independent of all human display settings.
    }
    /// <summary>Checks the startup destination before WPF; an unavailable collector must not prevent application startup.</summary>
    private bool PrepareFile()
    {
        try
        {
            _ = DailyDirectoryFileSink.PrepareDay(options, DateOnly.FromDateTime(DateTime.Now));
            using var probe = new FileStream(FilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { health.Record(error.GetType().Name); return false; }
    }
    /// <inheritdoc />
    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName) || categoryName.Length > 256) throw new ArgumentException("Invalid logger category.", nameof(categoryName));
        return new Sink(this, bridge.CreateLogger(categoryName), options.MinimumFor(categoryName), categoryName);
    }
    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;
    /// <summary>Requests off-UI shutdown without a synchronous disk flush; composition also awaits DisposeAsync.</summary>
    public void Dispose() { _ = BeginShutdown(); }
    /// <summary>Awaits the single observed drain for at most the configured deadline; no synchronous UI waits.</summary>
    public async ValueTask DisposeAsync()
    {
        try { await BeginShutdown().WaitAsync(TimeSpan.FromSeconds(options.ShutdownTimeoutSeconds)).ConfigureAwait(false); }
        catch (TimeoutException) { ShutdownTimedOut = true; }
    }
    private Task BeginShutdown()
    {
        lock (sync)
        {
            if (shutdown is not null) return shutdown;
            CreateLogger("DocView.LogCollector").LogInformation(new EventId(1090, "LogCollectorDraining"),
                "Log collector draining; dropped {DroppedCount}, write failures {WriteFailureCount}", DroppedCount, WriteFailureCount);
            Interlocked.Exchange(ref stopped, 1); return shutdown = Task.Run(async () =>
            {
                try { if (mail is not null) await mail.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { health.Record(error.GetType().Name); }
                finally { try { bridge.Dispose(); engine.Dispose(); } catch (Exception error) { health.Record(error.GetType().Name); } }
            });
        }
    }
    private sealed class Sink(JsonFileLoggerProvider owner, Microsoft.Extensions.Logging.ILogger target, LogLevel minimum, string category, bool duringDrain = false) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner.scopes.Push(state);
        public bool IsEnabled(LogLevel level) => (duringDrain || Volatile.Read(ref owner.stopped) == 0) && level != LogLevel.None;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(level)) { if (Volatile.Read(ref owner.stopped) != 0 && !duringDrain) Interlocked.Increment(ref owner.rejected); return; }
            if(level>=LogLevel.Error && AlreadyDiagnosed(exception))return;
            try
            {
                var safe = SafeLogState.Create(state, owner.scopes, exception, owner.options.DisableAnonymization);
                var protectedState = owner.options.DisableAnonymization ? SafeLogState.Create(state, owner.scopes, exception, false) : safe;
                if (!duringDrain) owner.RawDiagnostics.PublishRaw(category, level, eventId, state, exception, formatter, owner.scopes, protectedState);
                target.Log(level, eventId, safe, null, (value, _) => value.ToString());
                if (!duringDrain && minimum != LogLevel.None && level >= minimum) owner.mail?.Publish(category, level, eventId, protectedState, exception, owner.ApplicationInstanceId);
            }
            catch { Interlocked.Increment(ref owner.rejected); }
        }
        private static bool AlreadyDiagnosed(Exception? error)
        {
            if(error is null)return false;
            var pending=new Queue<Exception>();pending.Enqueue(error);
            for(int depth=0;pending.Count>0 && depth<32;depth++)
            {
                var current=pending.Dequeue();if(current is ISqlDiagnosticFailure{SqlDiagnosticPublished:true})continue;
                if(current is AggregateException aggregate){foreach(var inner in aggregate.InnerExceptions.Take(32-pending.Count))pending.Enqueue(inner);}
                else if(current.InnerException is {} inner)pending.Enqueue(inner);
                else return false;
            }
            return pending.Count==0;
        }
    }
    /// <summary>Normalizes standard Serilog JSON timestamps to UTC without another disk pipeline.</summary>
    private sealed class UtcJsonFormatter : ITextFormatter
    {
        private readonly JsonFormatter formatter = new(renderMessage: false);
        public void Format(LogEvent value, TextWriter output)
        {
            using var buffer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            formatter.Format(new LogEvent(value.Timestamp.ToUniversalTime(), value.Level, value.Exception, value.MessageTemplate,
                value.Properties.Select(x => new LogEventProperty(x.Key, x.Value)), value.TraceId ?? default, value.SpanId ?? default), buffer);
            string line = buffer.ToString();
            if (System.Text.Encoding.UTF8.GetByteCount(line) > 64 * 1024) throw new InvalidDataException("Bounded diagnostic event exceeded its limit.");
            output.Write(line);
        }
    }
    /// <summary>Standard inspector/failure callbacks retain safe counters and type names without a monitor timer.</summary>
    private sealed class CollectorHealth : IAsyncLogEventSinkMonitor, ILoggingFailureListener
    {
        private IAsyncLogEventSinkInspector? inspector;
        private long retiredDrops, failures;
        private string? lastError;
        public long Dropped => Volatile.Read(ref inspector)?.DroppedMessagesCount ?? Interlocked.Read(ref retiredDrops);
        public long Failures => Interlocked.Read(ref failures);
        public string? LastError => Volatile.Read(ref lastError);
        public void StartMonitoring(IAsyncLogEventSinkInspector value) => Volatile.Write(ref inspector, value);
        public void StopMonitoring(IAsyncLogEventSinkInspector value) { Interlocked.Exchange(ref retiredDrops, value.DroppedMessagesCount); Volatile.Write(ref inspector, null); }
        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
            => Record(exception?.GetType().Name ?? kind.ToString());
        public void Record(string error) { Interlocked.Increment(ref failures); Volatile.Write(ref lastError, error); }
    }
}
