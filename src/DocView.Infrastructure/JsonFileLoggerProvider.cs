using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Bounded asynchronous JSON-lines log sink owned by the WPF composition root.</summary>
/// <remarks>
/// Producers never wait for disk: capacity is 256 events, overflow is counted/dropped. One worker owns
/// the file; per-run output is capped at 16 MiB. Dispose completes the queue; DisposeAsync observes
/// the worker. A disk failure disables this sink without masking application errors.
/// Callers log safe IDs/error types, never documents, SQL, credentials or personal data.
/// </remarks>
public sealed class JsonFileLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable
{
    private readonly Channel<string> queue = Channel.CreateBounded<string>(new BoundedChannelOptions(256) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Task writer;
    private IExternalScopeProvider scopes = new LoggerExternalScopeProvider();
    private long dropped;
    /// <summary>Unique diagnostic file owned by this sink, outside the repository.</summary>
    public string FilePath { get; }
    /// <summary>Events discarded because queue capacity, file size or sink lifetime prevented writing.</summary>
    public long DroppedCount => Interlocked.Read(ref dropped);
    /// <summary>Disk failure type, without filesystem paths or raw messages.</summary>
    public string? LastWriteError { get; private set; }

    /// <summary>Starts the sole disk worker for a unique per-run file outside the repository.</summary>
    public JsonFileLoggerProvider(string directory)
    {
        FilePath = Path.Combine(directory, $"docview-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.jsonl");
        writer = Task.Run(WriteAsync);
    }
    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Sink(this, categoryName);
    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;
    /// <inheritdoc />
    public void Dispose() => queue.Writer.TryComplete();
    /// <summary>Flushes the completed bounded queue and observes the disk worker.</summary>
    public async ValueTask DisposeAsync() { Dispose(); await writer.ConfigureAwait(false); }

    private async Task WriteAsync()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            await using var stream = new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.Asynchronous);
            await using var output = new StreamWriter(stream);
            await foreach (string line in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if (stream.Position >= 16 * 1024 * 1024) { Interlocked.Increment(ref dropped); continue; }
                await output.WriteLineAsync(line).ConfigureAwait(false);
                await output.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (Exception error) { LastWriteError = error.GetType().Name; queue.Writer.TryComplete(); }
    }

    private sealed class Sink(JsonFileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner.scopes.Push(state);
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug && logLevel != LogLevel.None;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            try
            {
                var context = new Dictionary<string, object?>();
                owner.scopes.ForEachScope((scope, target) =>
                {
                    if (scope is IEnumerable<KeyValuePair<string, object>> pairs) foreach (var pair in pairs) target[pair.Key] = pair.Value;
                }, context);
                if (state is IEnumerable<KeyValuePair<string, object>> values) foreach (var pair in values) context[pair.Key] = pair.Value;
                string line = JsonSerializer.Serialize(new { TimestampUtc = DateTime.UtcNow, Level = logLevel.ToString(), Category = category,
                    EventId = eventId.Id, Message = formatter(state, null), ExceptionType = exception?.GetType().Name, Context = context });
                if (!owner.queue.Writer.TryWrite(line)) Interlocked.Increment(ref owner.dropped);
            }
            catch { Interlocked.Increment(ref owner.dropped); }
        }
    }
}
