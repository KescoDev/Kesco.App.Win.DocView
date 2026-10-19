using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using DocView.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Владелец ожидания панели внутри Dispatcher. Фоновый SQL не меняет посторонние курсоры.</summary>
internal sealed class DatabaseWaitCursor : IDisposable
{
    private static readonly ConditionalWeakTable<Dispatcher, Coordinator> coordinators = new();
    private readonly Coordinator coordinator;
    private bool disposed;
    internal static event Action<Guid, bool>? PanelChanged;
    internal static Guid? FindPanel(FrameworkElement target)
    {
        if (!coordinators.TryGetValue(target.Dispatcher, out var owner)) return null;
        for (DependencyObject? node = target; node is not null; node = Parent(node))
            foreach (var pair in owner.Panels) if (pair.Value.Target.TryGetTarget(out var panel) && ReferenceEquals(node, panel)) return pair.Key;
        return null;
    }
    private static DependencyObject? Parent(DependencyObject node) => LogicalTreeHelper.GetParent(node)
        ?? (node is Visual || node is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : null);
    internal static bool IsPanelWaiting(Guid? id, Dispatcher dispatcher) => id is { } value && coordinators.TryGetValue(dispatcher, out var owner) &&
        owner.Panels.TryGetValue(value, out var panel) && panel.Leases.Count > 0;
    private static void Notify(Guid id, bool waiting)
    {
        if (PanelChanged is not { } handlers) return;
        foreach (Action<Guid, bool> handler in handlers.GetInvocationList()) try { handler(id, waiting); } catch { }
    }
    internal DatabaseWaitCursor(Dispatcher dispatcher)
    { dispatcher.VerifyAccess(); coordinator = coordinators.GetValue(dispatcher, d => new(d)); coordinator.Handles++; }
    internal void AttachLogger(ILogger? logger) { coordinator.Dispatcher.VerifyAccess(); coordinator.Logger = logger ?? NullLogger.Instance; }
    internal static PanelRegistration RegisterPanel(FrameworkElement panel, string role)
    {
        panel.Dispatcher.VerifyAccess(); var owner = coordinators.GetValue(panel.Dispatcher, d => new(d));
        if (owner.Panels.Values.Any(value => value.Target.TryGetTarget(out var target) && ReferenceEquals(target, panel)))
            throw new InvalidOperationException("Panel wait owner already registered.");
        Guid id = Guid.NewGuid(); owner.Panels.Add(id, new(panel, role)); return new(owner, id);
    }
    internal static async Task<IDisposable> EnterPageLoadingAsync(Dispatcher dispatcher)
    {
        Guid? panel = DatabaseActivity.CurrentPanelOwner;
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) throw new OperationCanceledException("Desktop dispatcher closed.");
        return await dispatcher.InvokeAsync(() => coordinators.GetValue(dispatcher, d => new(d)).EnterPage(panel), DispatcherPriority.Send);
    }
    internal static async Task<IDisposable> EnterPanelLoadingAsync(FrameworkElement panel)
    {
        if (panel.Dispatcher.HasShutdownStarted) throw new OperationCanceledException("Desktop dispatcher closed.");
        return await panel.Dispatcher.InvokeAsync(() =>
        {
            var owner = coordinators.GetValue(panel.Dispatcher, d => new(d));
            Guid? id = owner.Panels.Where(pair => pair.Value.Target.TryGetTarget(out var target) && ReferenceEquals(target, panel)).Select(pair => (Guid?)pair.Key).FirstOrDefault();
            return owner.EnterPage(id ?? throw new InvalidOperationException("Panel wait owner not registered."));
        }, DispatcherPriority.Send);
    }
    public void Dispose() { coordinator.Dispatcher.VerifyAccess(); if (disposed) return; disposed = true; coordinator.Handles--; coordinator.Retire(); }
    internal sealed class PanelRegistration : IDisposable
    {
        private readonly Coordinator owner;
        internal Guid Identity { get; }
        private bool disposed;
        private IDisposable? loading;
        internal PanelRegistration(Coordinator owner, Guid identity) { this.owner = owner; Identity = identity; }
        internal IDisposable Route() => DatabaseActivity.RoutePanel(Identity);
        internal IDisposable Bind(object producer, string role) => DatabaseActivity.BindPanel(producer, role, Identity);
        internal void SetLoading(bool busy)
        {
            owner.Dispatcher.VerifyAccess();
            if (disposed) return;
            if (busy) loading ??= owner.EnterPage(Identity);
            else { loading?.Dispose(); loading = null; }
        }
        public void Dispose()
        {
            owner.Dispatcher.VerifyAccess(); if (disposed) return; disposed = true;
            loading?.Dispose(); loading = null;
            if (owner.Panels.Remove(Identity, out var panel)) Coordinator.Restore(panel);
            Notify(Identity, false);
            owner.Retire();
        }
    }
    internal sealed class Panel(FrameworkElement target, string role)
    {
        internal readonly WeakReference<FrameworkElement> Target = new(target);
        internal readonly string Role = role;
        internal readonly HashSet<Guid> Leases = [];
        internal Cursor? Previous;
        internal bool Owned;
    }
    internal sealed class Coordinator
    {
        internal Dispatcher Dispatcher { get; }
        internal ILogger Logger = NullLogger.Instance;
        private readonly IDisposable subscription;
        internal readonly Dictionary<Guid, Panel> Panels = [];
        private readonly Dictionary<Guid, Guid?> pages = [];
        internal int Handles;
        private bool retired;
        internal Coordinator(Dispatcher dispatcher) { Dispatcher = dispatcher; subscription = DatabaseActivity.ObserveChanges(ChangedAsync); }
        internal IDisposable EnterPage(Guid? panel)
        {
            Guid id = Guid.NewGuid(); pages.Add(id, panel); ChangePanel(panel, id, true); Log(id, panel, "PageBegin", 0); return new PageLease(this, id);
        }
        private Task ChangedAsync(DatabaseActivityChange change)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return Task.CompletedTask;
            return Dispatcher.InvokeAsync(() =>
            {
                if (retired) return;
                ChangePanel(change.PanelOwner, change.ScopeId, change.Entering);
                Log(change.ScopeId, change.PanelOwner, change.Entering ? "DatabaseBegin" : "DatabaseEnd", change.Version); Retire();
            }, change.Entering ? DispatcherPriority.Send : DispatcherPriority.Background).Task;
        }
        private void ChangePanel(Guid? panelId, Guid scope, bool entering)
        {
            Dispatcher.VerifyAccess();
            if (panelId is not { } id || !Panels.TryGetValue(id, out var panel)) return;
            bool before = panel.Leases.Count > 0;
            if (entering) panel.Leases.Add(scope); else panel.Leases.Remove(scope);
            if (!panel.Target.TryGetTarget(out var target)) return;
            if (panel.Leases.Count > 0)
            {
                if (!panel.Owned) { panel.Previous = target.Cursor; panel.Owned = true; }
                target.SetCurrentValue(FrameworkElement.CursorProperty, Cursors.Wait);
            }
            else Restore(panel);
            if (before != (panel.Leases.Count > 0)) Notify(id, panel.Leases.Count > 0);
        }
        internal static void Restore(Panel panel)
        {
            if (panel.Owned && panel.Target.TryGetTarget(out var target) && target.Cursor == Cursors.Wait)
                target.SetCurrentValue(FrameworkElement.CursorProperty, panel.Previous);
            panel.Previous = null; panel.Owned = false;
        }
        internal void Retire()
        {
            if (!retired && Handles == 0 && Panels.Count == 0 && pages.Count == 0 && DatabaseActivity.ActiveCount == 0)
            { retired = true; subscription.Dispose(); coordinators.Remove(Dispatcher); Logger = NullLogger.Instance; }
        }
        private void Log(Guid scope, Guid? panel, string reason, long version)
        {
            try { Logger.LogInformation(new EventId(2390, "DesktopWaitOwnership"),
                "Desktop panel wait {PanelOwner} scope {ScopeId}, {Reason}, version {Version}, DB {ActiveCount}, pages {PageCount}, adapters {AdapterCount}, role {PanelRole}",
                panel, scope, reason, version, DatabaseActivity.ActiveCount, pages.Count, Handles,
                panel is { } id && Panels.TryGetValue(id, out var value) ? value.Role : "Unrouted"); } catch { }
        }
        private sealed class PageLease(Coordinator owner, Guid id) : IDisposable
        {
            private int released;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref released, 1) != 0 || owner.Dispatcher.HasShutdownStarted || owner.Dispatcher.HasShutdownFinished) return;
                void Release() { if (owner.pages.Remove(id, out var panel)) { owner.ChangePanel(panel, id, false); owner.Log(id, panel, "PageEnd", 0); owner.Retire(); } }
                if (owner.Dispatcher.CheckAccess()) Release(); else _ = owner.Dispatcher.InvokeAsync(Release, DispatcherPriority.Background);
            }
        }
    }
}
