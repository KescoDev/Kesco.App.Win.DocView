using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Shared dispatcher-local arbiter; repeated adapters never capture each other's Wait cursor.</summary>
internal sealed class DatabaseWaitCursor : IDisposable
{
    private static readonly ConditionalWeakTable<Dispatcher, Coordinator> coordinators = new();
    private readonly Coordinator coordinator;
    private bool disposed;
    internal DatabaseWaitCursor(Dispatcher dispatcher)
    {
        dispatcher.VerifyAccess(); coordinator = coordinators.GetValue(dispatcher, d => new(d));
        coordinator.Attach();
    }
    /// <summary>Borrowed common logger; detach before disposing its startup owner.</summary>
    internal void AttachLogger(ILogger? logger) { coordinator.Dispatcher.VerifyAccess(); coordinator.Logger = logger ?? NullLogger.Instance; }
    /// <summary>Owns actual view/page loading independently of DB. Idle SignalR never enters this scope.</summary>
    internal static async Task<IDisposable> EnterPageLoadingAsync(Dispatcher dispatcher)
    {
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) throw new OperationCanceledException("Desktop dispatcher closed.");
        return await dispatcher.InvokeAsync(() => coordinators.GetValue(dispatcher, d => new(d)).EnterPage(), DispatcherPriority.Send);
    }
    public void Dispose()
    {
        coordinator.Dispatcher.VerifyAccess(); if (disposed) return;
        disposed = true; coordinator.Detach();
    }
    private sealed class Coordinator
    {
        internal Dispatcher Dispatcher { get; }
        internal ILogger Logger { get; set; } = NullLogger.Instance;
        private readonly IDisposable subscription;
        private readonly Guid owner = Guid.NewGuid();
        private readonly HashSet<Guid> pages = [];
        private int handles;
        private Cursor? previous;
        private bool owned, retired;
        internal Coordinator(Dispatcher dispatcher)
        { Dispatcher = dispatcher; subscription = DatabaseActivity.ObserveChanges(ChangedAsync); }
        internal void Attach() { handles++; Apply("Attach"); }
        internal void Detach() { handles--; Apply("Detach"); }
        internal IDisposable EnterPage()
        {
            Guid id = Guid.NewGuid(); pages.Add(id); Apply("PageBegin");
            Log(id, "PageBegin", 0); return new PageLease(this, id);
        }
        private Task ChangedAsync(DatabaseActivityChange change)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return Task.CompletedTask;
            // Background releases coalesce direct DB steps but cannot starve behind endless layout like ContextIdle.
            return Dispatcher.InvokeAsync(() =>
            {
                if (retired) return;
                Log(change.ScopeId, change.Entering ? "DatabaseBegin" : "DatabaseEnd", change.Version);
                Apply(change.Entering ? "DatabaseBegin" : "DatabaseEnd");
            }, change.Entering ? DispatcherPriority.Send : DispatcherPriority.Background).Task;
        }
        private void Apply(string reason)
        {
            Dispatcher.VerifyAccess(); if (retired) return;
            if (DatabaseActivity.ActiveCount > 0 || pages.Count > 0)
            {
                if (!owned)
                {
                    previous = Mouse.OverrideCursor;
                    // The sole writer's unowned inherited Wait has no valid live scope to restore.
                    if (previous == Cursors.Wait) { Log(owner, "UnownedPreviousWait", 0); previous = null; }
                    owned = true;
                }
                Mouse.OverrideCursor = Cursors.Wait;
            }
            else if (owned)
            {
                if (Mouse.OverrideCursor == Cursors.Wait) Mouse.OverrideCursor = previous;
                previous = null; owned = false;
            }
            Log(owner, reason, 0);
            // Closing one adapter does not release another window's actual pending query or page.
            if (handles == 0 && DatabaseActivity.ActiveCount == 0 && pages.Count == 0)
            { retired = true; subscription.Dispose(); coordinators.Remove(Dispatcher); Logger = NullLogger.Instance; }
        }
        private void Log(Guid scope, string reason, long version)
        {
            // A disposed/failing diagnostic sink must never prevent cursor acknowledgement or lease release.
            try { Logger.LogInformation(new EventId(2390, "DesktopWaitOwnership"),
            "Desktop wait {OwnerId} scope {ScopeId}, {Reason}, version {Version}, DB {ActiveCount}, pages {PageCount}, adapters {AdapterCount}, owned {Owned}, previous {Previous}, actual {ActualCursor}",
            owner, scope, reason, version.ToString(System.Globalization.CultureInfo.InvariantCulture), DatabaseActivity.ActiveCount, pages.Count, handles, owned,
            previous?.ToString() ?? "Default", Mouse.OverrideCursor?.ToString() ?? "Default"); }
            catch { }
        }
        private sealed class PageLease(Coordinator owner, Guid id) : IDisposable
        {
            private int released;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref released, 1) != 0 || owner.Dispatcher.HasShutdownStarted || owner.Dispatcher.HasShutdownFinished) return;
                _ = owner.Dispatcher.InvokeAsync(() => { owner.pages.Remove(id); owner.Log(id, "PageEnd", 0); owner.Apply("PageEnd"); }, DispatcherPriority.Background);
            }
        }
    }
}
