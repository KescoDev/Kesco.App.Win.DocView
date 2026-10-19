using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Интерфейс чтения похожих документов; null означает потерю исходных полномочий редактора, а не успешный пустой результат.</summary>
public interface ISimilarDocumentReader
{
    /// <summary>Читает только видимых кандидатов, исключая редактируемый документ и сохраняя исходное сопоставление типа, даты и лица.</summary>
    Task<SimilarDocumentPage?> ReadAsync(SimilarDocumentQuery query, PageRequest page, CancellationToken token);
}

/// <summary>Поиск для предупреждения о дубликатах по зафиксированным свойствам; объединение и выбор существующего документа остаются явной передачей в сохранение.</summary>
/// <remarks>Caller owns the read task and invalidates it on any draft change. One finite deadline, no UI context,
/// writes, found-set mutation or retry. Typed/derived/signature-protected people are combined; native input capacity
/// fails explicitly rather than truncating the original procedure's CSV. Raw input remains in the detached draft.
/// This warning does not guarantee uniqueness against concurrent edits to other documents.</remarks>
public sealed class SimilarDocumentService(ISimilarDocumentReader reader, ILogger<SimilarDocumentService> logger)
{
    /// <summary>Строит ограниченный поиск по допустимому неизменному вводу, сохраняя исходные номер и дату, а не отображаемые подписи.</summary>
    public async Task<SimilarDocumentPage?> ReadAsync(DocumentPropertyReview review, SimilarDocumentMode mode, PageRequest page, CancellationToken token)
    {
        if (!review.Validation.IsValid || !Enum.IsDefined(mode) || page.Size > 100) throw new ArgumentException("Invalid similarity review/page.");
        var people = review.Original.Persons.Where(x => x.Position != 0 || x.SignatureProtected).Select(x => x.PersonId)
            .Union(review.Draft.EditablePersonIds).Order().ToImmutableArray();
        if (people.Length is < 1 or > 1024 || people.Any(x => x <= 0)) throw new ArgumentException("Invalid similarity person selection.");
        var values = review.Validation.Candidate;
        var query = new SimilarDocumentQuery(review.Context, review.Original.DocumentId, values.TypeId, values.Number, values.Date, people, mode);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var id = Guid.NewGuid().ToString("N"); var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = id,
            ["Operation"] = "Properties.Similar",
            ["DocumentId"] = query.CurrentDocumentId,
            ["TypeId"] = query.TypeId,
            ["Offset"] = page.Offset,
            ["Provider"] = reader.GetType().Name
        });
        logger.LogInformation("Similarity read started");
        try
        {
            var result = await reader.ReadAsync(query, page, linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            if (result is not null && (result.Items.IsDefault || result.Items.Length > page.Size ||
                result.Items.Any(x => x.DocumentId <= 0 || x.DocumentId == query.CurrentDocumentId || x.TypeId <= 0 ||
                    x.Name is null || x.Name.Length > 100 || x.TypeName is null || x.TypeName.Length > 100 ||
                    x.Number is null || x.Number.Length > 50 || x.Description is null || x.Description.Length > 500) ||
                result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Length)) throw new InvalidDataException("Invalid similarity page.");
            outcome = result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentPropertyException(id, false); }
        catch (SimilarDocumentCapacityException) { outcome = "CapacityExceeded"; logger.LogWarning("Similarity criteria or result exceed capacity"); throw; }
        catch (Exception error) { logger.LogError(error, "Similarity read failed: {ExceptionType}", error.GetType().Name); throw new DocumentPropertyException(id, false); }
        finally { logger.LogInformation("Similarity read ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}

/// <summary>Явный отказ реального поиска похожих документов из-за превышения ёмкости; не успешный пустой или неполный результат и не скрытое число строк.</summary>
public sealed class SimilarDocumentCapacityException : Exception
{
    /// <summary>Безопасное сообщение предлагает владельцу уточнить условия, сохраняя отделённый черновик.</summary>
    public SimilarDocumentCapacityException() : base("Слишком много выбранных лиц или найденных документов для поиска похожих. Уточните условия.") { }
}
