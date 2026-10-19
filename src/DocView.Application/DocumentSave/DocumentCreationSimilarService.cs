using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Исходный интерфейс чтения Similar при создании; поставщик может возвращать только ограниченные видимые строки.</summary>
public interface IDocumentCreationSimilarReader
{
    /// <summary>Null означает недоступность текущего исполнителя или типа; превышение ёмкости и ошибка не превращаются в успешное отсутствие совпадений.</summary>
    Task<ImmutableArray<SimilarDocument>?> ReadAsync(DocumentCreationSimilarQuery query, CancellationToken token);
}

/// <summary>Ограниченные неизменные видимые метаданные точного кандидата и режима создания; не разрешение записи в цель.</summary>
public sealed record DocumentCreationSimilarSnapshot(Guid OperationId, DocumentPropertyDraft Candidate,
    SimilarDocumentMode Mode, ImmutableArray<SimilarDocument> Items);

/// <summary>Исходный поиск Similar нового документа до выбора новой или существующей цели в модели представления сохранения.</summary>
/// <remarks>One active lookup plus16 waiting,30s including queue, caller-owned task. No UI context/background
/// retry, Found/Work/file mutation or result selection. Caller discards a changed-input/mode result and rechecks
/// any chosen existing target independently. Rows contain private metadata and never enter diagnostics.</remarks>
public sealed class DocumentCreationSimilarService(IDocumentCreationSimilarReader reader, ILogger<DocumentCreationSimilarService> logger)
{
    // Bounds original procedure scans; no callback or provider access occurs under a synchronous lock.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Читает структурно допустимого кандидата проверки, не требуя и не выдумывая сохранённый идентификатор.</summary>
    public async Task<DocumentCreationSimilarSnapshot?> ReadAsync(DocumentCreationReview review, SimilarDocumentMode mode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(review); ArgumentNullException.ThrowIfNull(review.Validation);
        if (review.OperationId == Guid.Empty || !review.Validation.IsValid) throw new ArgumentException("Valid creation review required.");
        var candidate = review.Validation.Candidate;
        var query = new DocumentCreationSimilarQuery(review.ActorId, candidate.Values.TypeId, candidate.Values.Number,
            candidate.Values.Date, candidate.EditablePersonIds, mode); query.Validate();
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            var result = await reader.ReadAsync(query, linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            if (result is null) { outcome = "Unavailable"; return null; }
            var rows = result.Value;
            if (rows.IsDefault || rows.Length > 4096 || rows.Any(x => x is null || x.DocumentId <= 0 || x.TypeId <= 0 ||
                x.Name is null || x.Name.Length > 100 || x.TypeName is null || x.TypeName.Length > 100 ||
                x.Number is null || x.Number.Length > 50 || x.Description is null || x.Description.Length > 500) ||
                rows.Select(x => x.DocumentId).Distinct().Count() != rows.Length)
                throw new InvalidDataException("Invalid creation similarity result.");
            outcome = "Completed"; return new(review.OperationId, candidate, mode, rows.OrderBy(x => x.DocumentId).ToImmutableArray());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { DocumentSaveDiagnosticEvents.SimilarFailure(logger, review.OperationId, error.GetType().Name); } catch { }
            DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, review.OperationId, "Similar", error);
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { DocumentSaveDiagnosticEvents.SimilarRead(logger, review.OperationId, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
