using System.Collections.Concurrent;

namespace DocView.Presentation.Wpf;

/// <summary>Diagnostic identities of actual view loads; never a cursor writer or database activity owner.</summary>
internal static class DesktopPageLoadObservation
{
    private static readonly ConcurrentDictionary<Guid, Guid> scopes = new();
    internal static int Count => scopes.Count;
    internal static string ScopeIds => string.Join(",", scopes.Keys.Take(16));
    internal static IDisposable Enter(Guid surface)
    {
        Guid id = Guid.NewGuid(); scopes[id] = surface; return new Lease(id);
    }
    private sealed class Lease(Guid id) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) scopes.TryRemove(id, out _); }
    }
}
