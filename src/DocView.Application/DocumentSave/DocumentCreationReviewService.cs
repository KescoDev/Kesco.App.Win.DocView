using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Читает текущие сведения только для создания; реализации сохраняют исходные запросы поставщика и их смысл.</summary>
/// <remarks>Null means unavailable current actor/type scope. No fictitious DocumentId=0 snapshot, Similar lookup,
/// SQL mutation or file effect. Provider owns connections/deadlines; Application owns admission and confirmation.
/// AnySelectedPersonVisible is the legacy any-match result, not proof that every selected person is authorized.</remarks>
public interface IDocumentCreationFactsReader
{
    /// <summary>Читает точные текущие сведения типа, лиц и страны для зафиксированных исполнителя и ввода, не меняя их.</summary>
    Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token);
}

/// <summary>Неизменные ввод, текущие сведения и нормализованные решения модели представления проверки нового документа.</summary>
/// <remarks>Property/person values are private draft data and never enter diagnostics or recovery journal.</remarks>
public sealed record DocumentCreationReview(Guid OperationId, int ActorId, DocumentPropertyDraft Input,
    DocumentCreationFacts Facts, DocumentCreationValidation Validation);

/// <summary>Текущий результат предварительной проверки; даже одобренные реквизиты не дают разрешения на SQL, отправку файла и атомарную серверную замену.</summary>
public sealed record DocumentCreationRecheck(DocumentSaveIssue Issue, DocumentCreationReview? Review)
{
    /// <summary>У нормализованного кандидата возвращённой проверки приняты все точные текущие обязательные решения.</summary>
    public bool IsApproved => Issue == DocumentSaveIssue.None && Review is { Validation.IsValid: true };
}

