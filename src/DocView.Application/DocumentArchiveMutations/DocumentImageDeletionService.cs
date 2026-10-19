using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Точное удаление и устойчивое восстановление результата под управлением поставщика; SQL и очистка файлов от вызывающей стороны не принимаются.</summary>
/// <remarks>Boundary rechecks current facts and records its operation proof, has finite bounded
/// concurrency, and never repeats a mutation on recovery. Native preflight/local reservations are not
/// cross-client CAS: the original procedure remains final authority. Native implementation preserves the original
/// image-delete procedure/parameters and server-owned audit/transaction effects. Stand implementation is
/// explicit and never claims SQL or physical deletion parity.</remarks>
public interface IDocumentImageDeletionBoundary
{
    /// <summary>Явное происхождение; совпадение числовых идентификаторов имитатора не разрешает действия в реальном архиве.</summary>
    DocumentSaveBackend Backend { get; }
    /// <summary>Признак полноты контракта удаления, намерения и подтверждения данного поставщика; недоступность запрещает запись.</summary>
    bool CanDeleteImages { get; }
    /// <summary>Читает полные текущие разрешённые сведения без файлов, побочных эффектов и загрузки архивных байтов.</summary>
    Task<DocumentMergeFacts?> ReadDeletionFactsAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Принимает одно неизменное подтверждённое намерение; повтор с тем же идентификатором возвращает точное подтверждение без повторения действий.</summary>
    Task<DocumentImageDeletionResult> DeleteImageOnceAsync(DocumentImageDeletionRequest request, CancellationToken token);
    /// <summary>Читает историческое подтверждение только точного источника и операции; не повторяет запись и не угадывает идентификаторы.</summary>
    Task<DocumentImageDeletionReceipt?> RecoverImageDeletionAsync(DocumentReadContext origin, Guid operationId, CancellationToken token);
}

/// <summary>Необязательное чтение сохранённых результатов, включая удержанный отказ до отправки.</summary>
/// <remarks>The provider checks the exact actor/origin/document/image/operation against its retained capture.
/// Missing evidence returns null; recovery never invokes deletion or infers success from current absence.</remarks>
public interface IDocumentImageDeletionRecoveryOutcomeReader
{
    /// <summary>Читает один точный исторический результат без получения полномочий записи и повторного изменения.</summary>
    Task<DocumentImageDeletionResult?> ReadImageDeletionOutcomeAsync(DocumentReadContext origin, Guid operationId,
        int documentId, int imageId, CancellationToken token);
}

/// <summary>Независимая от БД операция удаления изображения с ограниченным сроком для переносимого состояния подтверждённой цели.</summary>
/// <remarks>One active and sixteen waiting caller-owned tasks; two-minute deadline includes queueing. UI
/// confirmation stays outside this service. Provider rechecks facts and owns durable intent/proof. Missing
/// response, cancellation or recovery evidence is unknown, never replay. No UI context, physical deletion,
/// acquisition cleanup, undo or file-save checkpoint. Common logs contain operation/outcome/time only.</remarks>
public sealed class DocumentImageDeletionService : IAsyncDisposable
{
    private readonly IDocumentImageDeletionBoundary boundary;
    private readonly ILogger logger;
    private readonly DocumentEditingOwnerRegistry? editingOwners;
    // Bounds local demand without promising exclusion against independent legacy clients.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;
    // Publishes accepted drain observations before cancellation callbacks; prevents new work after shutdown begins.
    private readonly object lifetimeSync = new();
    private readonly HashSet<Task> observations = [];
    private readonly CancellationTokenSource lifetime = new();
    private Task? shutdown;
    /// <summary>Связывает поставщика с ограниченным сроком, журнал и фактический корневой реестр редактирования; сборка без интерфейса может не включать реестр.</summary>
    public DocumentImageDeletionService(IDocumentImageDeletionBoundary boundary, ILogger<DocumentImageDeletionService> logger,
        DocumentEditingOwnerRegistry? editingOwners = null)
    {
        this.boundary = boundary ?? throw new ArgumentNullException(nameof(boundary));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.editingOwners = editingOwners;
        if (!Enum.IsDefined(boundary.Backend)) throw new ArgumentException("Unknown deletion backend.");
    }
    /// <summary>Явная текущая возможность поставщика, независимая от просмотра источника и чтения метаданных.</summary>
    public bool CanDeleteImages => Volatile.Read(ref shutdown) is null && boundary.CanDeleteImages;
    /// <summary>Происхождение, ожидаемое владельцем представления и каждым результатом.</summary>
    public DocumentSaveBackend Backend => boundary.Backend;

