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

/// <summary>Общий поставщик журналирования Microsoft на ограниченных асинхронном и сменяемом файловом JSON-приёмниках Serilog.</summary>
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
    /// <summary>Несекретная связь, различающая текущий запуск в общем сборе.</summary>
    public Guid ApplicationInstanceId { get; }
    /// <summary>Независимый ограниченный поток безопасного наблюдения; вытеснение его истории не теряет файловые события.</summary>
    public DiagnosticEventBuffer Diagnostics { get; } = new();
    /// <summary>Ограниченный поток исходной консольной диагностики с независимым защищённым представлением экспорта.</summary>
    public DiagnosticEventBuffer RawDiagnostics { get; } = new(1024);
    /// <summary>Общая фабрика и окончательная граница совместимости используют один неизменный режим скрытия данных.</summary>
    public bool DisableAnonymization => options.DisableAnonymization;
    /// <summary>Первая часть каталога дня запуска; смена по размеру создаёт следующие части docview_nnn.jsonl.</summary>
    public string FilePath { get; }
    /// <summary>События, потерянные из-за переполнения, остановки и неверных отправителей; ошибки приёмника имеют отдельный счётчик.</summary>
    public long DroppedCount => Interlocked.Read(ref rejected) + health.Dropped + consoleHealth.Dropped;
    /// <summary>Переполнение необязательной консольной очереди, отдельно учитываемое от файлового обработчика.</summary>
    public long ConsoleDroppedCount => consoleHealth.Dropped;
    /// <summary>Ошибки инициализации и вывода консоли; не отключают и не задерживают файловый журнал.</summary>
    public long ConsoleWriteFailureCount => consoleHealth.Failures;
    /// <summary>Признак успешного открытия явного консольного приёмника.</summary>
    public bool ConsoleAvailable => console.Enabled;
    /// <summary>Исходный запуск Console меняет только существующее безопасное назначение асинхронной консоли; дисковые правила сохраняются.</summary>
    public Task<bool> SetConsoleEnabledAsync(bool enabled) => Task.Run(() => Volatile.Read(ref stopped) == 0 && console.SetEnabled(enabled));
    /// <summary>Наблюдаемое число ошибок приёмника без исходных сообщений.</summary>
    public long WriteFailureCount => health.Failures;
    /// <summary>Безопасные тип и код последней ошибки без путей, текста событий и учётных данных.</summary>
    public string? LastWriteError => health.LastError;
    /// <summary>True при превышении срока завершения; незавершённая задача продолжает наблюдать ошибки.</summary>
    public bool ShutdownTimedOut { get; private set; }
    /// <summary>Успешно доставленная рабочая диагностика без подавленных повторов.</summary>
    public long EmailSentCount => mail?.Sent ?? 0;
    /// <summary>Неуспешные попытки SMTP; ошибки остаются локальными и автоматически не повторяются.</summary>
    public long EmailFailureCount => mail?.Failed ?? 0;
    /// <summary>Уведомления, подавленные по повтору и частоте; их локальные события ошибок всё равно собираются.</summary>
    public long EmailSuppressedCount => mail?.Suppressed ?? 0;
    /// <summary>Конструктор совместимости; сборка зависимостей приложения предоставляет загруженные общие правила.</summary>
    public JsonFileLoggerProvider(string directory) : this(new DocViewLoggingOptions { Directory = directory }) { }
    /// <summary>Создаёт стандартный путь приёмников до показа WPF; вызывающая сторона владеет ограниченным завершением.</summary>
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
    /// <summary>Файловые правила категорий применяются до очереди; включение Debug-консоли не расширяет сбор на диск.</summary>
    private bool FileAllows(LogEvent value)
    {
        return true; // Допуск в файл Trace..Critical независим от всех настроек отображения человеку.
    }
    /// <summary>Проверяет начальное назначение до WPF; недоступный сборщик не должен препятствовать запуску приложения.</summary>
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
    /// <summary>Запрашивает завершение вне интерфейса без синхронного сброса диска; сборка зависимостей также ожидает DisposeAsync.</summary>
    public void Dispose() { _ = BeginShutdown(); }
    /// <summary>Ожидает единственное наблюдаемое завершение не дольше настроенного срока без синхронных ожиданий интерфейса.</summary>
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
    /// <summary>Нормализует стандартные даты JSON Serilog в UTC без второго пути записи на диск.</summary>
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
    /// <summary>Стандартные обработчики наблюдения и ошибок удерживают безопасные счётчики и имена типов без таймера контроля.</summary>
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
