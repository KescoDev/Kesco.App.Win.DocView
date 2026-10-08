namespace DocView.Application;

/// <summary>UDP12 invalidation owner; duplicate/out-of-order notification never repeats mutation/save/resend.</summary>
public sealed class FaxNotificationSession : IDisposable
{
    private readonly object sync = new();
    private readonly HashSet<Guid> seen = [];
    private readonly Queue<Guid> order = new();
    private bool closed;
    /// <summary>Short observer schedules a bounded lazy reload on its own presentation context.</summary>
    public event Action? Invalidated;
    /// <summary>Accepts only an already parsed UDP12 identity; raw network data and malformed IDs are ignored.</summary>
    public void Notify(int messageType, Guid eventId)
    {
        if (messageType != 12 || eventId == Guid.Empty) return;
        lock (sync)
        {
            if (closed || !seen.Add(eventId)) return;
            order.Enqueue(eventId); if (order.Count > 256) seen.Remove(order.Dequeue());
        }
        try { Invalidated?.Invoke(); } catch { /* No observer can turn a read invalidation into a repeated write here. */ }
    }
    /// <summary>Closes admission and releases observer references; no external process or transport cleanup.</summary>
    public void Dispose() { lock (sync) { closed = true; Invalidated = null; seen.Clear(); order.Clear(); } }
}
