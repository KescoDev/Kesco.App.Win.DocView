using System.IO;
using System.Diagnostics;
using System.Reflection;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

internal static class SessionCancellationProof
{
    internal static async Task CheckAsync(string worker, string source, int pages, List<string> checks, CancellationToken token)
    {
        await using var renderer = new ProcessPageRenderer(worker, NullLogger<ProcessPageRenderer>.Instance);
        var type = typeof(ProcessPageRenderer);
        type.GetField("forceCpu", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(renderer, 1);
        var method = type.GetMethod("RenderPrivateAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Task<PageFrame> Render(PageRequest request, CancellationToken cancellation) =>
            (Task<PageFrame>)method.Invoke(renderer, [request, cancellation])!;
        var small = new PageRequest(source, 0, 32, 32, ExpectedBytes: new FileInfo(source).Length,
            ExpectedFormat: "TIF", ExpectedPages: pages, Region: new(0, 0, 32, 32));
        await Render(small, token);
        var field = type.GetField("process", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var owned = (Process)field.GetValue(renderer)!;
        using var observer = Process.GetProcessById(owned.Id);
        if (observer.StartTime.ToUniversalTime().Ticks != owned.StartTime.ToUniversalTime().Ticks)
            throw new InvalidOperationException("OwnedIdentityMismatch");
        var before = observer.TotalProcessorTime;
        using var activeToken = CancellationTokenSource.CreateLinkedTokenSource(token);
        var full = small with { Region = null, MaxWidth = 1600, MaxHeight = 1600 };
        var active = Render(full, activeToken.Token);
        var watch = Stopwatch.StartNew();
        while (!active.IsCompleted && observer.TotalProcessorTime <= before && watch.Elapsed < TimeSpan.FromSeconds(5))
        { await Task.Delay(15, token); observer.Refresh(); }
        if (active.IsCompleted || observer.TotalProcessorTime <= before)
            throw new InvalidOperationException("ActiveHeavyWorkerCpuNotObserved");
        using var queuedToken = CancellationTokenSource.CreateLinkedTokenSource(token);
        var queued = Render(small, queuedToken.Token); queuedToken.Cancel();
        await Cancelled(queued);
        if (observer.HasExited || !ReferenceEquals(owned, field.GetValue(renderer)) || active.IsCompleted)
            throw new InvalidOperationException("QueuedCancellationAffectedActiveWorker");
        checks.Add("QueuedCancellationPreservesActualActiveHeavyWorker");
        activeToken.Cancel(); await Cancelled(active);
        await observer.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(5), token);
        checks.Add("ActiveHeavyCpuRequestCancellationConfirmsOwnedExit");
        await Render(small, token);
        if (ReferenceEquals(owned, field.GetValue(renderer))) throw new InvalidOperationException("CancelledWorkerWasReused");
        await renderer.DisposeAsync();
        using var exclusive = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None);
        checks.Add("HeavyCancellationRecoversAndReleasesSourceReadLease");
        async Task Cancelled(Task<PageFrame> task)
        {
            try { await task.WaitAsync(TimeSpan.FromSeconds(5), token); }
            catch (OperationCanceledException) { return; }
            throw new InvalidOperationException("ExpectedDefinedCancellation");
        }
    }
}
