using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.EditorPerf.Measurement;

/// <summary>One actual session/native-render contract for disabled, capacity-one and capacity-n retention.</summary>
/// <remarks>Uses a private synthetic archive and real sealed provider/native worker. Rights revocation and unsupported
/// evidence are controlled synthetic ports, never production SQL. Cancellation occurs after a real native render
/// returns but before session insertion/publication. All frame references are borrowed immutable values.</remarks>
internal static class CacheSessionMeasurements
{
    internal static async Task RunAsync(string root, string worker)
    {
        using var journal = new Journal(root, "cache-session");
        var items = JsonSerializer.Deserialize<Corpus.Item[]>(await File.ReadAllTextAsync(Path.Combine(root, "corpus.json")))!;
        var item = items.Single(i => i.Name == "small/color.tif");
        foreach (int capacity in new[] { 0, 1, 3, 8 })
        {
            string archive = Path.Combine(root, "cache-session-archive", "capacity-" + capacity);
            string named = ArchiveImagePath.Resolve(archive, 501, item.Format);
            Directory.CreateDirectory(Path.GetDirectoryName(named)!); File.Copy(Path.Combine(root, "corpus", item.Name), named);
            var ports = new UiMeasurements.SyntheticPorts(item, archive);
            await using (var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "cache-session-work"), worker, ports, new ProbeLogger<ProcessEditingArtifactProvider>(journal), 1251))
            {
                var renderer = new PolicyRenderer(provider);
                var access = new DocumentEditingAccessService(new(ports, NullLogger<DocumentPropertyService>.Instance), ports, NullLogger<DocumentEditingAccessService>.Instance);
                var factory = new DocumentEditingSessionFactory(access, provider, renderer, provider, ports, NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance,
                    fullPageCacheOptions: new(Enabled: capacity > 0, MaximumBytes: 16L * 1024 * 1024, MaximumEntries: Math.Max(1, capacity)));
                var opened = await factory.OpenAsync(new DocumentNodeContext(1), ports.Image, default);
                if (opened.Availability != DocumentEditingAvailability.Available || opened.Session is null) throw new InvalidDataException();
                var session = opened.Session;
                try
                {
                    var verified = await journal.MeasureAsync(item.Name, "native-session-cache-capacity-" + capacity, 0, async () =>
                    {
                        var state = (await session.ExecuteAsync(new ReadEditingState(), default)).State!;
                        var pages = state.Graph.Pages.ToArray(); long initialRevision = state.Graph.Revision;
                        var view = new EditingAnnotationView();
                        PageFrame first = await RenderAsync(0, 64); string firstHash = Hash(first);
                        await RenderAsync(0, 64); Require(renderer.Calls == (capacity == 0 ? 2 : 1));
                        await RenderAsync(1, 64); PageFrame returned = await RenderAsync(0, 64);
                        Require(Hash(returned) == firstHash); Require(renderer.Calls == (capacity == 0 ? 4 : capacity == 1 ? 3 : 2));
                        int before = renderer.Calls;
                        renderer.ReuseSupported = false; await RenderAsync(0, 64); Require(renderer.Calls == before + 1);
                        renderer.ReuseSupported = true; await RenderAsync(0, 64); Require(renderer.Calls == before + 2);
                        before = renderer.Calls; await RenderAsync(0, 128); Require(renderer.Calls == before + 1);
                        before = renderer.Calls; await RenderAsync(0, 64); Require(renderer.Calls == before + (capacity > 1 ? 0 : 1));
                        var rotated = await session.ExecuteAsync(new RotateEditingPages([pages[0].Id], 1), default);
                        Require(rotated.Outcome == EditingRequestOutcome.Applied);
                        before = renderer.Calls; PageFrame changed = await RenderAsync(0, 64);
                        Require(renderer.Calls == before + 1 && Hash(changed) != firstHash);
                        var undone = await session.ExecuteAsync(new UndoEditing(), default); Require(undone.Outcome == EditingRequestOutcome.Applied);
                        before = renderer.Calls; Require(Hash(await RenderAsync(0, 64)) == firstHash && renderer.Calls == before + 1);
                        before = renderer.Calls;
                        var stale = await session.ExecuteAsync(new RenderEditingPage(pages[0].Id, initialRevision, 64, 64, view), default);
                        Require(stale.Outcome == EditingRequestOutcome.StateChanged && stale.Rendered is null && renderer.Calls == before);
                        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
                        var early = await session.ExecuteAsync(new RenderEditingPage(pages[0].Id, (await ReadAsync()).Graph.Revision, 64, 64, view), cancelled.Token);
                        Require(early.Outcome == EditingRequestOutcome.Cancelled && early.Rendered is null && renderer.Calls == before);
                        var retained = Stats(factory);
                        using var late = new CancellationTokenSource(); renderer.AfterNative = late.Cancel;
                        var interrupted = await session.ExecuteAsync(new RenderEditingPage(pages[2].Id, (await ReadAsync()).Graph.Revision, 64, 64, view), late.Token);
                        renderer.AfterNative = null;
                        Require(interrupted.Outcome == EditingRequestOutcome.Cancelled && interrupted.Rendered is null && Stats(factory) == retained);
                        before = renderer.Calls; await RenderAsync(2, 64); Require(renderer.Calls == before + 1);
                        ports.Revoked = true; before = renderer.Calls;
                        var refused = await session.ExecuteAsync(new RenderEditingPage(pages[2].Id, (await ReadAsync()).Graph.Revision, 64, 64, view), default);
                        Require(refused.Outcome == EditingRequestOutcome.Unavailable && refused.Rendered is null &&
                            refused.State!.Availability == DocumentEditingAvailability.Denied && renderer.Calls == before && Stats(factory) == (0L, 0));
                        journal.Evidence(new { Scenario = "native-cache-session-assertions", Enabled = capacity > 0, Capacity = capacity,
                            NativeCalls = renderer.Calls, UnsupportedEvidenceForcesMiss = true, DimensionChangeMiss = true,
                            RotateUndoPixelsVerified = true, StaleRevisionRefused = true, CancellationBeforeAndAfterNativeVerified = true,
                            SyntheticRevocationRefused = true, RemainingCachedBytes = Stats(factory).Bytes, RemainingEntries = Stats(factory).Count });
                        return new PageFrame(1, 1, 1, new byte[4], 0);

                        async Task<DocumentEditingViewSnapshot> ReadAsync() => (await session.ExecuteAsync(new ReadEditingState(), default)).State!;
                        async Task<PageFrame> RenderAsync(int page, int edge)
                        {
                            var current = await ReadAsync();
                            var result = await session.ExecuteAsync(new RenderEditingPage(pages[page].Id, current.Graph.Revision, edge, edge, view), default);
                            Require(result.Outcome == EditingRequestOutcome.Unchanged && result.Rendered is not null);
                            return result.Rendered!.Frame;
                        }
                    });
                    if (verified is null) throw new InvalidDataException();
                }
                finally { await session.DisposeAsync(); }
                var closed = await session.ExecuteAsync(new ReadEditingState(), default);
                Require(closed.Outcome == EditingRequestOutcome.Closed && Stats(factory) == (0L, 0));
            }
            File.Delete(named);
        }
        if (await Corpus.HashAsync(Path.Combine(root, "corpus", item.Name)) != item.Sha256) throw new InvalidDataException();
        int remaining = Directory.GetFiles(Path.Combine(root, "cache-session-work"), "*", SearchOption.AllDirectories).Length;
        Require(remaining == 0);
        journal.Evidence(new { Scenario = "native-cache-session-final-cleanup", SourceHashUnchanged = true, RemainingPrivateFiles = remaining });
    }

    private static string Hash(PageFrame frame) => Convert.ToHexString(SHA256.HashData(frame.Pixels));
    private static void Require(bool valid) { if (!valid) throw new InvalidDataException(); }
    private static (long Bytes, int Count) Stats(DocumentEditingSessionFactory factory)
    {
        var cache = factory.GetType().GetField("renditionCache", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(factory)!;
        return ((long, int))cache.GetType().GetMethod("Stats", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cache, [DocumentRenderPurpose.Page])!;
    }

    /// <summary>Counts real native work; only validation support and the deterministic post-native cancellation hook are synthetic.</summary>
    private sealed class PolicyRenderer(ProcessEditingArtifactProvider provider) : IEditingArtifactRenderer, IEditingArtifactCacheValidator
    {
        internal int Calls;
        internal volatile bool ReuseSupported = true;
        internal Action? AfterNative;
        public async Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token) =>
            await provider.IsCacheSourceCurrentAsync(source, token) && ReuseSupported;
        public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int width, int height, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            var frame = await provider.RenderAsync(source, page, annotations, view, width, height, token);
            AfterNative?.Invoke(); return frame;
        }
    }
}
