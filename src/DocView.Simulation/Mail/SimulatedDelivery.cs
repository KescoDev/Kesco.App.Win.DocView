using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Однозначные искусственные результаты отправки; не обращаются к ящику, принтеру и номеру телефона.</summary>
public enum SimulatedDeliveryBehavior
{
    /// <summary>Принимает операцию и возвращает её искусственную квитанцию.</summary>
    Accept,
    /// <summary>Принимает, затем теряет ответ; явная сверка находит результат без повторного действия.</summary>
    AcceptThenLoseReply,
    /// <summary>Известный отказ без последствий.</summary>
    Refuse,
    /// <summary>Ожидает в пределах отмены вызывающей стороны, затем завершается ошибкой без квитанции принятия.</summary>
    WaitForCancellation
}
/// <summary>Ограниченный журнал в памяти только для воспроизводимых тестов; не устойчивый барьер реальной отправки.</summary>
public sealed class SimulatedDeliveryAttemptStore : IDeliveryAttemptStore
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, DeliveryAttempt> rows = [];
    /// <inheritdoc />
    public ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token)
    { token.ThrowIfCancellationRequested(); lock (sync) return ValueTask.FromResult(rows.GetValueOrDefault(id)); }
    /// <inheritdoc />
    public ValueTask<bool> CreateAsync(DeliveryAttempt attempt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (sync)
        { if (rows.Count >= 512) throw new DeliveryRefusalException(DeliveryIssue.Capacity); return ValueTask.FromResult(rows.TryAdd(attempt.IntentId, attempt)); }
    }
    /// <inheritdoc />
    public ValueTask<bool> ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (sync)
        {
            if (rows.GetValueOrDefault(expected.IntentId) != expected) return ValueTask.FromResult(false);
            rows[expected.IntentId] = updated; return ValueTask.FromResult(true);
        }
    }
}
/// <summary>Единый владелец искусственного действия для имитаторов почты, печати и факсов с ограниченными квитанциями без внешних последствий.</summary>
public sealed class SimulatedDeliveryEndpoint
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, DeliveryReceipt> accepted = [];
    /// <summary>Настроенное однозначное поведение следующей отправки.</summary>
    public SimulatedDeliveryBehavior Behavior { get; set; }
    /// <summary>Фактическое число искусственных принятий независимо от числа запросов статуса.</summary>
    public int Effects { get; private set; }
    /// <summary>Выполняет одну ограниченную отправку имитатора; потеря ответа не удаляет сохранённое подтверждение принятия.</summary>
    public async ValueTask<DeliveryReceipt> SubmitAsync(Guid id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var behavior = Behavior;
        if (behavior == SimulatedDeliveryBehavior.WaitForCancellation)
        { await Task.Delay(TimeSpan.FromMinutes(1), token).ConfigureAwait(false); throw new IOException("Synthetic transport deadline."); }
        if (behavior == SimulatedDeliveryBehavior.Refuse) return new(id, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
        DeliveryReceipt receipt;
        lock (sync)
        {
            if (accepted.TryGetValue(id, out var prior)) return prior;
            if (accepted.Count >= 512) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            receipt = new(id, DeliveryState.Accepted, DeliveryIssue.None, "SIM-" + id.ToString("N"));
            accepted.Add(id, receipt); Effects++;
        }
        if (behavior == SimulatedDeliveryBehavior.AcceptThenLoseReply) throw new IOException("Synthetic response loss.");
        return receipt;
    }
    /// <summary>Читает только известное искусственное принятие, не выполняя новую отправку.</summary>
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, CancellationToken token)
    { token.ThrowIfCancellationRequested(); lock (sync) return ValueTask.FromResult(accepted.GetValueOrDefault(id) ?? new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed)); }
}
