using System.Globalization;
using DocView.Application;
using Serilog.Core;
using Serilog.Events;

namespace DocView.Infrastructure;

/// <summary>Bounded independent observer history of already sanitized common logger events.</summary>
public sealed class DiagnosticEventBuffer(int capacity = 4096) : ILogEventSink
{
    private readonly object gate = new();
    private readonly Queue<ManagementEvent> events = new();
    private long sequence;
    /// <summary>Events retired from observer memory; file admission is unaffected.</summary>
    public long Retired { get; private set; }
    /// <inheritdoc />
    public void Emit(LogEvent value)
    {
        var fields = value.Properties.ToDictionary(x => x.Key, x => x.Value is ScalarValue scalar
            ? Convert.ToString(scalar.Value, CultureInfo.InvariantCulture) ?? "" : x.Value.ToString());
        fields.TryGetValue("SourceContext", out var category);
        fields.TryGetValue("Operation", out var operation);
        fields.TryGetValue("OperationId", out var operationId);
        int id = value.Properties.TryGetValue("EventId", out var eventId) && eventId is StructureValue structure
            && structure.Properties.FirstOrDefault(x => x.Name == "Id")?.Value is ScalarValue { Value: int number } ? number : 0;
        lock (gate)
        {
            events.Enqueue(new(++sequence, value.Timestamp, value.Level.ToString(), id, category ?? "", operation ?? "",
                Guid.TryParse(operationId, out var parsed) ? parsed : null, value.RenderMessage(CultureInfo.InvariantCulture), fields));
            while (events.Count > Math.Clamp(capacity, 16, 16384)) { events.Dequeue(); Retired++; }
        }
    }
    /// <summary>Detached bounded page, also reporting a sequence gap to slow observers.</summary>
    public (ManagementEvent[] Events, long Latest, long Gap) Read(long after, int limit = 256)
    {
        lock (gate)
        {
            long first = events.TryPeek(out var item) ? item.Sequence : sequence + 1;
            return (events.Where(x => x.Sequence > after).Take(Math.Clamp(limit, 1, 256)).ToArray(),
                sequence, Math.Max(0, first - after - 1));
        }
    }
}
