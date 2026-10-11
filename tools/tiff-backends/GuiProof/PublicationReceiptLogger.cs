using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;

internal sealed class PublicationReceiptLogger(string root) : ILogger, ILoggerFactory
{
    private readonly List<string> receipts = [];
    public ILogger CreateLogger(string categoryName) => this;
    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> values) return;
        var receipt = values.FirstOrDefault(value => value.Key == "DetailPublicationReceipt").Value as string;
        if (receipt is not null) receipts.Add(receipt);
    }
    internal void VerifyAndSave()
    {
        File.WriteAllLines(Path.Combine(root, "detail-publication-receipts.jsonl"), receipts);
        foreach (string surface in new[] { "Main", "Editor" })
            if (!receipts.Any(value =>
            {
                using var document = JsonDocument.Parse(value); var entry = document.RootElement;
                return entry.GetProperty("Surface").GetString() == surface && entry.GetProperty("Version").GetInt32() == 1 &&
                    entry.GetProperty("IsFrozen").GetBoolean() && entry.GetProperty("DisplayedBgraSha256").GetString()?.Length == 64 &&
                    entry.GetProperty("PixelWidth").GetInt32() > 0 && entry.GetProperty("PixelHeight").GetInt32() > 0;
            })) throw new InvalidOperationException("ActualPublicationReceiptMissing:" + surface);
    }
    public void Dispose() { }
}
