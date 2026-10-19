using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Исходная загрузка настроек каждого диалога и необязательное обновление выбора после сохранения, отдельные от изменения документа.</summary>
/// <remarks>Provider preserves original settings effects/scoped columns and exposes no new schema. Missing settings
/// return null/false, never guessed defaults. A failed choice write must not revoke a confirmed document save.</remarks>
public interface IDocumentSavePreferencesStore
{
    /// <summary>Загружает текущие настройки зафиксированного единственного исполнителя; сохраняет исходные последствия GetSettings.</summary>
    Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token);
    /// <summary>Записывает только исходные поля выбора сохранения; false означает отсутствие единственной квитанции обновления настроек.</summary>
    Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token);
}

/// <summary>Ограниченная асинхронная операция настроек диалогов сохранения и необязательных продолжений после завершения.</summary>
/// <remarks>One active call plus16 waiting, finite30s including queue, no Dispatcher/retry/background task.
/// The calling dialog/follow-up owns its task and captured choices. Timeout/cancel after a write may require
/// settings reload; never infer document rollback or repeat its file RPC. Logs contain only reviewed fixed metadata.</remarks>
public sealed class DocumentSavePreferencesService(IDocumentSavePreferencesStore store, ILogger<DocumentSavePreferencesService> logger)
{
    // Bounds current preference reads/writes and preserves their order inside this application session.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Отложенно загружает настройки при открытии диалога сохранения; не участвует в обычной перезагрузке каталога.</summary>
    public Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); return RunAsync(false, ct => store.LoadAsync(actorId, ct), token); }

    /// <summary>Сохраняет зафиксированные параметры после подтверждённого обязательного завершения; вызывающие стороны удерживают независимую квитанцию сохранения.</summary>
    public Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); ArgumentNullException.ThrowIfNull(choices); choices.Validate(); return RunAsync(true, ct => store.SaveAsync(actorId, choices, ct), token); }

    /// <summary>Последовательно выполняет ограниченные вызовы настроек вызывающей стороны и записывает результаты из замкнутого набора без значений настроек.</summary>
    private async Task<T> RunAsync<T>(bool write, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; Guid operationId = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            T value = await action(linked.Token).ConfigureAwait(false);
            // A confirmed write receipt survives cancellation arriving after its provider response.
            if (!write) linked.Token.ThrowIfCancellationRequested();
            outcome = value is false || value is null ? "Unavailable" : "Completed"; return value;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { DocumentSaveDiagnosticEvents.PreferencesFailure(logger, operationId, error.GetType().Name); } catch { }
            DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, operationId, "Preferences", error);
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { DocumentSaveDiagnosticEvents.PreferencesEnded(logger, operationId, write, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
