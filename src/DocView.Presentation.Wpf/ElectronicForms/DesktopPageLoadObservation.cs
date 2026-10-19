using System.Collections.Concurrent;

namespace DocView.Presentation.Wpf;

/// <summary>Диагностические идентификаторы фактических загрузок представлений, а не управление курсором и владение активностью БД.</summary>
internal static class DesktopPageLoadObservation
{
    private static readonly ConcurrentDictionary<Guid, Guid> scopes = new();
    internal static event Action? Changed;
    internal static int Count => scopes.Count;
    internal static string ScopeIds => string.Join(",", scopes.Keys.Take(16));
    internal static IDisposable Enter(Guid surface)
    {
        Guid id = Guid.NewGuid(); scopes[id] = surface; Notify(); return new Lease(id);
    }
    private static void Notify()
    {
        if (Changed is not { } observers) return;
        foreach (Action observer in observers.GetInvocationList()) try { observer(); } catch { /* Наблюдение не может удерживать право загрузки. */ }
    }
    private sealed class Lease(Guid id) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) { scopes.TryRemove(id, out _); Notify(); } }
    }
}
