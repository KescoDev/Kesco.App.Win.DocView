using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Интерфейс чтения параметров создания одного исходного типа без фиктивного идентификатора документа.</summary>
public interface IDocumentCreationTypeReader
{
    /// <summary>Возвращает текущие исходные значения типа по умолчанию для зафиксированного единственного исполнителя; null означает недоступность области или типа.</summary>
    Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token);
}

/// <summary>Отложенный поиск текущего типа для модели диалога сохранения перед проверкой реквизитов создания.</summary>
/// <remarks>One active read plus sixteen waiting, finite30s including queue, no Dispatcher/retry/background task.
/// Caller owns the task and discards late results for a changed type. No settings/document mutation or native
/// capability is implied. Default application is an explicit Domain operation, never an in-place edit.</remarks>
public sealed class DocumentCreationTypeService(IDocumentCreationTypeReader reader, ILogger<DocumentCreationTypeService> logger)
{
    // Bounds current directory reads for this application session, without locking immutable returned facts.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Читает один зафиксированный тип и проверяет идентификатор; отсутствующие сведения не заменяет значениями по умолчанию.</summary>
    public async Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId);
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        Guid operationId = Guid.NewGuid(); bool entered = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            var result = await reader.ReadAsync(actorId, typeId, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (result is not null && result.TypeId != typeId) throw new InvalidDataException("Creation type identity changed.");
            outcome = result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { DocumentSaveDiagnosticEvents.TypeOptionsFailure(logger, operationId, error.GetType().Name); } catch { }
            DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, operationId, "CreationType", error);
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { DocumentSaveDiagnosticEvents.TypeOptionsRead(logger, operationId, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
