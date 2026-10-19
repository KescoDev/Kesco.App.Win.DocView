using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    // Protects absence of the exact image's draft while deletion is awaited; admissions use the same registry gate.
    private readonly Dictionary<int, TaskCompletionSource> archiveMutationReservations = [];

    /// <summary>Защищает только точный опубликованный исходный черновик при самостоятельной отправке полной замены изображения.</summary>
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

    /// <summary>Резервирует изображение без владельца для удаления; действующий, открывающийся или завершающийся черновик сначала требует явного закрытия пользователем.</summary>
    /// <remarks>Used by the root's DocumentImageDeletionService(DIV-127). No source read, implicit discard or
    /// dependency await holds the gate. At most eight reservations; shutdown observes release before disposing
    /// the registry. Caller owns/disposes the returned lease only after the provider has observed its outcome.</remarks>
    internal async Task<IAsyncDisposable> ReserveImageDeletionAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        request.Validate(); return await ReserveArchiveImageWriteAsync(request.ImageId, token).ConfigureAwait(false);
    }

    /// <summary>Защищает замену исходного изображения без владельца для отдельной операции с остатком.</summary>
    internal Task<IAsyncDisposable> ReserveRemainderReplacementAsync(DocumentEditingAccess current, CancellationToken token) =>
        ReserveArchiveImageWriteAsync(current.Image.ImageId, token);

    /// <summary>Совместно резервирует все зафиксированные изображения реального изменения; открытые черновики отклоняются без неявного отбрасывания.</summary>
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

    /// <summary>Атомарно резервирует отсутствие всех затрагиваемых редакторов печатных форм перед единственной отправкой файла на стенде.</summary>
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

    /// <summary>Освобождает одну точную группу под общей блокировкой до завершения её единственного наблюдения закрытия.</summary>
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

    /// <summary>Одно идемпотентное асинхронное освобождение группы, опубликованное до возможного повторного входа из обработчиков.</summary>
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

    /// <summary>Разделяет ограниченное исключение записи без владельца между удалением и заменой остатка, не отбрасывая источник.</summary>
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

    /// <summary>Освобождает только точное резервирование и завершает наблюдение закрытия после выхода из блокировки реестра.</summary>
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

    /// <summary>Одно идемпотентное наблюдение освобождения; отметка принадлежит реестру, заимствование — операции удаления.</summary>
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
