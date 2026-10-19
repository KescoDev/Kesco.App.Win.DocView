using DocView.Application;

namespace DocView.Simulation;

/// <summary>Явная стендовая подмена строк регистрации, уменьшения trust и вставки использования документа.</summary>
/// <remarks>No database calls or native sender. Tests drive Sent() to model the original trust decrement/removal.
/// One lock protects snapshots and counts; no timers. The session uses this port with loopback receivers.</remarks>
public sealed class SimulatedNotificationSubscriptionStore : INotificationSubscriptionStore
{
    private readonly object gate = new();
    private readonly Dictionary<NotificationEndpoint, (NotificationSubscription Request, int Trust)> rows = [];
    private readonly Dictionary<int, int> usage = [];
    /// <summary>Позволяет проверять возможности и незарегистрированный вход без обращения к реальному серверу.</summary>
    public NotificationSubscriptionContext? Context { get; set; } = new(1, true);
    /// <summary>Необязательный отказ доступа, проверяемый после открытия документа.</summary>
    public int? DeniedDocument { get; set; }
    /// <summary>Собственный снимок проверок имитатора только с искусственными идентификаторами.</summary>
    public IReadOnlyList<NotificationSubscription> Registrations { get { lock (gate) return rows.Values.Select(v => v.Request).ToArray(); } }
    /// <summary>Число открытий документа, подобных INSERT; продление его не увеличивает.</summary>
    public int UsageCount(int documentId) { lock (gate) return usage.GetValueOrDefault(documentId); }
    /// <inheritdoc />
    public Task<NotificationSubscriptionContext?> GetContextAsync(CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(Context); }
    /// <inheritdoc />
    public Task<bool> EnsureAsync(NotificationSubscription subscription, bool newSession, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (Context is null || subscription.Condition == 11 && subscription.Parameter != Context.EmployeeId
                || subscription.Condition == 14 && subscription.Parameter == DeniedDocument) return Task.FromResult(false);
            bool insert = newSession || !rows.TryGetValue(subscription.Endpoint, out var previous) || previous.Request != subscription;
            if (insert && subscription.Condition == 14) usage[subscription.Parameter] = usage.GetValueOrDefault(subscription.Parameter) + 1;
            rows[subscription.Endpoint] = (subscription, 3); return Task.FromResult(true);
        }
    }
    /// <inheritdoc />
    public Task RemoveAsync(NotificationSubscription subscription, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate) if (rows.TryGetValue(subscription.Endpoint, out var row) && row.Request == subscription) rows.Remove(subscription.Endpoint);
        return Task.CompletedTask;
    }
    /// <summary>Моделирует отправку, а не доставку: три отправки без продления удаляют регистрацию, даже если все пакеты потеряны.</summary>
    public void Sent(NotificationEndpoint endpoint)
    {
        lock (gate)
            if (rows.TryGetValue(endpoint, out var row))
            { if (row.Trust <= 1) rows.Remove(endpoint); else rows[endpoint] = (row.Request, row.Trust - 1); }
    }
}
