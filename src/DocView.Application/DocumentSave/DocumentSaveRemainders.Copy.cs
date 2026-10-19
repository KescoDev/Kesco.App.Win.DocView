using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentSaveRemainders
{
    /// <summary>Подготавливает новую независимую копию подтверждённого остатка в поддерживаемом формате и передаёт вызывающей стороне срок жизни отложенного просмотра.</summary>
    /// <remarks>Caller closes the returned handle before the shared provider. Encoding borrows the immutable
    /// remainder while the decision gate excludes discard. Failed candidates stay registered for explicit
    /// cleanup; four failed candidates/eight open copies bound resources. This never repeats the first save,
    /// writes the original, clears dirty state or grants an editable local-draft contract. The original remainder
    /// stays retained until explicit discard after actual window handoff; merely returning a handle is not GUI success.</remarks>
    public Task<DocumentDetachedCopy> OpenIndependentCopyAsync(Guid operationId, CancellationToken token) => RunAsync(operationId,
        "PrepareRemainderCopy", async ct =>
        {
            if (!CanOpenCopy) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var slot = Find(operationId);
            var entry = await evidence.ReadAsync(operationId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); CheckJournal(slot, entry, completed: true);
            await EnsureWorkingRemainderAsync(slot, ct).ConfigureAwait(false);
            IEditingArtifactLease source;
            lock (sync)
            {
                if (openCopies.Count >= 8 || slots.Values.Sum(value => value.CopyCandidates.Count) >= 4)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                source = slot.Lease ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            }
            var pages = source.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), source.Id, index,
                geometry, new(0), geometry.Bounds)).ToImmutableArray();
            var graph = new DocumentEditingState(pages, source.PreferredOutput).Snapshot();
            var candidate = await copyPreparer!.PrepareNativeOutputAsync(graph, [source], ct).ConfigureAwait(false);
            if (candidate is null || ReferenceEquals(candidate, source)) throw new InvalidDataException("Copy preparation returned no independent lease.");
            lock (sync)
            {
                if (openCopies.Values.Any(copy => copy.Owns(candidate)) ||
                    slots.Values.Any(value => ReferenceEquals(value.Lease, candidate) || value.CopyCandidates.Any(lease => ReferenceEquals(lease, candidate))))
                    throw new InvalidDataException("Copy preparation returned an already owned lease.");
                slot.CopyCandidates.Add(candidate); // Сохраняем до возможной потери владения при проверке или отмене.
            }
            var output = new DocumentSaveArtifact(candidate.Id, candidate.PreferredOutput, candidate.NativePages.Length,
                candidate.Bytes, candidate.Sha256); output.Validate();
            if (output.Token == source.Id || output.Pages != pages.Length || output.Format != source.PreferredOutput)
                throw new InvalidDataException("Independent copy differs from the retained native remainder.");
            for (int index = 0; index < pages.Length; index++)
            {
                ct.ThrowIfCancellationRequested(); candidate.NativePages[index].Validate();
                var expected = EditingOutputGeometryPolicy.For(pages[index], graph.Format);
                if (!EditingOutputGeometry.MatchesPrepared(candidate.NativePages[index], expected, graph.Format))
                    throw new InvalidDataException("Independent copy geometry differs from the remainder.");
            }
            ct.ThrowIfCancellationRequested();
            DocumentDetachedCopy? copy = null;
            copy = new(operationId, candidate, copyRenderer!, diagnostics, () =>
            { lock (sync) openCopies.Remove(copy!.Id); });
            lock (sync) { openCopies.Add(copy.Id, copy); slot.CopyCandidates.Remove(candidate); }
            return copy;
        }, token);
}