    /// <summary>Читает текущие сведения для подтверждения в той же очереди и с тем же сроком, не создавая операцию удаления.</summary>
    public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync(Guid.NewGuid(), async ct =>
        {
            if (!boundary.CanDeleteImages) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            CheckOrigin(origin); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
            var facts = await boundary.ReadDeletionFactsAsync(origin, documentId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); facts?.Validate();
            if (facts is not null && (facts.Origin != origin || facts.Properties.DocumentId != documentId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            return facts;
        }, token);

    /// <summary>Однократно отправляет точную подтверждённую цель; любой неопределённый результат сохраняет идентификатор этой операции.</summary>
    public async Task<DocumentImageDeletionResult> DeleteAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); CheckOrigin(request.Original.Origin);
        try
        {
            return await OwnedAsync(request.OperationId, async ct =>
            {
                if (!boundary.CanDeleteImages) return Rejected(request.OperationId, DocumentSaveIssue.CapabilityUnavailable);
                if (DocumentMergeRules.ReviewImageDeletion(request.Original, request.ImageId) != DocumentArchiveMutationIssue.None)
                    return Rejected(request.OperationId, DocumentSaveIssue.Denied);
                // Присоединяем сохранённое точное доказательство до резервирования записи; позднейшая работа редактора не может превратить завершённый дубликат в новое изменение.
                var prior = await boundary.RecoverImageDeletionAsync(request.Original.Origin, request.OperationId, ct).ConfigureAwait(false);
                if (prior is not null) return Validate(new(request.OperationId, Backend, DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, prior),
                    request.OperationId, request.Original.Origin, request.ImageId, request.Original);
                await using var reservation = editingOwners is null ? null : await editingOwners.ReserveImageDeletionAsync(request, ct).ConfigureAwait(false);
                var result = await boundary.DeleteImageOnceAsync(request, ct).ConfigureAwait(false);
                return Validate(result, request.OperationId, request.Original.Origin, request.ImageId, request.Original);
            }, token).ConfigureAwait(false);
        }
        catch (Exception error) { return Unknown(request.OperationId, Issue(error, token)); }
    }

    /// <summary>Выполняет только восстановление чтением по точному идентификатору; представление сохраняет зафиксированную цель для проверки.</summary>
    public async Task<DocumentImageDeletionResult> RecoverAsync(DocumentReadContext origin, Guid operationId,
        int documentId, int imageId, CancellationToken token)
    {
        CheckOrigin(origin); if (operationId == Guid.Empty || documentId <= 0 || imageId <= 0) throw new ArgumentException("Invalid deletion recovery identity.");
        try
        {
            return await OwnedAsync(operationId, async ct =>
            {
                if (boundary is IDocumentImageDeletionRecoveryOutcomeReader outcomes)
                {
                    var retained = await outcomes.ReadImageDeletionOutcomeAsync(origin, operationId, documentId, imageId, ct).ConfigureAwait(false);
                    if (retained is null) return Unknown(operationId, DocumentSaveIssue.ReconciliationRequired);
                    var validated = Validate(retained, operationId, origin, imageId, null);
                    return validated.Receipt is { } receipt && receipt.Before.Properties.DocumentId != documentId
                        ? Unknown(operationId, DocumentSaveIssue.InvalidReceipt) : validated;
                }
                var proof = await boundary.RecoverImageDeletionAsync(origin, operationId, ct).ConfigureAwait(false);
                if (proof is null) return Unknown(operationId, DocumentSaveIssue.ReconciliationRequired);
                var result = Validate(new(operationId, Backend, DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, proof),
                    operationId, origin, imageId, null);
                return proof.Before.Properties.DocumentId == documentId ? result : Unknown(operationId, DocumentSaveIssue.InvalidReceipt);
            }, token).ConfigureAwait(false);
        }
        catch (Exception error) { return Unknown(operationId, Issue(error, token)); }
    }

