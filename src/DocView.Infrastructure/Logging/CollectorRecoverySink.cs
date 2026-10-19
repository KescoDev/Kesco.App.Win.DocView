using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace DocView.Infrastructure;

/// <summary>Отметка потери у получателя перед следующим записываемым событием. Рекурсивное журналирование запрещено.</summary>
internal sealed class CollectorRecoverySink(ILogEventSink target, Func<(long Dropped, long Failures)> counters) : ILogEventSink, IDisposable
{
    private long recordedDropped, recordedFailures;
    public void Emit(LogEvent value)
    {
        var before = counters();
        if (before.Dropped != recordedDropped || before.Failures != recordedFailures)
        {
            var marker = new LogEvent(value.Timestamp, LogEventLevel.Warning, null,
                new MessageTemplateParser().Parse("Collector journal is incomplete: dropped {DroppedCount}, write failures {WriteFailureCount}."),
                [new("DroppedCount", new ScalarValue(before.Dropped)), new("WriteFailureCount", new ScalarValue(before.Failures)),
                    new("EventId", new ScalarValue("CollectorGap")), new("SourceContext", new ScalarValue("DocView.LogCollector"))]);
            foreach (string name in new[] { "Application", "ApplicationInstanceId", "ProcessId" })
                if (value.Properties.TryGetValue(name, out var metadata)) marker.AddPropertyIfAbsent(new(name, metadata));
            target.Emit(marker);
            var after = counters();
            if (after.Failures == before.Failures) { recordedDropped = before.Dropped; recordedFailures = before.Failures; }
        }
        target.Emit(value);
    }
    public void Dispose() { if (target is IDisposable owned) owned.Dispose(); }
}