/// <summary>Асинхронная проверка и перепроверка создания, отдельная от редактирования свойств существующего документа.</summary>
/// <remarks>One active reader and sixteen waiting callers, finite30s including queue, no Dispatcher capture,
/// no background task or retry. Caller owns returned tasks. Cancellation/changed facts retain the candidate;
/// no SQL/file mutation occurs. Save admission must still check source/target/capability immediately before dispatch.</remarks>
public sealed class DocumentCreationReviewService
{
    private readonly IDocumentCreationFactsReader reader;
    private readonly ILogger<DocumentCreationReviewService> logger;
    private readonly TimeProvider clock;
    // Bounds current fact reads; snapshots/confirmations are immutable and need no lock after publication.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Объединяет чтение текущих сведений и общий безопасный журнал; создание объекта не выполняет поиск и ввод-вывод.</summary>
    public DocumentCreationReviewService(IDocumentCreationFactsReader reader, ILogger<DocumentCreationReviewService> logger,
        TimeProvider? clock = null)
    {
        this.reader = reader ?? throw new ArgumentNullException(nameof(reader));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>Возвращает одну точную проверку создания без выдуманного сохранённого идентификатора и изменения пользовательского ввода.</summary>
    public Task<DocumentCreationReview?> ReviewAsync(Guid operationId, int actorId, DocumentPropertyDraft input, CancellationToken token)
    {
        ValidateInput(operationId, actorId, input);
        return RunAsync(operationId, async ct =>
        {
            var facts = await reader.ReadAsync(actorId, input, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
            return facts is null ? null : Review(operationId, actorId, input, facts);
        }, token);
    }

    /// <summary>Заново вычисляет решения и сравнивает текущие сведения до одобрения точного нормализованного кандидата.</summary>
    /// <remarks>MissingNumber cannot be approved by a checkbox unrelated to the immutable draft: set NoNumber
    /// or correct it and review again. Similar/current source/fax/native capability remain separate admission steps.</remarks>
    public Task<DocumentCreationRecheck> RecheckAsync(DocumentCreationReview approved,
        ImmutableArray<DocumentPropertyIssue> accepted, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(approved); ValidateInput(approved.OperationId, approved.ActorId, approved.Input);
        ArgumentNullException.ThrowIfNull(approved.Facts); ArgumentNullException.ThrowIfNull(approved.Validation);
        if (accepted.IsDefault || accepted.Any(x => !Enum.IsDefined(x)) || accepted.Distinct().Count() != accepted.Length)
            throw new ArgumentException("Explicit distinct creation decisions are required.");
        return RunAsync(approved.OperationId, async ct =>
        {
            var recomputed = Review(approved.OperationId, approved.ActorId, approved.Input, approved.Facts);
            if (!Equivalent(recomputed.Validation, approved.Validation) || !Accepted(recomputed.Validation, accepted))
                return new DocumentCreationRecheck(DocumentSaveIssue.ReviewRequired, recomputed);
            var facts = await reader.ReadAsync(approved.ActorId, approved.Input, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
            if (facts is null) return new(DocumentSaveIssue.Denied, null);
            var current = Review(approved.OperationId, approved.ActorId, approved.Input, facts);
            return facts != approved.Facts || !Equivalent(current.Validation, recomputed.Validation) || !Accepted(current.Validation, accepted)
                ? new(DocumentSaveIssue.ReviewRequired, current) : new(DocumentSaveIssue.None, current);
        }, token);
    }

    /// <summary>Явно задаёт местный рабочий день; это клиентская проверка, а не преобразование сохраняемой отметки времени.</summary>
    private DocumentCreationReview Review(Guid operationId, int actorId, DocumentPropertyDraft input, DocumentCreationFacts facts) =>
        new(operationId, actorId, input, facts, DocumentCreationRules.Review(input, facts, DateOnly.FromDateTime(clock.GetLocalNow().DateTime)));

    /// <summary>Сравнивает полные решения по значению, а не идентичности хранилища ImmutableArray.</summary>
    private static bool Equivalent(DocumentCreationValidation first, DocumentCreationValidation second) =>
        first.Candidate.Values == second.Candidate.Values && first.Candidate.UseCustomName == second.Candidate.UseCustomName &&
        first.Candidate.NoNumber == second.Candidate.NoNumber && first.Candidate.EditablePersonIds.SequenceEqual(second.Candidate.EditablePersonIds) &&
        first.Errors.SequenceEqual(second.Errors) && first.Confirmations.SequenceEqual(second.Confirmations);

    /// <summary>Требует явных решений именно этой проверки; устаревшие и посторонние одобрения не подходят.</summary>
    private static bool Accepted(DocumentCreationValidation validation, ImmutableArray<DocumentPropertyIssue> accepted) =>
        validation.IsValid && !validation.Confirmations.Contains(DocumentPropertyIssue.MissingNumber) &&
        validation.Confirmations.All(accepted.Contains) && accepted.All(validation.Confirmations.Contains);

    /// <summary>Проверяет ограниченные идентификаторы и закрытый ввод до очереди; неверная структура не достигает поставщика.</summary>
    private static void ValidateInput(Guid operationId, int actorId, DocumentPropertyDraft input)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values);
        if (operationId == Guid.Empty || actorId <= 0 || input.Values.Name is null || input.Values.Number is null ||
            input.Values.Description is null || input.Values.Name.Length > 4096 || input.Values.Number.Length > 4096 ||
            input.Values.Description.Length > 4096 || input.EditablePersonIds.IsDefault || input.EditablePersonIds.Length > 1024 ||
            input.EditablePersonIds.Any(x => x <= 0) || input.EditablePersonIds.Distinct().Count() != input.EditablePersonIds.Length)
            throw new ArgumentException("Invalid captured creation review input.");
    }

    /// <summary>Управляет ограниченным сроком очереди и чтения и безопасной телеметрией; ошибка журнала не заменяет результат и исходную отмену.</summary>
    private async Task<T> RunAsync<T>(Guid operationId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            T result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            outcome = result is DocumentCreationRecheck recheck ? recheck.Issue.ToString() : result is null ? "Unavailable" : "Reviewed";
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { DocumentSaveDiagnosticEvents.CreationFailure(logger, operationId, error.GetType().Name); } catch { }
            DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, operationId, "CreationReview", error);
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { DocumentSaveDiagnosticEvents.CreationReviewed(logger, operationId, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
