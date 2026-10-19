using DocView.Domain;

namespace DocView.Application;

/// <summary>Зафиксированный обратный вызов UDC после фактической проверки файла, независимый от пути интерфейса и активного документа.</summary>
public sealed record UdcReturnRequest(Guid IntentId, int ActorId, Guid FileVersion, string FileName,
    int DocumentId, int TypeId, int Pages)
{
    /// <summary>Исключает закрытые имена файлов обратного вызова из случайной диагностики.</summary>
    public override string ToString() => nameof(UdcReturnRequest);
}

/// <summary>Интеграционный владелец проверки обратного вызова, сопоставления цели и типа и фактической регистрации локального источника сохранения.</summary>
public interface IUdcSaveRequestFactory
{
    /// <summary>Проверяет фактические TIFF, страницы, версию, профиль и текущую цель, затем строит реальный запрос сохранения.</summary>
    /// <remarks>Must preserve legacy doc/type mapping rather than invent it. OperationId equals callback IntentId;
    /// original output remains owned through B13 save/recovery. Throws a typed refusal if metadata/profile or
    /// the established TypeId mapping is unavailable. It cannot delete/move the original before successful save.</remarks>
    ValueTask<DocumentSaveRequest> CreateAsync(UdcReturnRequest callback, CancellationToken token);
}

/// <summary>Обрабатывает обратный вызов UDC и Return с защитой идентификаторов от дубликатов и фактическими квитанциями сохранения.</summary>
/// <remarks>No direct DocImageInsert or second save implementation. B supplies the native callback inspector
/// and factory. A filename alone never proves a valid/complete TIFF or an available archive document.
/// The view uses returned real identities to refresh/open Return; uncertain save does not open a guessed ID.</remarks>
public sealed class UdcReturnWorkflow(IUdcSaveRequestFactory factory, DocumentSaveCoordinator save) : IAsyncDisposable
{
    private readonly object sync = new(); // Protects bounded callback admission and shared in-process completion.
    private readonly Dictionary<Guid, (UdcReturnRequest Capture, Task<DocumentSaveResult> Task)> known = [];
    private readonly CancellationTokenSource lifetime = new();
    private bool closing;

    /// <summary>Принимает один точный обратный вызов; дубликаты разделяют завершение, повторное использование изменённого идентификатора и неверные имена отклоняются.</summary>
    public Task<DocumentSaveResult> ReturnAsync(UdcReturnRequest callback, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var parsed = UdcFileIdentity.Parse(callback.FileName);
        if (callback.IntentId == Guid.Empty || callback.ActorId <= 0 || callback.FileVersion == Guid.Empty ||
            callback.Pages is <= 0 or > DocumentEditingState.MaximumPages || parsed is null ||
            parsed.DocumentId != callback.DocumentId || parsed.TypeId != callback.TypeId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        TaskCompletionSource<DocumentSaveResult> completion;
        lock (sync)
        {
            if (closing) throw new DocumentSaveOperationException(DocumentSaveIssue.Cancelled);
            if (known.TryGetValue(callback.IntentId, out var existing))
                return existing.Capture == callback ? existing.Task : throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (known.Values.Any(x => x.Capture.FileVersion == callback.FileVersion)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (known.Count >= 128) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            known.Add(callback.IntentId, (callback, completion.Task));
        }
        _ = ExecuteAsync(); return completion.Task;
        async Task ExecuteAsync()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                var request = await factory.CreateAsync(callback, deadline.Token).ConfigureAwait(false); request.Validate();
                if (request.OperationId != callback.IntentId || request.ActorId != callback.ActorId || request.Intent.DocumentId != callback.DocumentId ||
                    request.Selection.Format != EditingOutputFormat.Tiff || request.Fax is not null)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                completion.TrySetResult(await save.SubmitAsync(request, deadline.Token).ConfigureAwait(false));
            }
            catch (OperationCanceledException) { completion.TrySetCanceled(deadline.Token); }
            catch (DocumentSaveOperationException error) { completion.TrySetException(error); }
            catch { completion.TrySetException(new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed)); }
        }
    }

    /// <summary>Закрывает допуск и дожидается всех принятых обратных вызовов, не освобождая общий координатор сохранения приложения.</summary>
    public async ValueTask DisposeAsync()
    {
        Task[] tasks;
        lock (sync) { closing = true; tasks = [.. known.Values.Select(x => (Task)x.Task)]; }
        await lifetime.CancelAsync().ConfigureAwait(false);
        try { await Task.WhenAll(tasks).ConfigureAwait(false); }
        catch { /* Вызывающие сохраняют типизированные результаты; завершение наблюдает все допущенные задачи. */ }
    }
}
