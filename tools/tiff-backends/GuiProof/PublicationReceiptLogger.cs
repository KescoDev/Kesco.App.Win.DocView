using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using DocView.Infrastructure;

internal sealed class PublicationReceiptLogger(string root) : ILogger, ILoggerFactory, IAsyncDisposable
{
    private readonly List<string> receipts = [];
    private readonly JsonFileLoggerProvider protectedProvider = new(new DocViewLoggingOptions
    { Directory = Path.Combine(root, "protected-publication-log"), DisableAnonymization = false,
        Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
    public ILogger CreateLogger(string categoryName) => this;
    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
    {
        protectedProvider.CreateLogger("DocView.DetailPublicationProof").Log(level, id, state, error, formatter);
        if (state is not IEnumerable<KeyValuePair<string, object?>> values) return;
        var receipt = values.FirstOrDefault(value => value.Key == "DetailPublicationReceipt").Value as string;
        if (receipt is not null) receipts.Add(receipt);
    }
    internal async Task VerifyAndSaveAsync()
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
        await protectedProvider.DisposeAsync();
        var records = File.ReadLines(protectedProvider.FilePath).Select(value => JsonDocument.Parse(value)).ToArray();
        try
        {
            foreach (var receipt in receipts)
            {
                using var document = JsonDocument.Parse(receipt); var entry = document.RootElement;
                var correlated = records.Select(record => record.RootElement.GetProperty("Properties"))
                    .Where(record => record.TryGetProperty("OperationId", out var operation) && operation.GetString() == entry.GetProperty("OperationId").GetString()).ToArray();
                var header = correlated.Single(record => record.GetProperty("Stage").GetString() == "Publication");
                if (header.GetProperty("DiagnosticFingerprint").GetString() != entry.GetProperty("DisplayedBgraSha256").GetString() ||
                    header.GetProperty("Width").GetInt32() != entry.GetProperty("PixelWidth").GetInt32() ||
                    header.GetProperty("Height").GetInt32() != entry.GetProperty("PixelHeight").GetInt32())
                    throw new InvalidOperationException("ProtectedPublicationHeaderMismatch");
                foreach (string stage in new[] { "Source", "Placement", "RequestedRaster", "DeviceDensity" })
                    if (!correlated.Any(record => record.GetProperty("Stage").GetString() == stage &&
                        record.GetProperty("Width").ValueKind == JsonValueKind.Number && record.GetProperty("Offset").ValueKind == JsonValueKind.Number))
                        throw new InvalidOperationException("ProtectedPublicationGeometryMissing:" + stage);
            }
        }
        finally { foreach (var record in records) record.Dispose(); }
    }
    public void Dispose() => protectedProvider.Dispose();
    public ValueTask DisposeAsync() => protectedProvider.DisposeAsync();
}
