using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    // Protects absence of the exact image's draft while deletion is awaited; admissions use the same registry gate.
    private readonly Dictionary<int, TaskCompletionSource> archiveMutationReservations = [];

    /// <summary>Reserves an unchanged captured draft, or atomically reserves its absence, for the distinct remainder replacement.</summary>
    public async Task<DocumentEditingRemainderReservation> ReserveCapturedRemainderReplacementAsync(
        EditingDocumentSaveSource original, DocumentEditingAccess current, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(current);
        if (original.DraftId == Guid.Empty || original.GraphRevision < 0 || original.Baseline.Origin != current.Origin ||
            original.Baseline.Image != current.Image)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        int imageId = current.Image.ImageId;
        var marker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Entry? entry;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || archiveMutationReservations.Count >= MaximumOwners ||
                archiveMutationReservations.ContainsKey(imageId) || stampReservations.ContainsKey(imageId) ||
                uncertainStamps.ContainsKey(imageId) || savePreparations.ContainsKey(imageId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (owners.TryGetValue(imageId, out entry) && (!entry.Published || entry.Retiring is not null ||
                entry.Handle?.DraftId != original.DraftId || (entry.Handle?.Key ?? entry.Key).Origin != original.Baseline.Origin ||
                (entry.Handle?.Key ?? entry.Key).Image != original.Baseline.Image))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            archiveMutationReservations.Add(imageId, marker);
        }
        finally { gate.Release(); }
        DocumentEditingSession? session = null;
        Guid fence = Guid.NewGuid();
        try
        {
            if (entry is not null)
            {
                var opened = await entry.Opening!.WaitAsync(token).ConfigureAwait(false);
                session = opened.Session ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                var result = await session.ExecuteAsync(new BeginRemainderReplacementFence(fence, original, current), token).ConfigureAwait(false);
                if (result.Outcome != EditingRequestOutcome.Applied)
                    throw new DocumentSaveOperationException(result.Outcome == EditingRequestOutcome.Busy ? DocumentSaveIssue.Busy : DocumentSaveIssue.Conflict);
            }
            return new(async outcome =>
            {
                try
                {
                    if (session is not null)
                    {
                        var result = await session.FinishRemainderFenceAsync(fence, outcome).ConfigureAwait(false);
                        if (result.Outcome is not (EditingRequestOutcome.Applied or EditingRequestOutcome.Closed))
                            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                    }
                }
                finally { await ReleaseImageDeletionAsync(imageId, marker).ConfigureAwait(false); }
            });
        }
        catch
        {
            await ReleaseImageDeletionAsync(imageId, marker).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Protects only the exact published source draft during standalone full-image replacement dispatch.</summary>
    /// <remarks>The immutable output has already transferred to save preparation. The stand boundary owns
    /// this finite lease until its actual dispatch outcome; source dirty/history state is retained, never
    /// checkpointed. No missing/different/retiring source may be reopened or substituted. Stamp/preparation,
    /// new view admission and retirement share the same bounded marker and shutdown observation.</remarks>
    public async Task<IAsyncDisposable> ReserveEditingReplacementAsync(EditingDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Baseline.Origin is not SimulatorDocumentContext || source.DraftId == Guid.Empty)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        int imageId = source.Baseline.Image.ImageId;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || archiveMutationReservations.Count >= MaximumOwners ||
                archiveMutationReservations.ContainsKey(imageId) || stampReservations.ContainsKey(imageId) ||
                uncertainStamps.ContainsKey(imageId) || savePreparations.ContainsKey(imageId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (!owners.TryGetValue(imageId, out var entry) || !entry.Published || entry.Handle?.DraftId != source.DraftId ||
                entry.Key.Origin != source.Baseline.Origin || entry.Key.Image != source.Baseline.Image)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (entry.Retiring is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            archiveMutationReservations.Add(imageId, completion);
        }
        finally { gate.Release(); }
        return new ImageDeletionReservation(this, imageId, completion);
    }

    /// <summary>Reserves an owner-free image for B13 deletion; an active/opening/retiring draft requires explicit user closure first.</summary>
    /// <remarks>Used by the root's DocumentImageDeletionService(DIV-127). No source read, implicit discard or
    /// dependency await holds the gate. At most eight reservations; shutdown observes release before disposing
    /// the registry. Caller owns/disposes the returned lease only after the provider has observed its outcome.</remarks>
    internal async Task<IAsyncDisposable> ReserveImageDeletionAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        request.Validate(); return await ReserveArchiveImageWriteAsync(request.ImageId, token).ConfigureAwait(false);
    }

    /// <summary>Protects owner-free original-image replacement for the separate remainder workflow(DIV-130).</summary>
    internal Task<IAsyncDisposable> ReserveRemainderReplacementAsync(DocumentEditingAccess current, CancellationToken token) =>
        ReserveArchiveImageWriteAsync(current.Image.ImageId, token);

    /// <summary>Reserves all captured native mutation images together; open drafts are refused without implicit discard.</summary>
    public async Task<IAsyncDisposable> ReserveNativeArchiveMutationAsync(NativeArchiveMutationRequest request, CancellationToken token)
    {
        request.Validate(); var images = request.First.Images.Concat(request.Second?.Images ?? []).Select(image => image.ImageId).Distinct().ToArray();
        var marker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || archiveMutationReservations.Values.Distinct().Count() >= MaximumOwners ||
                archiveMutationReservations.Count + images.Length > MaximumOwners * 2048 ||
                images.Any(image => owners.ContainsKey(image) || archiveMutationReservations.ContainsKey(image) || stampReservations.ContainsKey(image) ||
                    uncertainStamps.ContainsKey(image) || savePreparations.ContainsKey(image))) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            foreach (int image in images) archiveMutationReservations.Add(image, marker);
        }
        finally { gate.Release(); }
        return new PrintedReplacementReservation(this, images, marker);
    }

    /// <summary>Reserves absence of all affected printed-form editors atomically before the stand's one file dispatch.</summary>
    /// <remarks>DIV-131. Root save boundary supplies actual full facts from its own namespace. Busy never
    /// discards drafts or waits for a hidden user choice. At most8 image markers; caller holds/disposes
    /// the lease after actual dispatch outcome. Shutdown observes the group only after every marker releases.</remarks>
    public async Task<IAsyncDisposable> ReservePrintedFormReplacementAsync(DocumentMergeFacts before, int formId, CancellationToken token)
    {
        if (DocumentPrintedFormReplacementRules.Review(before, formId) != DocumentArchiveMutationIssue.None)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        int[] images = before.Images.Where(image => image.PrintedFormId == formId).Select(image => image.ImageId).ToArray();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || archiveMutationReservations.Count + images.Length > MaximumOwners ||
                images.Any(imageId => owners.ContainsKey(imageId) || archiveMutationReservations.ContainsKey(imageId) ||
                    stampReservations.ContainsKey(imageId) || uncertainStamps.ContainsKey(imageId) || savePreparations.ContainsKey(imageId)))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            foreach (int imageId in images) archiveMutationReservations.Add(imageId, completion);
        }
        finally { gate.Release(); }
        return new PrintedReplacementReservation(this, images, completion);
    }

    /// <summary>Releases one exact group under the shared gate before completing its single shutdown observation.</summary>
    private async Task ReleasePrintedReplacementAsync(int[] images, TaskCompletionSource marker)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (images.Any(imageId => !archiveMutationReservations.TryGetValue(imageId, out var current) || !ReferenceEquals(current, marker)))
                throw new InvalidOperationException("Printed replacement reservation identity changed.");
            foreach (int imageId in images) archiveMutationReservations.Remove(imageId);
        }
        catch (Exception error) { marker.TrySetException(error); throw; }
        finally { gate.Release(); }
        marker.TrySetResult();
    }

    /// <summary>One idempotent asynchronous group release, published before callbacks can reenter disposal.</summary>
    private sealed class PrintedReplacementReservation(DocumentEditingOwnerRegistry owner, int[] images, TaskCompletionSource marker) : IAsyncDisposable
    {
        // Protects the shared release task; no registry callbacks execute under this lock.
        private readonly object sync = new();
        private Task? release;
        public ValueTask DisposeAsync()
        {
            TaskCompletionSource completion;
            lock (sync)
            {
                if (release is not null) return new(release);
                completion = new(TaskCreationOptions.RunContinuationsAsynchronously); release = completion.Task;
            }
            _ = ObserveAsync(completion); return new(release);
        }
        private async Task ObserveAsync(TaskCompletionSource completion)
        {
            try { await owner.ReleasePrintedReplacementAsync(images, marker).ConfigureAwait(false); completion.TrySetResult(); }
            catch (Exception error) { completion.TrySetException(error); }
        }
    }

    /// <summary>Shares bounded owner-free write exclusion across deletion and remainder replacement, without source discard.</summary>
    private async Task<IAsyncDisposable> ReserveArchiveImageWriteAsync(int imageId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || owners.ContainsKey(imageId) ||
                archiveMutationReservations.ContainsKey(imageId) || stampReservations.ContainsKey(imageId) ||
                uncertainStamps.ContainsKey(imageId) || savePreparations.ContainsKey(imageId) ||
                archiveMutationReservations.Count >= MaximumOwners)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            archiveMutationReservations.Add(imageId, completion);
        }
        finally { gate.Release(); }
        return new ImageDeletionReservation(this, imageId, completion);
    }

    /// <summary>Releases only the exact reservation and completes its shutdown observation after leaving the registry gate.</summary>
    private async Task ReleaseImageDeletionAsync(int imageId, TaskCompletionSource completion)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!archiveMutationReservations.TryGetValue(imageId, out var current) || !ReferenceEquals(current, completion))
                throw new InvalidOperationException("Image deletion reservation identity changed.");
            archiveMutationReservations.Remove(imageId);
        }
        finally { gate.Release(); completion.TrySetResult(); }
    }

    /// <summary>One idempotent release observation; registry owns the marker, deletion workflow owns this lease.</summary>
    private sealed class ImageDeletionReservation(DocumentEditingOwnerRegistry owner, int imageId, TaskCompletionSource marker) : IAsyncDisposable
    {
        // Guards publication of the release task before any async callback may reenter disposal.
        private readonly object sync = new();
        private Task? release;
        public ValueTask DisposeAsync()
        {
            TaskCompletionSource completion;
            lock (sync)
            {
                if (release is not null) return new(release);
                completion = new(TaskCreationOptions.RunContinuationsAsynchronously); release = completion.Task;
            }
            _ = ObserveAsync(completion); return new(release);
        }
        private async Task ObserveAsync(TaskCompletionSource completion)
        {
            try { await owner.ReleaseImageDeletionAsync(imageId, marker).ConfigureAwait(false); completion.TrySetResult(); }
            catch (Exception error) { completion.TrySetException(error); }
        }
    }
}
