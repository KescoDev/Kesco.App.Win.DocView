using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace DocView.Infrastructure;

public sealed partial class ProcessPageRenderer
{
    private readonly object sourcesSync = new();
    private readonly Dictionary<Guid, SourceAdmission> sources = [];

    private Task<SourceSnapshot> GetSourceSnapshotAsync(DocumentImage image, PageRequest[] requests, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); image.SourceLifetime.ThrowIfCancellationRequested();
        SourceAdmission entry;
        lock (sourcesSync)
        {
            lifetime.Token.ThrowIfCancellationRequested();
            if (!sources.TryGetValue(image.SourceGeneration, out entry!))
            {
                if (image.SourceGeneration == Guid.Empty) throw new ArgumentException("Source generation required.");
                // Keep failures until explicit image invalidation; page demand must never retry source IO.
                foreach (var retired in sources.Where(pair => pair.Value.IsRetired).Select(pair => pair.Key).ToArray())
                    if (sources[retired].Load.IsCompleted) { sources[retired].Dispose(); sources.Remove(retired); }
                if (sources.Count >= 128) throw new PreviewException("Слишком много исходников. Закройте документ и откройте его заново.");
                entry = new(image, requests.Select(request => request.FilePath).ToArray(), sourceBudget ?? SourceSnapshotBudget.Shared, lifetime.Token, sourceAdmissionExecutable ?? executable, logger);
                sources.Add(image.SourceGeneration, entry);
            }
            else if (!entry.Matches(image)) throw new PreviewException("Источник изображения изменился. Обновите документ.");
        }
        return entry.Load.WaitAsync(token);
    }

    private async Task<bool> IsSnapshotCurrentAsync(DocumentImage image, PageFrame cached, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); image.SourceLifetime.ThrowIfCancellationRequested();
        SourceAdmission? entry;
        lock (sourcesSync) sources.TryGetValue(image.SourceGeneration, out entry);
        if (entry is null || entry.IsRetired || !entry.Matches(image)) return false;
        var source = await entry.Load.WaitAsync(token).ConfigureAwait(false);
        using var use = source.Borrow(image.SourceLifetime);
        return cached.SourceGeneration == source.Generation && cached.SourceEvidence is { } evidence &&
            evidence.CopyId == CopyIdentity(source.Path) && evidence.Stamp == source.Stamp;
    }

    private async Task ReleaseSourceSnapshotsAsync()
    {
        SourceAdmission[] owned;
        lock (sourcesSync) { owned = sources.Values.ToArray(); sources.Clear(); }
        foreach (var entry in owned) entry.Retire();
        foreach (var entry in owned)
        {
            try { await entry.Load.ConfigureAwait(false); }
            catch (Exception) { /* The demand task reports admission failures; teardown still releases every owner. */ }
            finally { entry.Dispose(); }
        }
    }

    private sealed class SourceAdmission : IDisposable
    {
        private readonly object sync = new();
        private readonly CancellationTokenSource cancellation;
        private readonly CancellationTokenRegistration registration;
        private SourceSnapshot? source;
        private bool retired;
        private readonly DocumentImage identity;
        private readonly ILogger diagnostics;
        internal bool Matches(DocumentImage image) => identity.ImageId == image.ImageId && identity.DocumentId == image.DocumentId &&
            identity.Format == image.Format && identity.DeclaredPages == image.DeclaredPages && identity.DeclaredBytes == image.DeclaredBytes &&
            identity.ReadOrigin == image.ReadOrigin && identity.SourceRevision == image.SourceRevision && identity.SourceLifetime == image.SourceLifetime &&
            identity.ArchiveRoots.SequenceEqual(image.ArchiveRoots, StringComparer.OrdinalIgnoreCase);
        internal bool IsRetired { get { lock (sync) return retired; } }
        internal Task<SourceSnapshot> Load { get; }
        internal SourceAdmission(DocumentImage image, string[] paths, SourceSnapshotBudget budget, CancellationToken lifetime, string executable, ILogger diagnostics)
        {
            this.diagnostics = diagnostics;
            identity = image with { ArchiveRoots = image.ArchiveRoots.ToArray() };
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(image.SourceLifetime, lifetime);
            registration = cancellation.Token.Register(Retire);
            // Opening a remote read handle can block; no part of source admission runs on the dispatcher.
            Load = Task.Run(async () =>
            {
                var watch = Stopwatch.StartNew();
                SourceSnapshot loaded;
                try { loaded = await SourceSnapshot.LoadFromWorkerAsync(image.SourceGeneration, paths, budget, executable, cancellation.Token, image.DeclaredBytes, diagnostics: diagnostics).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch (Exception error)
                {
                    diagnostics.LogError("Source snapshot admission failed: generation {SourceGeneration}, image {ImageId}, failure {FailureType}, elapsed {ElapsedMs} ms",
                        image.SourceGeneration, image.ImageId, error.GetType().Name, watch.Elapsed.TotalMilliseconds);
                    throw;
                }
                try { diagnostics.LogInformation("Source snapshot admitted: route {ReadRoute}, generation {SourceGeneration}, image {ImageId}, bytes {SourceBytes}, copied {CopiedBytes}, source opens {SourceOpenCount}, expected bytes {ExpectedBytes}, reserved {ReservedBytes}, peak reserved {PeakReservedBytes}, admission {AdmissionMs} ms, elapsed {ElapsedMs} ms",
                    "ArchiveViewer", loaded.Generation, image.ImageId, loaded.Bytes, loaded.CopiedBytes, loaded.SuccessfulSourceOpens,
                    image.DeclaredBytes, budget.ReservedBytes, budget.PeakBytes, loaded.AdmissionMilliseconds, watch.Elapsed.TotalMilliseconds); } catch { }
                lock (sync)
                {
                    if (retired) { loaded.Dispose(); throw new OperationCanceledException(cancellation.Token); }
                    source = loaded; return loaded;
                }
            });
        }
        internal void Retire()
        {
            lock (sync)
            {
                if (retired) return;
                retired = true; source?.Dispose();
            }
        }
        public void Dispose() { Retire(); registration.Dispose(); cancellation.Dispose(); }
    }
}
