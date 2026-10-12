using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
sealed class CaptureLogger<T> : ILogger<T>
{
    readonly List<object> scopes = [];
    public List<(int Event, Dictionary<string, object?> Fields)> Events { get; } = [];
    public bool IsEnabled(LogLevel level) => true;
    public IDisposable BeginScope<TState>(TState state) where TState : notnull
    { scopes.Add(state); return new Scope(() => scopes.Remove(state)); }
    public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var fields = new Dictionary<string, object?>();
        foreach (var item in scopes.Append((object?)state))
            if (item is IEnumerable<KeyValuePair<string, object?>> values) foreach (var pair in values) fields[pair.Key] = pair.Value;
        Events.Add((eventId.Id, fields));
    }
    sealed class Scope(Action release) : IDisposable { public void Dispose() => release(); }
}
