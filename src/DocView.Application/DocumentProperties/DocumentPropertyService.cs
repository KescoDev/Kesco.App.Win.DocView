using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Граница поставщика для чтения точного источника, текущих проверочных сведений и исходной раздельной записи свойств и лиц.</summary>
/// <remarks>No connection/transaction escapes the provider. Full-revision/rights preflights do not promise atomic
/// authorization across original server operations. Partial effects and transport uncertainty require reconciliation;
/// neither cancellation nor a later failed step authorizes automatic retry or rollback claims.</remarks>
public interface IDocumentPropertyStore
{
    /// <summary>Возвращает текущее неизменное исходное состояние свойств либо null при потере разрешения точного источника.</summary>
    Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Определяет текущие сведения типа и страны для зафиксированного черновика без записи и изменения набора найденного.</summary>
    Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token);
    /// <summary>Повторно проверяет полное исходное состояние и выполняет исходные независимые команды метаданных и лиц с фактическими квитанциями.</summary>
    /// <returns>Committed canonical snapshot, a conflict/denied outcome, or unchanged snapshot for a no-op.</returns>
    Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token);
}

/// <summary>Результат целого действия свойств; конфликт и отказ отделены от частичных и неподтверждённых последствий.</summary>
public enum DocumentPropertyWriteOutcome
{
    /// <summary>Изменение зафиксировано; результат включает фактический нормализованный снимок.</summary>
    Saved,
    /// <summary>Значения метаданных и лиц не изменились.</summary>
    Unchanged,
    /// <summary>Исходные свойства, лица или возможности изменились; черновик сохраняется.</summary>
    Conflict,
    /// <summary>Зафиксированный источник или разрешение редактирования больше недоступны.</summary>
    Denied,
    /// <summary>Сведения или решения подтверждения изменились; пользователь должен заново проверить возвращённый зафиксированный черновик.</summary>
    ReviewRequired
}

/// <summary>Черновик и сведения подтверждены вместе; правки интерфейса должны создавать новую проверку, а не менять эту.</summary>
public sealed record DocumentPropertyReview(DocumentReadContext Context, DocumentPropertySnapshot Original,
    DocumentPropertyDraft Draft, DocumentPropertyFacts Facts, DocumentPropertyValidation Validation);

/// <summary>Подтверждённый результат записи; необязательная новая проверка позволяет представлению сохранить ввод при уточнении изменившихся сведений.</summary>
public sealed record DocumentPropertyWrite(DocumentPropertyWriteOutcome Outcome, DocumentPropertySnapshot? Snapshot = null,
    DocumentPropertyReview? Review = null);

/// <summary>Независимо проверенные исходные группы записи; последующая ошибка не откатывает их.</summary>
[Flags]
public enum DocumentPropertyConfirmedSteps
{
    /// <summary>Ни одна исходная группа записи не имеет подтверждённой достоверной квитанции.</summary>
    None = 0,
    /// <summary>Исходное обновление шести полей метаданных и независимое получение квитанции завершены.</summary>
    Metadata = 1,
    /// <summary>Исходная упорядоченная команда редактируемых лиц и независимое получение квитанции завершены.</summary>
    Persons = 2
}

/// <summary>Безопасная ошибка операций свойств; перед повтором владелец обязан сверить неопределённый результат записи.</summary>
public sealed class DocumentPropertyException(string reference, bool mayHaveCommitted,
    DocumentPropertyConfirmedSteps confirmedSteps = DocumentPropertyConfirmedSteps.None) : Exception(
    mayHaveCommitted ? "Результат сохранения не подтверждён. Обновите реквизиты перед повторной записью." : "Не удалось выполнить операцию с реквизитами документа.")
{
    /// <summary>Ссылка связи со структурированной диагностикой без текста документа и подробностей поставщика.</summary>
    public string DiagnosticReference { get; } = reference;
    /// <summary>Признак возможной уже состоявшейся фиксации записи; отмена также требует сверки записи.</summary>
    public bool MayHaveCommitted { get; } = mayHaveCommitted;
    /// <summary>Ранее проверенные последствия без значений свойств и лиц, SQL и подробностей исключения поставщика.</summary>
    public DocumentPropertyConfirmedSteps ConfirmedSteps { get; } = confirmedSteps;
}

