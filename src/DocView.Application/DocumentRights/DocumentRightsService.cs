using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Один сотрудник с действующими сохранёнными правами документа и исходным признаком принадлежности рабочему списку.</summary>
public sealed record DocumentRightEmployee(int EmployeeId, string Caption, bool InWork);

/// <summary>Одна видимая область исходного DocUserListDialog только для чтения; не разрешает выдачу прав.</summary>
public sealed record DocumentRightsPage(IReadOnlyList<DocumentRightEmployee> Items, bool HasMore);

/// <summary>Поставщик списка прав только для чтения с проверкой источника, отдельный от каталогов получателей сообщений и разрешений штампов.</summary>
public interface IDocumentRightsReader
{
    /// <summary>Возвращает null после отзыва доступа к точному источнику документа; ограничивает строки до создания имён сотрудников.</summary>
    Task<DocumentRightsPage?> ReadAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token);
}

/// <summary>Операция списка прав с сохранением состава sp_ПраваНаДокумент и исключений сотрудников.</summary>
/// <remarks>Called only by an explicitly opened property rights list. No grants or recent/settings writes.
/// Ten-second cooperative deadline, caller-owned task, no UI context or retries. Logs IDs/outcomes/timing,
/// never personal names. The stored-rights list does not infer that every displayed employee may modify a signed form.</remarks>
public sealed class DocumentRightsService(IDocumentRightsReader reader, ILogger<DocumentRightsService> logger)
{
    /// <summary>Загружает одну разрешённую видимую область с уникальными положительными идентификаторами сотрудников и ограниченными отображаемыми именами.</summary>
    public async Task<DocumentRightsPage?> ReadAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        if (page.Size > 100) throw new ArgumentOutOfRangeException(nameof(page));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Document.Rights",
            ["DocumentId"] = documentId,
            ["Provider"] = reader.GetType().Name
        });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogDebug("Document rights viewport started");
        try
        {
            var pageResult = await reader.ReadAsync(context, documentId, page, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (pageResult is not null && (pageResult.Items.Count > page.Size || pageResult.HasMore && pageResult.Items.Count == 0 ||
                pageResult.Items.Any(x => x.EmployeeId <= 0 || x.EmployeeId == 143 || x.Caption is null || x.Caption.Length > 512) ||
                pageResult.Items.Select(x => x.EmployeeId).Distinct().Count() != pageResult.Items.Count))
                throw new InvalidDataException("Invalid document rights page.");
            outcome = pageResult is null ? "Unavailable" : "Completed"; return pageResult;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Время загрузки списка прав истекло."); }
        catch (Exception error)
        {
            logger.LogWarning("Document rights read failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось загрузить список прав на документ.");
        }
        finally { logger.LogInformation("Document rights viewport ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
