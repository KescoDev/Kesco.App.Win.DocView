using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <summary>Устойчиво сохраняет новое точное намерение сопутствующего файла до единственного копирования рабочим процессом; потеря подтверждения сохраняет сведения, но не запускает повторное копирование.</summary>
    public Task RetainAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); capture.Validate();
        return OwnedAsync("RetainRemainder", capture.First.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            RequireRemainderBinding(current.State, capture);
            var existing = current.State.Remainders.SingleOrDefault(x => x.First.OperationId == capture.First.OperationId);
            if (existing is not null)
            {
                RequireExactRemainder(existing, capture);
                if (existing.State is not (DocumentSaveRemainderPersistenceState.Intent or DocumentSaveRemainderPersistenceState.Sealed))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                await VerifyRemainderCoreAsync(current, existing, ct).ConfigureAwait(false);
                return true;
            }
            RequireCurrentRemainderSource(current.State, capture.Source.Baseline);
            if (current.State.Remainders.Length >= StandSaveCatalogRepository.MaximumOperations ||
                current.State.Remainders.Count(x => x.State != DocumentSaveRemainderPersistenceState.Released) >= StandSaveCatalogRepository.MaximumPendingRemainders)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            var intent = StandSaveCatalogRepository.RemainderIntent(capture);
            current = await repository.WriteObservedAsync(current, current.State with
            { Revision = checked(current.State.Revision + 1), Remainders = current.State.Remainders.Add(intent) }, ct).ConfigureAwait(false);
            await artifacts.RetainAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
            await VerifyRemainderCoreAsync(current, intent, ct).ConfigureAwait(false);
            return true;
        }, token);
    }

    /// <summary>Читает ограниченные ожидающие закрытые наблюдения без открытия источника, повторения, изменения указателя и выделения нового идентификатора.</summary>
    public Task<ImmutableArray<DocumentSaveRemainderPersistenceRecord>> ReadPendingAsync(CancellationToken token) =>
        OwnedAsync("ReadRemainders", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            return current.State.Remainders.Where(x => x.State != DocumentSaveRemainderPersistenceState.Released)
                .Select(x => StandSaveCatalogRepository.RemainderRecord(current.State, x)).ToImmutableArray();
        }, token);

    /// <summary>Независимо проверяет ожидающий сопутствующий файл и подтверждает только точный ранее защищённый файл рабочего процесса.</summary>
    /// <remarks>Cleanup-state observations do not assert that a file is still present; they can never reopen or republish it.</remarks>
    public Task<DocumentSaveRemainderPersistenceRecord> VerifyAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); capture.Validate();
        return OwnedAsync("VerifyRemainder", capture.First.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            var value = RequireRemainder(current.State, capture);
            return await VerifyRemainderCoreAsync(current, value, ct).ConfigureAwait(false);
        }, token);
    }

    /// <summary>Передаёт новый скопированный временный источник только из точного независимо проверенного защищённого сопутствующего файла.</summary>
    /// <remarks>The caller retains the returned lease before inspecting it and owns disposal. A missing/corrupt
    /// file leaves its mapping visible; this method never recreates or deletes the durable companion.</remarks>
    public Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); capture.Validate();
        return OwnedAsync("OpenRemainder", capture.First.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            var value = RequireRemainder(current.State, capture);
            var observed = await VerifyRemainderCoreAsync(current, value, ct).ConfigureAwait(false);
            if (observed.State != DocumentSaveRemainderPersistenceState.Sealed)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            return await artifacts.OpenCompanionAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
        }, token);
    }

    /// <summary>Устойчиво закрепляет второй барьер после подтверждения завершения первого каталога и свежих проверок источника до единственной отправки.</summary>
    /// <remarks>A repeat with the same exact pin only observes it. An existing changed pin or already dispatched
    /// second cannot become a new request, even when the coordinator journal response is missing.</remarks>
    public Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); ArgumentNullException.ThrowIfNull(second); second.Validate(capture);
        if (second.PreAdmissionRejection is not null) throw new ArgumentException("A new pin cannot manufacture a rejection observation.");
        return OwnedAsync("PinRemainderSecond", second.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            var value = RequireRemainder(current.State, capture);
            if (value.State != DocumentSaveRemainderPersistenceState.Sealed)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            if (value.Second is { } existing)
            {
                if (!StandSaveCatalogRepository.MatchesRemainderSecond(existing, second))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                return true;
            }
            var first = current.State.Operations.SingleOrDefault(x => x.OperationId == capture.First.OperationId);
            if (first is null || first.Phase != StandCatalogSavePhase.Finalized || first.Completed != first.Required)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            RequireCurrentRemainderSource(current.State, second.Baseline);
            await artifacts.VerifyAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
            await PublishRemainderAsync(current, value, value with
            { Second = StandSaveCatalogRepository.RemainderSecond(second) }, ct).ConfigureAwait(false);
            return true;
        }, token);
    }

    /// <summary>Сохраняет фактический ответ до допуска после доказательства отсутствия закрытой отправки под закреплённым идентификатором.</summary>
    /// <remarks>Caller is the Application workflow observing its real coordinator response. The same-CAS
    /// absence/fence prevents a later private allocation; a journal absence alone never invokes this method.
    /// Failed publication retains uncertainty and permits observation retry, never source dispatch replay.</remarks>
    public Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second,
        DocumentSaveResult rejection, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); ArgumentNullException.ThrowIfNull(second);
        second.Validate(capture); second.ValidateRejection(rejection);
        return OwnedAsync("ObserveRemainderRejection", second.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            var value = RequireRemainder(current.State, capture);
            if (value.State != DocumentSaveRemainderPersistenceState.Sealed || value.Second is not { } pin ||
                !StandSaveCatalogRepository.MatchesRemainderSecond(pin, second) ||
                current.State.Operations.Any(x => x.OperationId == second.OperationId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            if (pin.PreAdmissionRejection is { } observed)
            {
                if (!SameRejection(observed, rejection)) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                return true;
            }
            await PublishRemainderAsync(current, value, value with
            { Second = pin with { PreAdmissionRejection = rejection } }, ct).ConfigureAwait(false);
            return true;
        }, token);

        static bool SameRejection(DocumentSaveResult x, DocumentSaveResult y) =>
            x.OperationId == y.OperationId && x.Outcome == y.Outcome && x.Phase == y.Phase && x.Identities == y.Identities &&
            x.Required == y.Required && x.Completed == y.Completed && x.Issue == y.Issue && x.Backend == y.Backend &&
            x.FollowUpIssues.SequenceEqual(y.FollowUpIssues);
    }

    /// <summary>Записывает явную подтверждённую приложением очистку, затем удаляет только собственные файл и запись этого сопутствующего результата.</summary>
    /// <remarks>Application must verify first/second disposition before calling. Source/canonical files are
    /// untouched. Interrupted cleanup repeats only deletion under exact historical ownership, never encoding
    /// or save. Missing FileCreated proof refuses an existing file in the worker; Released history remains.</remarks>
    public Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); capture.Validate();
        return OwnedAsync("ReleaseRemainder", capture.First.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            RequireRemainderBinding(current.State, capture);
            var value = current.State.Remainders.SingleOrDefault(x => x.First.OperationId == capture.First.OperationId);
            // Отсутствие отображения означает, что этот упорядоченный протокол не получил права копировать. Предполагаемый файл не удаляем.
            if (value is null) return true;
            RequireExactRemainder(value, capture);
            if (value.State == DocumentSaveRemainderPersistenceState.Released) return true;
            if (value.State != DocumentSaveRemainderPersistenceState.ReleaseRequested)
            {
                var intent = value with { State = DocumentSaveRemainderPersistenceState.ReleaseRequested };
                current = await PublishRemainderAsync(current, value, intent, ct).ConfigureAwait(false);
                value = intent;
            }
            await artifacts.ReleaseAsync(capture.RetentionOperationId, ct).ConfigureAwait(false);
            await PublishRemainderAsync(current, value, value with { State = DocumentSaveRemainderPersistenceState.Released }, ct).ConfigureAwait(false);
            return true;
        }, token);
    }

    /// <summary>Разрешает текущую фиксацию и закрепление только при полной фактической версии источника и исходных запретах подписей.</summary>
    private void RequireCurrentRemainderSource(StandSaveCatalog state, DocumentEditingAccess baseline)
    {
        RequireOrigin(state, baseline.Origin);
        var document = RequireDocument(state, baseline.Properties.DocumentId);
        var image = state.Images.SingleOrDefault(x => x.Metadata.ImageId == baseline.Image.ImageId)?.Metadata;
        if (image != baseline.Image || !document.HasSameRevision(baseline.Properties))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        if (document.Signatures.Any(x => x.ImageId == image.ImageId || x.ImageId is null && x.SignedAt > image.ModifiedAt))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
    }

    /// <summary>Историческое наблюдение остаётся связано с настроенными исполнителем, архивом и пространством без требования устаревших исходных строк.</summary>
    private void RequireRemainderBinding(StandSaveCatalog state, DocumentSaveRemainderPersistenceCapture capture)
    {
        if (!Volatile.Read(ref directory).ActorEnabled || capture.First.ActorId != actorId || capture.First.ArchiveId != archiveId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        RequireOrigin(state, capture.Source.Baseline.Origin);
    }

    private StandSavedRemainder RequireRemainder(StandSaveCatalog state, DocumentSaveRemainderPersistenceCapture capture)
    {
        RequireRemainderBinding(state, capture);
        var value = state.Remainders.SingleOrDefault(x => x.First.OperationId == capture.First.OperationId)
            ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        RequireExactRemainder(value, capture); return value;
    }

    private static void RequireExactRemainder(StandSavedRemainder value, DocumentSaveRemainderPersistenceCapture capture)
    {
        if (!StandSaveCatalogRepository.MatchesRemainder(value, capture))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
    }

    /// <summary>Публикует только защищённое наблюдение ранее сопоставленного файла с условной заменой всего каталога без повтора записи.</summary>
    private async Task<DocumentSaveRemainderPersistenceRecord> VerifyRemainderCoreAsync(StandCatalogRevision current,
        StandSavedRemainder value, CancellationToken token)
    {
        if (value.State is DocumentSaveRemainderPersistenceState.Intent or DocumentSaveRemainderPersistenceState.Sealed)
        {
            await artifacts.VerifyAsync(value.RetentionOperationId, value.Artifact, token).ConfigureAwait(false);
            if (value.State == DocumentSaveRemainderPersistenceState.Intent)
            {
                var sealedValue = value with { State = DocumentSaveRemainderPersistenceState.Sealed };
                current = await PublishRemainderAsync(current, value, sealedValue, token).ConfigureAwait(false);
                value = sealedValue;
            }
        }
        return StandSaveCatalogRepository.RemainderRecord(current.State, value);
    }

    /// <summary>Сохраняет посторонние закрытые строки и историю, условно продвигая ровно одну запись сопутствующего файла.</summary>
    private Task<StandCatalogRevision> PublishRemainderAsync(StandCatalogRevision current, StandSavedRemainder old,
        StandSavedRemainder next, CancellationToken token) => repository.WriteObservedAsync(current, current.State with
        {
            Revision = checked(current.State.Revision + 1),
            Remainders = current.State.Remainders.SetItem(current.State.Remainders.IndexOf(old), next)
        }, token);
}