/// <summary>Согласует чтение, проверку и сохранение свойств независимо от интерфейса и реализации БД.</summary>
/// <remarks>The property ViewModel owns/awaits calls and serializes its commands. Service never captures a UI context.
/// Reads have finite deadlines, writes never retry and approval binds to one immutable review. Provider preflights
/// preserve original separate server boundaries; final trigger authority does not imply client atomic CAS.
/// Confirmation cancellation happens before SaveAsync and therefore cannot mutate data.
/// SQL provider and complete stage wiring/coverage are separately tracked in the B11 assignment.</remarks>
public sealed class DocumentPropertyService(IDocumentPropertyStore store, ILogger<DocumentPropertyService> logger,
    TimeProvider? clock = null, TimeSpan? timeout = null)
{
    /// <summary>Загружает исходное состояние редактора точного источника; не создаёт черновик и не предоставляет прав.</summary>
    public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) =>
        RunAsync("Properties.Read", documentId, false, async ct => Validate(await store.ReadAsync(context, documentId, ct).ConfigureAwait(false), documentId), token);

    /// <summary>Оценивает текущие сведения неизменного черновика и формирует явные решения блокировки или подтверждения.</summary>
    public Task<DocumentPropertyReview?> ReviewAsync(DocumentReadContext context, DocumentPropertySnapshot original,
        DocumentPropertyDraft draft, CancellationToken token) => RunAsync("Properties.Review", original.DocumentId, false, async ct =>
        {
            Validate(original, original.DocumentId);
            var facts = await store.ReadFactsAsync(context, original.DocumentId, draft, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return facts is null ? null : Review(context, original, draft, facts);
        }, token);

    /// <summary>Повторно проверяет зафиксированный результат проверки, затем после явных подтверждений отправляет исходные независимые записи.</summary>
    /// <remarks>Returns Conflict/Denied/ReviewRequired without writing. A changed input is a new review, never an
    /// added confirmation on this one. MissingNumber requires explicit NoNumber input and a renewed review.</remarks>
    public Task<DocumentPropertyWrite> SaveAsync(DocumentPropertyReview approved,
        ImmutableArray<DocumentPropertyIssue> acceptedConfirmations, CancellationToken token) =>
        RunAsync("Properties.Save", approved.Original.DocumentId, true, async ct =>
        {
            if (acceptedConfirmations.IsDefault) throw new ArgumentException("Explicit confirmation decisions are required.", nameof(acceptedConfirmations));
            var checkedReview = Review(approved.Context, approved.Original, approved.Draft, approved.Facts);
            if (!checkedReview.Validation.IsValid || checkedReview.Validation.Confirmations.Contains(DocumentPropertyIssue.MissingNumber) ||
                !checkedReview.Validation.Confirmations.All(acceptedConfirmations.Contains))
                return new(DocumentPropertyWriteOutcome.ReviewRequired, Review: checkedReview);
            var current = Validate(await store.ReadAsync(approved.Context, approved.Original.DocumentId, ct).ConfigureAwait(false), approved.Original.DocumentId);
            if (current is null) return new(DocumentPropertyWriteOutcome.Denied);
            if (!approved.Original.HasSameRevision(current)) return new(DocumentPropertyWriteOutcome.Conflict, current);
            var facts = await store.ReadFactsAsync(approved.Context, current.DocumentId, approved.Draft, ct).ConfigureAwait(false);
            if (facts is null) return new(DocumentPropertyWriteOutcome.Denied);
            var latest = Review(approved.Context, current, approved.Draft, facts);
            if (facts != approved.Facts || !latest.Validation.IsValid ||
                !latest.Validation.Confirmations.All(acceptedConfirmations.Contains)) return new(DocumentPropertyWriteOutcome.ReviewRequired, Review: latest);
            ct.ThrowIfCancellationRequested();
            var receipt = await store.SaveAsync(approved.Context, latest, ct).ConfigureAwait(false);
            if (receipt.Outcome is DocumentPropertyWriteOutcome.Saved or DocumentPropertyWriteOutcome.Unchanged)
            {
                if (Validate(receipt.Snapshot, current.DocumentId) is null) throw new InvalidDataException("Property receipt has no snapshot.");
            }
            if (receipt.Outcome == DocumentPropertyWriteOutcome.ReviewRequired)
            {
                var baseline = Validate(receipt.Snapshot, current.DocumentId) ?? current;
                var updatedFacts = await store.ReadFactsAsync(approved.Context, current.DocumentId, approved.Draft, ct).ConfigureAwait(false);
                return updatedFacts is null ? new(DocumentPropertyWriteOutcome.Denied) :
                    receipt with { Review = Review(approved.Context, baseline, approved.Draft, updatedFacts) };
            }
            return receipt;
        }, token);

    /// <summary>Фиксирует один местный рабочий день для чистой проверки без диспетчера представления.</summary>
    private DocumentPropertyReview Review(DocumentReadContext context, DocumentPropertySnapshot original,
        DocumentPropertyDraft draft, DocumentPropertyFacts facts) => new(context, original, draft, facts,
        DocumentPropertyRules.Review(original, draft, facts, DateOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime)));

    /// <summary>Отклоняет неверные и междокументные снимки до их использования как исходного состояния проверки одновременных правок.</summary>
    internal static DocumentPropertySnapshot? Validate(DocumentPropertySnapshot? snapshot, int documentId)
    {
        if (snapshot is not null && (snapshot.DocumentId != documentId || snapshot.ActorId <= 0 || snapshot.Values is null || snapshot.Values.TypeId <= 0 ||
            snapshot.Values.Name is null || snapshot.Values.Number is null || snapshot.Values.Description is null ||
            snapshot.Values.Name.Length > 100 || snapshot.Values.Number.Length > 50 || snapshot.Values.Description.Length > 500 ||
            snapshot.Values.Date != (snapshot.PersistedDate is { } date ? DateOnly.FromDateTime(date) : null) ||
            snapshot.Persons.IsDefault || snapshot.Persons.Length > 1024 || snapshot.Persons.Any(x => x.Id <= 0 || x.PersonId <= 0) ||
            snapshot.Signatures.IsDefault || snapshot.Signatures.Length > 4096 || snapshot.Signatures.Any(x => x.Id <= 0 || x.ActorId <= 0 || x.EmployeeForId <= 0) ||
            (snapshot.AllowedFields & ~DocumentPropertyFields.All) != 0)) throw new InvalidDataException("Invalid property snapshot.");
        return snapshot;
    }

    /// <summary>Управляет одним конечным сроком и записывает только идентификаторы, время и результат; возможную зафиксированную запись не повторяет.</summary>
    private async Task<T> RunAsync<T>(string operation, int documentId, bool write, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        string reference = Guid.NewGuid().ToString("N"), outcome = "Failed"; var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = reference, ["Operation"] = operation, ["DocumentId"] = documentId, ["Provider"] = store.GetType().Name });
        logger.LogInformation("Property operation started");
        try
        {
            linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false);
            if (!write) linked.Token.ThrowIfCancellationRequested();
            outcome = result is DocumentPropertyWrite receipt ? receipt.Outcome.ToString() : result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = write ? "CancelledReconcile" : "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = write ? "TimedOutReconcile" : "TimedOut"; throw new DocumentPropertyException(reference, write); }
        catch (DocumentPropertyException error)
        {
            outcome = error.MayHaveCommitted ? "Uncertain" : "FailedBeforeCommit";
            logger.LogWarning("Property dependency failed; reconcile {Reconcile}; diagnostic {DiagnosticReference}", error.MayHaveCommitted, error.DiagnosticReference);
            throw;
        }
        catch (Exception error)
        {
            logger.LogError(error, "Property operation failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentPropertyException(reference, write);
        }
        finally { logger.LogInformation("Property operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
