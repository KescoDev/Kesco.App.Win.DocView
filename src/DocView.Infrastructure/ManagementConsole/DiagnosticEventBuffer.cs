using System.Globalization;
using DocView.Application;
using Serilog.Core;
using Serilog.Events;

namespace DocView.Infrastructure;

/// <summary>Ограниченная независимая история наблюдения с отдельными исходным и защищённым представлениями.</summary>
public sealed class DiagnosticEventBuffer(int capacity = 4096) : ILogEventSink
{
    private readonly object gate = new();
    private readonly Queue<ManagementEvent> events = new();
    private long sequence;
    /// <summary>События, вытесненные из памяти наблюдателя; допуск файловой записи не меняется.</summary>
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
    /// <summary>Представление текущей консоли до общего скрытия файловых данных, ограниченное в потоке отправителя.</summary>
    public void PublishRaw<TState>(string category, Microsoft.Extensions.Logging.LogLevel level,
        Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? error, Func<TState, Exception?, string> formatter,
        Microsoft.Extensions.Logging.IExternalScopeProvider scopes, IReadOnlyList<KeyValuePair<string, object?>> protectedState)
    {
        var fields = new Dictionary<string, string>(); int remaining = 12000; bool truncated = false;
        string Bound(string text)
        { int take = Math.Min(remaining, Math.Min(8192, text.Length)); if (take < text.Length) truncated = true; remaining -= take; return text[..take]; }
        string Raw(object? value)
        {
            if (value is null) return "null";
            if (value is ConsoleDiagnosticValue projected) return Bound(projected.Raw);
            if (value is string text) return Bound(text);
            if (value is ISpanFormattable deferred && value.GetType().FullName == "Microsoft.Extensions.Logging.JustInTimeRedactor")
            { Span<char> buffer = stackalloc char[8192]; return deferred.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture) ? Bound(buffer[..written].ToString()) : "[TECHNICAL_VALUE_LIMIT]"; }
            if (value is bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or Guid or TimeSpan or DateTime or DateTimeOffset or Enum)
                // Примитивные значения фиксированного размера должны сохраняться при больших SQL и параметрах.
                // При пределе поля они занимают не более нескольких КиБ отдельно от текстового бюджета.
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            return "[OBJECT_NOT_INSTRUMENTED:" + value.GetType().Name + "]";
        }
        void Add(object? value)
        {
            if (value is not IEnumerable<KeyValuePair<string, object?>> pairs) return;
            foreach (var pair in pairs.Take(64)) { if (fields.Count >= 48) { truncated = true; break; } fields[pair.Key[..Math.Min(80, pair.Key.Length)]] = Raw(pair.Value); }
        }
        scopes.ForEachScope((scope, _) => Add(scope), 0); Add(state);
        if (error is not null) { fields["ExceptionMessage"] = Bound(error.Message); fields["ExceptionDetail"] = Bound(error.ToString()); }
        string message;
        try { message = Bound(formatter(state, error)); } catch { message = "[FORMAT_ERROR]"; }
        fields["TechnicalTruncation"] = truncated.ToString();
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow; long idSequence = ++sequence;
            string levelName = level switch
            { Microsoft.Extensions.Logging.LogLevel.Trace => "Verbose", Microsoft.Extensions.Logging.LogLevel.Critical => "Fatal", _ => level.ToString() },
            operation = fields.GetValueOrDefault("Operation", "");
            Guid? operationId = Guid.TryParse(fields.GetValueOrDefault("OperationId"), out var id) ? id : null;
            var protectedFields = new Dictionary<string, string>(); int protectedBudget = 4000;
            foreach (var pair in protectedState.Take(32))
            {
                string key = DiagnosticText.Protect(pair.Key); key = key[..Math.Min(80, key.Length)];
                string value = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? "";
                int take = Math.Min(protectedBudget, value.Length); protectedBudget -= take; protectedFields[key] = value[..take];
            }
            string protectedMessage = protectedState.ToString() ?? "";
            string boundedCategory = category[..Math.Min(160, category.Length)];
            var projection = new ManagementEvent(idSequence, now, levelName, eventId.Id, DiagnosticText.Protect(boundedCategory), protectedFields.GetValueOrDefault("Operation", ""), operationId,
                protectedMessage[..Math.Min(1024, protectedMessage.Length)], protectedFields);
            events.Enqueue(new(idSequence, now, levelName, eventId.Id, boundedCategory, operation, operationId, message, fields, projection));
            while (events.Count > Math.Clamp(capacity, 16, 16384)) { events.Dequeue(); Retired++; }
        }
    }
    /// <summary>Отделённая ограниченная страница, также сообщающая пропуск последовательности медленным наблюдателям.</summary>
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
