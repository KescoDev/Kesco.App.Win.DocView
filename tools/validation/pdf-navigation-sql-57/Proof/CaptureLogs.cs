using Microsoft.Extensions.Logging;

/// <summary>Proof-only sink: stores scalar counters only, never SQL text, paths, parameters, raw messages or connection strings.</summary>
internal sealed class CaptureLogs : ILoggerFactory
{
    private readonly object sync = new();
    private readonly Dictionary<string, long> commands = [];
    private double elapsedSql;
    private long editorCacheBytes;
    internal long EditorCacheBytes { get { lock (sync) return editorCacheBytes; } }
    internal double SqlMs { get { lock (sync) return elapsedSql; } }
    internal long CommandCount { get { lock (sync) return commands.Values.Sum(); } }
    internal Dictionary<string, long> Snapshot() { lock (sync) return new(commands); }
    public ILogger CreateLogger(string category) => new Logger(this, category.Contains("SqlDatabaseExecutor", StringComparison.Ordinal));
    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();
    public void Dispose() { }
    private sealed class Logger(CaptureLogs owner, bool database) : ILogger
    {
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
        {
            if (state is not IEnumerable<KeyValuePair<string, object?>> fields) return;
            var values = fields.ToDictionary(p => p.Key, p => p.Value);
            if (id.Id == 2210 && Convert.ToString(values.GetValueOrDefault("Kind")) == "Thumbnail")
            { lock (owner.sync) owner.editorCacheBytes = Convert.ToInt64(values.GetValueOrDefault("CacheBytes")); }
            if (!database) return;
            if (Convert.ToString(values.GetValueOrDefault("{OriginalFormat}")) == "Database operation ended: {Outcome}; elapsed {ElapsedMs} ms")
            { lock (owner.sync) owner.elapsedSql += Convert.ToDouble(values.GetValueOrDefault("ElapsedMs")); }
            if (id.Id != 2415) return;
            string name = Convert.ToString(values.GetValueOrDefault("Operation")) ?? "Unknown";
            lock (owner.sync) owner.commands[name] = owner.commands.GetValueOrDefault(name) + 1;
        }
    }
}