    /// <summary>Отклоняет смешанное происхождение до внешнего вызова; числовое равенство целей не расширяет область доступа.</summary>
    private void CheckOrigin(DocumentReadContext origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if ((Backend == DocumentSaveBackend.SimulatorArchive) != (origin is SimulatorDocumentContext))
            throw new ArgumentException("Mixed deletion provider origin.");
    }
    /// <summary>Проверяет все точные подтверждения результата и исходных данных; исторические квитанции не дают текущих полномочий интерфейсу.</summary>
    private DocumentImageDeletionResult Validate(DocumentImageDeletionResult result, Guid operationId,
        DocumentReadContext origin, int imageId, DocumentMergeFacts? before)
    {
        if (result is null || result.OperationId != operationId || result.Backend != Backend ||
            !Enum.IsDefined(result.Outcome) || !Enum.IsDefined(result.Issue) ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Issue == DocumentSaveIssue.None ||
            result.Outcome == DocumentImageDeletionOutcome.Completed && !result.IsComplete ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Receipt is not null)
            return Unknown(operationId, DocumentSaveIssue.InvalidReceipt);
        if (result.Receipt is { } proof)
        {
            proof.Validate();
            if (proof.OperationId != operationId || proof.Before.Origin != origin || proof.ImageId != imageId ||
                before is not null && !before.HasSameRevision(proof.Before)) return Unknown(operationId, DocumentSaveIssue.InvalidReceipt);
        }
        return result;
    }
    private DocumentImageDeletionResult Unknown(Guid id, DocumentSaveIssue issue) => new(id, Backend, DocumentImageDeletionOutcome.OutcomeUnknown, issue);
    private DocumentImageDeletionResult Rejected(Guid id, DocumentSaveIssue issue) => new(id, Backend, DocumentImageDeletionOutcome.Rejected, issue);
    private DocumentSaveIssue Issue(Exception error, CancellationToken token) => error switch
    {
        DocumentSaveOperationException known => known.Issue,
        OperationCanceledException => token.IsCancellationRequested || lifetime.IsCancellationRequested ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.TimedOut,
        ObjectDisposedException => DocumentSaveIssue.CapabilityUnavailable,
        TimeoutException => DocumentSaveIssue.TimedOut,
        ArgumentException or InvalidDataException => DocumentSaveIssue.InvalidReceipt,
        _ => DocumentSaveIssue.DependencyFailed
    };
    /// <summary>Регистрирует наблюдение вызывающей стороны до ожидания; завершение отменяет и дожидается каждой принятой задачи очереди.</summary>
    private async Task<T> OwnedAsync<T>(Guid operationId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (lifetimeSync)
        {
            ObjectDisposedException.ThrowIf(shutdown is not null, this);
            observations.Add(completion.Task);
        }
        try { return await OwnedCoreAsync(operationId, action, token).ConfigureAwait(false); }
        finally
        {
            lock (lifetimeSync) observations.Remove(completion.Task);
            completion.TrySetResult();
        }
    }
    /// <summary>Управляет ограниченным допуском и наблюдением ошибок; журнал не раскрывает закрытые метаданные и не скрывает ошибку операции.</summary>
    private async Task<T> OwnedCoreAsync<T>(Guid operationId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token, lifetime.Token);
        try
        {
            try { logger.LogInformation("Image deletion observation {OperationId} started", operationId); } catch { }
            await gate.WaitAsync(request.Token).ConfigureAwait(false); entered = true;
            var result = await action(request.Token).ConfigureAwait(false);
            outcome = result is DocumentImageDeletionResult deletion ? deletion.Outcome.ToString() : "ReadCompleted"; return result;
        }
        catch (Exception error)
        { try { logger.LogWarning("Image deletion observation {OperationId} failed with {ExceptionType}", operationId, error.GetType().Name); } catch { } throw; }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { logger.LogInformation("Image deletion observation {OperationId} ended: {Outcome}; {ElapsedMs} ms", operationId, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }

    /// <summary>Однократно сообщает о завершении, отменяет допуск и работу поставщика, дожидается их до освобождения синхронизации.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion; Task[] pending;
        lock (lifetimeSync)
        {
            if (shutdown is not null) return new(shutdown);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
            pending = observations.ToArray();
        }
        _ = DrainObservedAsync(completion, pending); return new(shutdown);
    }
    /// <summary>Наблюдает обработчики отмены и завершение очереди; каждая вызывающая сторона отдельно сохраняет свой фактический результат или ошибку.</summary>
    private async Task DrainObservedAsync(TaskCompletionSource completion, Task[] pending)
    {
        Exception? failure = null;
        try { lifetime.Cancel(); } catch (Exception error) { failure = error; }
        try
        {
            await Task.WhenAll(pending).ConfigureAwait(false); gate.Dispose(); lifetime.Dispose();
            if (failure is null) completion.TrySetResult(); else completion.TrySetException(failure);
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
