using System.Diagnostics;

namespace DocView.Infrastructure;

public sealed partial class ProcessPageRenderer
{
    private readonly object sourceCleanupSync = new();
    private readonly Dictionary<Process, List<IDisposable>> deferredSources = [];
    private readonly Dictionary<Process, Task> deferredExits = [];
    private IDisposable BorrowSnapshot(SourceSnapshot source, CancellationToken token) => new DecoderSourceUse(this, source.Borrow(token));
    private sealed class DecoderSourceUse(ProcessPageRenderer owner, IDisposable use) : IDisposable
    {
        private int released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            lock (owner.sourceCleanupSync)
            {
                if (!owner.terminationUnconfirmed) { use.Dispose(); return; }
                // A possibly live decoder may still hold a mapped view. Keep its reservation until actual exit.
                var process = owner.process!;
                if (!owner.deferredSources.TryGetValue(process, out var held)) owner.deferredSources[process] = held = [];
                held.Add(use);
                if (!owner.deferredExits.ContainsKey(process)) owner.deferredExits[process] = Task.Run(() => owner.ObserveDeferredExitAsync(process));
            }
        }
    }
    private async Task ObserveDeferredExitAsync(Process owned)
    {
        try { await owned.WaitForExitAsync().ConfigureAwait(false); ReleaseDeferredSources(owned); }
        catch { /* Ownership/reservation stay fail-closed when exit cannot be established. */ }
    }
    private void ReleaseDeferredSources(Process owned)
    {
        lock (sourceCleanupSync)
        {
            if (deferredSources.Remove(owned, out var held)) foreach (var use in held) use.Dispose();
            deferredExits.Remove(owned);
        }
    }
}
