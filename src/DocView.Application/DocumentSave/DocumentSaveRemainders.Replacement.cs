using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentSaveRemainders
{
    /// <summary>Закрепляет отдельный запрос замены на стенде после точного первого завершения и новой проверки доступа к исходному изображению.</summary>
    internal Task<DocumentSaveRequest> CaptureReplacementAsync(Guid operationId, DocumentEditingAccess current, CancellationToken token) =>
        RunAsync(operationId, "ReviewRemainderReplacement", async ct =>
        {
            var slot = Find(operationId);
            var first = await evidence.ReadAsync(operationId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); CheckJournal(slot, first, completed: true);
            await EnsureWorkingRemainderAsync(slot, ct).ConfigureAwait(false);
            lock (sync)
            {
                var original = slot.Source.Baseline;
                if (current.Origin is not SimulatorDocumentContext || current.Origin != original.Origin || current.Image != original.Image ||
                    current.Properties.ActorId != slot.ExpectedFirst.ActorId || current.Properties.DocumentId != original.Image.DocumentId ||
                    current.Properties.AllowedFields != DocumentPropertyFields.All)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                if (slot.ReplacementSubmitted) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                if (!slot.PreparationEnded || slot.Lease is null || slot.Remainder is null)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                var draft = new DocumentPropertyDraft(current.Properties.Values, false, string.IsNullOrEmpty(current.Properties.Values.Number),
                    current.Properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray());
                var source = new PreparedRemainderDocumentSaveSource(operationId, slot.Remainder, current);
                var intent = new DocumentSaveIntent(DocumentSaveMode.ReplaceImage, slot.ExpectedFirst.ArchiveId,
                    current.Image.DocumentId, current.Image.ImageId, null, false, null, draft);
                var request = new DocumentSaveRequest(Guid.NewGuid(), slot.ExpectedFirst.ActorId, current.Origin, current.Properties,
                    source, intent, new(slot.Remainder.Format, [], []), [], null, []);
                request.Validate(); slot.ReplacementRequest = request; return request;
            }
        }, token);

    /// <summary>Отмечает точный проверенный запрос до единственной отправки; принятый идентификатор не используется для другого кандидата.</summary>
    internal async Task MarkReplacementSubmittedAsync(DocumentSaveRequest request, CancellationToken token)
    {
        request.Validate();
        if (request.Source is not PreparedRemainderDocumentSaveSource source)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        Slot slot;
        DocumentSaveRemainderSecondCapture second;
        lock (sync)
        {
            slot = Find(source.FirstOperationId);
            if (slot.ReplacementRequest != request || slot.ReplacementSubmitted || slot.Lease is null || slot.Remainder != source.Artifact)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            second = new(request.OperationId, source.Artifact, source.Baseline);
            slot.SecondCapture = second; slot.ReplacementSubmitted = true;
        }
        if (slot.DurableCapture is { } capture)
            await DurableOwner.PinSecondAsync(capture, second, token).ConfigureAwait(false);
    }

    /// <summary>Предоставляет только неизменный файл, зарегистрированный для фактически отправленного второго запроса; владение источником не передаётся.</summary>
    internal DocumentSaveArtifact LendReplacementArtifact(DocumentSaveRequest request)
    {
        request.Validate();
        if (request.Source is not PreparedRemainderDocumentSaveSource source)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        lock (sync)
        {
            var slot = Find(source.FirstOperationId);
            if (!slot.ReplacementSubmitted || slot.ReplacementRequest != request || slot.Lease is null || slot.Remainder != source.Artifact ||
                slot.Lease.Id != source.Artifact.Token || slot.Lease.Bytes != source.Artifact.Bytes || slot.Lease.Sha256 != source.Artifact.Sha256)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return source.Artifact;
        }
    }

    /// <summary>Возвращает закреплённый второй идентификатор для восстановления чтением; отсутствующий или неотправленный запрос не даёт таких полномочий.</summary>
    internal DocumentSaveRemainderSecondCapture GetSubmittedReplacement(Guid firstOperationId)
    {
        lock (sync)
        {
            var slot = Find(firstOperationId);
            if (!slot.ReplacementSubmitted || slot.SecondCapture is null)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
            return slot.SecondCapture;
        }
    }

    /// <summary>Записывает только фактический отказ координатора до допуска как доказательство отсутствия отправки, а не результат, предоставленный пользователем.</summary>
    internal async Task ObserveReplacementResultAsync(DocumentSaveRequest request, DocumentSaveResult result, CancellationToken token)
    {
        if (request.Source is not PreparedRemainderDocumentSaveSource source || result.OperationId != request.OperationId ||
            result.Backend != DocumentSaveBackend.SimulatorArchive || result.Required != request.Required)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        lock (sync)
        {
            var slot = Find(source.FirstOperationId);
            if (slot.ReplacementRequest != request || !slot.ReplacementSubmitted)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            slot.ReplacementResult = result;
        }
        await PersistReplacementRejectionAsync(source.FirstOperationId, token).ConfigureAwait(false);
    }

    /// <summary>Выполняет второе сохранение под той же блокировкой, что отбрасывание и копирование остатка, сохраняя заимствованный файл.</summary>
    internal Task<T> RunReplacementAsync<T>(Guid firstOperationId, Func<CancellationToken, Task<T>> action, CancellationToken token) =>
        RunAsync(firstOperationId, "ReplaceRemainderSource", action, token, TimeSpan.FromMinutes(5));

    /// <summary>Признак пересечения владельцем барьера второй отправки; проверка не может воссоздать эту операцию.</summary>
    internal bool HasSubmittedReplacement(Guid firstOperationId)
    { lock (sync) return Find(firstOperationId).ReplacementSubmitted; }

    /// <summary>Возвращает только фактический ранее наблюдавшийся второй ответ; новое представление не выдумывает отсутствующий результат.</summary>
    internal DocumentSaveResult? LastReplacementResult(Guid firstOperationId)
    { lock (sync) return Find(firstOperationId).ReplacementResult; }

    /// <summary>True только для фактического ответа до допуска, подтверждённого необязательными устойчивыми закрытыми сведениями об отсутствии операции и барьере.</summary>
    internal bool HasConfirmedReplacementNoEffects(Guid firstOperationId)
    { lock (sync) return slots.TryGetValue(firstOperationId, out var slot) && slot.ReplacementNoEffects; }

    /// <summary>Повторяет только выдачу удержанного фактического ответа, но не выводы по отсутствующему журналу и не отправку сохранения.</summary>
    /// <remarks>Caller holds the decision/replacement gate. Failure preserves the actual response but keeps
    /// cleanup/close permission unconfirmed until observation publication is independently acknowledged.</remarks>
    internal async Task PersistReplacementRejectionAsync(Guid firstOperationId, CancellationToken token)
    {
        var slot = Find(firstOperationId);
        DocumentSaveRemainderSecondCapture? second; DocumentSaveResult? result;
        lock (sync)
        {
            if (slot.ReplacementNoEffects) return;
            second = slot.SecondCapture; result = slot.ReplacementResult;
        }
        if (second is null || result is not { Outcome: DocumentSaveOutcome.Rejected, Phase: DocumentSavePhase.Accepted }) return;
        second.ValidateRejection(result);
        if (slot.DurableCapture is { } capture)
            await DurableOwner.ObserveSecondRejectionAsync(capture, second, result, token).ConfigureAwait(false);
        lock (sync)
        {
            slot.SecondCapture = second with { PreAdmissionRejection = result };
            slot.ReplacementNoEffects = true;
        }
    }

    /// <summary>Удерживает фактический ответ координатора, полученный чтением, для точных устойчивых вторых исходных данных без создания повторного запроса.</summary>
    internal void ObserveRecoveredReplacementResult(Guid firstOperationId, DocumentSaveRemainderSecondCapture second, DocumentSaveResult result)
    {
        lock (sync)
        {
            var slot = Find(firstOperationId);
            if (!slot.ReplacementSubmitted || slot.SecondCapture is null || !SameSecondCapture(slot.SecondCapture, second) ||
                result.OperationId != second.OperationId || result.Backend != DocumentSaveBackend.SimulatorArchive ||
                result.Required != DocumentSaveRequiredSteps.PropertiesAndPersons)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            slot.ReplacementResult = result;
        }
    }

    /// <summary>Неизвестный второй результат сохраняет остаток; очистку разрешают только точные подтверждения завершения, прерывания или наблюдаемого отказа до допуска.</summary>
    private async Task CheckReplacementDispositionAsync(Slot slot, CancellationToken token)
    {
        DocumentSaveRemainderSecondCapture? capture;
        lock (sync)
        {
            if (!slot.ReplacementSubmitted || slot.ReplacementNoEffects) return;
            capture = slot.SecondCapture;
        }
        if (capture is null) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var second = await evidence.ReadAsync(capture.OperationId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (second is null) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        DocumentSaveJournalRules.Validate(second);
        var baseline = capture.Baseline;
        var expected = new DocumentSaveExpectedImage(baseline.Image.PrintedFormId, baseline.Image.OriginalStorageId, false);
        if (second.OperationId != capture.OperationId || second.ActorId != slot.ExpectedFirst.ActorId || second.Mode != DocumentSaveMode.ReplaceImage ||
            second.ArchiveId != slot.ExpectedFirst.ArchiveId || second.TargetDocumentId != baseline.Image.DocumentId ||
            second.TargetImageId != baseline.Image.ImageId || second.Required != DocumentSaveRequiredSteps.PropertiesAndPersons ||
            second.ExpectedImage != expected || second.Backend != DocumentSaveBackend.SimulatorArchive)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        if (second.Phase == DocumentSavePhase.Aborted) return;
        if (second.Phase != DocumentSavePhase.Completed || second.Completed != second.Required || second.Artifact != capture.Artifact ||
            second.Identities?.DocumentId != baseline.Image.DocumentId || second.Identities?.ImageId != baseline.Image.ImageId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
    }
}
