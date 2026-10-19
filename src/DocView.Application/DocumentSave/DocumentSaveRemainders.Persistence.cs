using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentSaveRemainders
{
    private IDocumentSaveRemainderPersistence DurableOwner => persistence ??
        throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);

    /// <summary>Ограниченный набор ожидающих первых идентификаторов для восстановления и решений пользователя, включая неактивные устойчивые сопутствующие файлы.</summary>
    /// <remarks>No file open or save is started by reading these identities. They remain separate from temporary ownership count.</remarks>
    public ImmutableArray<Guid> PendingOperationIds { get { lock (sync) return slots.Keys.ToImmutableArray(); } }

    /// <summary>Импортирует только закрытые наблюдения восстановления; не воссоздаёт первый запрос, кодирование, открытие файла, запись источника и вторую отправку.</summary>
    /// <remarks>Runtime calls once before exposing services; later explicit reloads merge exact captures without
    /// clearing live ownership or a locally crossed second barrier. Malformed/foreign/changed records fail visibly.</remarks>
    public Task RestoreAsync(CancellationToken token) => RunAsync(Guid.Empty, "RestoreRemainders", async ct =>
    {
        if (persistence is null) return true;
        var pending = await persistence.ReadPendingAsync(ct).ConfigureAwait(false);
        if (pending.IsDefault || pending.Length > MaximumSlots || pending.Any(x => x is null))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var ids = new HashSet<Guid>();
        foreach (var record in pending)
        {
            ct.ThrowIfCancellationRequested(); record.Capture.Validate(); record.Second?.Validate(record.Capture);
            if (!Enum.IsDefined(record.State) || record.State == DocumentSaveRemainderPersistenceState.Released ||
                record.State == DocumentSaveRemainderPersistenceState.Intent && record.Second is not null ||
                !ids.Add(record.Capture.First.OperationId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        }
        lock (sync)
        {
            if (slots.Keys.Union(ids).Count() > MaximumSlots) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            // Проверяем всё объединение до публикации любого заново восстановленного места.
            foreach (var record in pending)
                if (slots.TryGetValue(record.Capture.First.OperationId, out var old) &&
                    (old.DurableCapture is null || !SameDurableCapture(old.DurableCapture, record.Capture) ||
                     old.DurableState is { } state && (int)record.State < (int)state ||
                     old.SecondCapture is { } second && record.Second is { } recovered &&
                     (!SameSecondCapture(second, recovered) || second.PreAdmissionRejection is not null &&
                       (recovered.PreAdmissionRejection is null || !SameRejection(second.PreAdmissionRejection, recovered.PreAdmissionRejection)))))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            foreach (var record in pending)
            {
                if (!slots.TryGetValue(record.Capture.First.OperationId, out var old))
                    slots.Add(record.Capture.First.OperationId, new(record));
                else
                {
                    old.DurableState = record.State;
                    if (record.Second is { } second)
                    {
                        old.SecondCapture ??= second; old.ReplacementSubmitted = true;
                        if (second.PreAdmissionRejection is { } rejection)
                        { old.SecondCapture = second; old.ReplacementResult = rejection; old.ReplacementNoEffects = true; }
                    }
                }
            }
        }
        return true;
    }, token, namespaceObservation: true);

    /// <summary>Сохраняет независимо принадлежащий защищённый остаток до подтверждения подготовкой выбранного результата первому координатору.</summary>
    /// <remarks>Called from DocumentSavePreparation after source reauthorization. Capture precedes the adapter call
    /// so lost copy/mapping responses retain exact identity. The optional adapter binds the actual backend/actor;
    /// retaining a native companion never grants source replacement authority.</remarks>
    internal Task PersistPreparedAsync(Guid operationId, CancellationToken token) => RunAsync(operationId, "PersistRemainder", async ct =>
    {
        if (persistence is null) return true;
        var slot = Find(operationId);
        DocumentSaveRemainderPersistenceCapture capture;
        lock (sync)
        {
            if (slot.Lease is null || slot.Selected is null || slot.Remainder is null || !slot.WorkingVerified)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            slot.DurableCapture ??= new(Guid.NewGuid(), slot.ExpectedFirst, slot.Source, slot.Remainder);
            capture = slot.DurableCapture; capture.Validate();
            slot.DurableState ??= DocumentSaveRemainderPersistenceState.Intent;
        }
        await persistence.RetainAsync(capture, ct).ConfigureAwait(false);
        lock (sync) slot.DurableState = DocumentSaveRemainderPersistenceState.Sealed;
        return true;
    }, token);

    /// <summary>Перед остановкой поставщика выводит из временного владения только независимо проверенные сопутствующие файлы.</summary>
    /// <remarks>Runtime calls before dependency disposal and after save-queue drain. The shared decision gate
    /// excludes copy/discard/second borrowing. Open windows, active preparations and failed candidates refuse close.
    /// No durable file is deleted and no unknown operation is replayed. A later decision lazily opens a new lease.</remarks>
    public Task TransferForShutdownAsync(CancellationToken token) => RunAsync(Guid.Empty, "TransferRemainders", async ct =>
    {
        Slot[] retained;
        lock (sync)
        {
            if (openCopies.Count != 0 || slots.Values.Any(x => !x.PreparationEnded || x.CopyCandidates.Count != 0))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            retained = slots.Values.Where(x => x.Lease is not null).ToArray();
        }
        foreach (var slot in retained)
        {
            await PersistReplacementRejectionAsync(slot.ExpectedFirst.OperationId, ct).ConfigureAwait(false);
            var capture = slot.DurableCapture ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            var observed = await DurableOwner.VerifyAsync(capture, ct).ConfigureAwait(false);
            if (!SameDurableCapture(capture, observed.Capture) || observed.State != DocumentSaveRemainderPersistenceState.Sealed ||
                slot.SecondCapture is { } second && (observed.Second is null || !SameSecondCapture(second, observed.Second) ||
                    second.PreAdmissionRejection is { } rejection && (observed.Second.PreAdmissionRejection is null ||
                        !SameRejection(rejection, observed.Second.PreAdmissionRejection))))
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            var lease = slot.Lease!;
            await lease.DisposeAsync().ConfigureAwait(false);
            lock (sync) { slot.Lease = null; slot.WorkingVerified = false; slot.DurableState = observed.State; }
        }
        return true;
    }, token, namespaceObservation: true);

    /// <summary>Отложенно открывает обновлённый рабочий токен под уже удерживаемой блокировкой решения и удерживает его до проверки и отмены.</summary>
    private async Task EnsureWorkingRemainderAsync(Slot slot, CancellationToken token)
    {
        IEditingArtifactLease? lease;
        lock (sync)
        {
            if (slot.DurableState is DocumentSaveRemainderPersistenceState.ReleaseRequested or DocumentSaveRemainderPersistenceState.Released)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            if (slot.WorkingVerified && slot.Lease is not null) return;
            lease = slot.Lease;
        }
        var capture = slot.DurableCapture ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (lease is null)
        {
            lease = await DurableOwner.OpenAsync(capture, token).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(lease);
            lock (sync)
            {
                if (openCopies.Values.Any(copy => copy.Owns(lease)) || slots.Values.Any(x =>
                    ReferenceEquals(x.Lease, lease) || x.CopyCandidates.Any(candidate => ReferenceEquals(candidate, lease))))
                    throw new InvalidDataException("Recovered companion ownership alias.");
                slot.Lease = lease; // Владение поставщиком не теряется при последующей проверке или отмене.
            }
        }
        var renewed = new DocumentSaveArtifact(lease.Id, lease.PreferredOutput, lease.NativePages.Length, lease.Bytes, lease.Sha256);
        renewed.Validate();
        if (renewed.Format != capture.Remainder.Format || renewed.Pages != capture.Remainder.Pages || renewed.Bytes != capture.Remainder.Bytes ||
            !string.Equals(renewed.Sha256, capture.Remainder.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        foreach (var page in lease.NativePages) { token.ThrowIfCancellationRequested(); page.Validate(); }
        lock (sync) { slot.Remainder = renewed; slot.WorkingVerified = true; slot.DurableState = DocumentSaveRemainderPersistenceState.Sealed; }
    }

    /// <summary>Подсчитывает фактические владение и допуск поставщика; неактивные устойчивые метаданные не влияют на отказ закрытия.</summary>
    private static bool OwnsTemporaryFiles(Slot value) => !value.PreparationEnded || value.Lease is not null || value.CopyCandidates.Count != 0;
    /// <summary>Сравнивает неизменные сведения первого сохранения, источника и содержимого без сравнения записей по массивам свойств и без запроса повторного выполнения.</summary>
    private static bool SameDurableCapture(DocumentSaveRemainderPersistenceCapture x, DocumentSaveRemainderPersistenceCapture y) =>
        x.RetentionOperationId == y.RetentionOperationId && x.First == y.First && x.Remainder == y.Remainder &&
        x.Source.DraftId == y.Source.DraftId && x.Source.GraphRevision == y.Source.GraphRevision &&
        x.Source.Baseline.Origin == y.Source.Baseline.Origin && x.Source.Baseline.Image == y.Source.Baseline.Image &&
        x.Source.Baseline.Properties.HasSameRevision(y.Source.Baseline.Properties);
    /// <summary>Сохраняет исходный отправленный токен и полную проверенную версию источника при обновлении рабочих заимствований.</summary>
    private static bool SameSecondCapture(DocumentSaveRemainderSecondCapture x, DocumentSaveRemainderSecondCapture y) =>
        x.OperationId == y.OperationId && x.Artifact == y.Artifact && x.Baseline.Origin == y.Baseline.Origin &&
        x.Baseline.Image == y.Baseline.Image && x.Baseline.Properties.HasSameRevision(y.Baseline.Properties);
    /// <summary>Сравнивает точные фактические ответы из замкнутого набора без ссылочного сравнения неизменных массивов.</summary>
    private static bool SameRejection(DocumentSaveResult x, DocumentSaveResult y) =>
        x.OperationId == y.OperationId && x.Outcome == y.Outcome && x.Phase == y.Phase && x.Identities == y.Identities &&
        x.Required == y.Required && x.Completed == y.Completed && x.Issue == y.Issue && x.Backend == y.Backend &&
        x.FollowUpIssues.SequenceEqual(y.FollowUpIssues);
}
