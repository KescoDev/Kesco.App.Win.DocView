using System.Threading.Channels;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>View-owned event queue supplying optional current-display density without polling or parallel platform reads.</summary>
/// <remarks>The editor surface/window events produce latest rectangles into capacity one. A single observed consumer
/// returns to the Dispatcher before publishing; generation and immediate invalidation prevent using the old monitor's
/// density. Disposal detaches only this window's hooks, cancels and joins the actual OS read before its VM is released.</remarks>
internal sealed class EditorDisplayObserver : IAsyncDisposable
{
    private readonly FrameworkElement viewport;
    private readonly IPhysicalDisplayReader reader;
    private readonly ILogger logger;
    private readonly Action changed;
    private readonly Channel<Request> requests = Channel.CreateBounded<Request>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest, AllowSynchronousContinuations = false });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private Window? owner;
    private HwndSource? source;
    private CancellationTokenSource? active;
    private PhysicalDisplayRegion? region;
    private long generation;
    private bool closing;
    private Task? disposal;
    /// <summary>Facts only for the last captured viewport generation; null during a pending/ambiguous display change.</summary>
    internal PhysicalDisplayDensity? Density { get; private set; }

    internal EditorDisplayObserver(FrameworkElement viewport, IPhysicalDisplayReader reader, Action changed, ILogger logger)
    {
        viewport.Dispatcher.VerifyAccess();
        if (SynchronizationContext.Current is not DispatcherSynchronizationContext)
            throw new InvalidOperationException("Display observer requires the running desktop context.");
        this.viewport = viewport; this.reader = reader; this.changed = changed; this.logger = logger;
        consumer = ConsumeAsync();
    }

    /// <summary>Attaches after Loaded, when the owning HWND exists; moving/reloading the surface never leaves old hooks installed.</summary>
    internal void Attach()
    {
        viewport.Dispatcher.VerifyAccess(); if (closing) return;
        var window = Window.GetWindow(viewport);
        if (!ReferenceEquals(owner, window))
        {
            Detach(); owner = window;
            if (owner is not null)
            {
                owner.LocationChanged += WindowChanged; owner.DpiChanged += WindowChanged;
                source = PresentationSource.FromVisual(owner) as HwndSource; source?.AddHook(Message);
            }
        }
        RequestRead();
    }

    /// <summary>Removes the surface's subscriptions and invalidates a read when it is no longer in the visual tree.</summary>
    internal void Detach()
    {
        viewport.Dispatcher.VerifyAccess();
        if (owner is not null) { owner.LocationChanged -= WindowChanged; owner.DpiChanged -= WindowChanged; }
        source?.RemoveHook(Message); source = null; owner = null; region = null;
        generation++; active?.Cancel(); Density = null;
    }

    /// <summary>Coalesces measured viewport changes, immediately removing old physical facts before admitting a fresh read.</summary>
    internal void RequestRead(bool force = false)
    {
        viewport.Dispatcher.VerifyAccess(); if (closing || owner is null || !viewport.IsLoaded) return;
        var next = CaptureRegion();
        if (!force && next == region) return;
        region = next; generation++; active?.Cancel(); Density = null; changed();
        if (next is { } bounds) requests.Writer.TryWrite(new(generation, bounds));
    }

    private PhysicalDisplayRegion? CaptureRegion()
    {
        if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0 || PresentationSource.FromVisual(viewport) is null) return null;
        var first = viewport.PointToScreen(new(0, 0)); var last = viewport.PointToScreen(new(viewport.ActualWidth, viewport.ActualHeight));
        double left = Math.Floor(first.X), top = Math.Floor(first.Y), right = Math.Ceiling(last.X), bottom = Math.Ceiling(last.Y);
        if (!double.IsFinite(left) || !double.IsFinite(top) || !double.IsFinite(right) || !double.IsFinite(bottom) ||
            left < int.MinValue || top < int.MinValue || right > int.MaxValue || bottom > int.MaxValue ||
            right <= left || bottom <= top || right - left > int.MaxValue || bottom - top > int.MaxValue) return null;
        return new((int)left, (int)top, (int)(right - left), (int)(bottom - top));
    }
    private void WindowChanged(object? sender, EventArgs args) => RequestRead(force: true);
    private nint Message(nint handle, int message, nint wparam, nint lparam, ref bool handled)
    { if (message is 0x007E or 0x0219) RequestRead(force: true); return 0; }

    /// <summary>Owns the three-second dependency deadline; even cancellation joins a synchronous driver call rather than abandoning it.</summary>
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var request in requests.Reader.ReadAllAsync(lifetime.Token))
            {
                if (closing || request.Generation != generation) continue;
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, deadline.Token);
                active = linked;
                try
                {
                    var result = await reader.ReadAsync(request.Region, linked.Token);
                    result?.Validate();
                    if (!closing && !linked.IsCancellationRequested && request.Generation == generation && CaptureRegion() == request.Region)
                    { Density = result; changed(); }
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
                catch (Exception error)
                { logger.LogWarning("Editor display metadata unavailable with {ErrorType}", error.GetType().Name); }
                finally { active = null; }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    /// <summary>Detaches before cancellation and observes the sole consumer's completion; the editor surface owns this lifetime.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        viewport.Dispatcher.VerifyAccess(); closing = true; Detach(); requests.Writer.TryComplete(); lifetime.Cancel();
        try { await consumer; } finally { lifetime.Dispose(); }
    }
    private readonly record struct Request(long Generation, PhysicalDisplayRegion Region);
}
