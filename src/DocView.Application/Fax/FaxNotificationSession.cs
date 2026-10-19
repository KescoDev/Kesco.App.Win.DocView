namespace DocView.Application;

/// <summary>Original UDP12 numeric-folder invalidation; no GUID is added to the wire.</summary>
public sealed class FaxNotificationSession : IDisposable
{
    private readonly object sync = new();
    private readonly int folderId;
    private bool closed;
    /// <summary>Captures one authorized folder. Invalidations convey no mutation authority.</summary>
    public FaxNotificationSession(int folderId)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(folderId); this.folderId = folderId; }
    /// <summary>Short observer schedules a bounded lazy reload on its own presentation context.</summary>
    public event Action? Invalidated;
    /// <summary>Consumes the parsed numeric condition/folder; foreign/malformed and late packets are ignored.</summary>
    public void Notify(int messageType, int folder)
    {
        lock (sync)
        {
            if (closed || messageType != 12 || folder != folderId) return;
            try { Invalidated?.Invoke(); } catch { /* A hint never initiates a write here. */ }
        }
    }
    /// <summary>Closes admission and releases observer references; no external process or transport cleanup.</summary>
    public void Dispose() { lock (sync) { closed = true; Invalidated = null; } }
}
