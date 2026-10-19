using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Deterministic synthetic submission outcomes; none touches a mailbox, printer or telephone number.</summary>
public enum SimulatedDeliveryBehavior
{
    /// <summary>Accepts one operation and returns its synthetic receipt.</summary>
    Accept,
    /// <summary>Accepts then loses the reply; explicit reconciliation can find it without a second effect.</summary>
    AcceptThenLoseReply,
    /// <summary>Known no-effect refusal.</summary>
    Refuse,
    /// <summary>Waits under the caller's finite cancellation deadline, then fails without an acceptance receipt.</summary>
    WaitForCancellation
}
/// <summary>Bounded in-memory journal for deterministic tests only; not a durable native send barrier.</summary>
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
/// <summary>Single synthetic effect owner reused by mail/print/fax simulators, with bounded receipts and no external effects.</summary>
public sealed class SimulatedDeliveryEndpoint
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, DeliveryReceipt> accepted = [];
    /// <summary>Configured deterministic next submission behavior.</summary>
    public SimulatedDeliveryBehavior Behavior { get; set; }
    /// <summary>Actual synthetic acceptance count, independent of how often status is queried.</summary>
    public int Effects { get; private set; }
    /// <summary>Performs one bounded simulator submission; response loss never removes stored acceptance evidence.</summary>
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
    /// <summary>Reads only known synthetic acceptance, never performs another submission.</summary>
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, CancellationToken token)
    { token.ThrowIfCancellationRequested(); lock (sync) return ValueTask.FromResult(accepted.GetValueOrDefault(id) ?? new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed)); }
}
