using System.IO;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Восстановление точного результата и повторное открытие среды той же области для явного стенда приложения.</summary>
internal sealed partial class DocumentSaveStandDesktop
{
    private readonly string? recoveryScope = recoveryDemo ? Guid.NewGuid().ToString("N") : null;
    private StandDocumentSaveRuntimeOptions? capturedOptions;
    private DocumentSaveRecoveryWindow? recoveryWindow;
    private int responseLost;

    /// <summary>Существующее средство имитатора теряет один явно выбранный ответ после окончательной публикации; реальный запуск его не устанавливает.</summary>
    private Task LoseOneResponseAsync(StandSaveFaultPoint point, Guid operationId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool selected = recoveryDemo || subsetResponseLoss == SubsetResponseLoss.First && subsetFirstActive ||
            subsetResponseLoss == SubsetResponseLoss.Second && subsetSecondActive ||
            renditionResponseLoss && renditionOperation == operationId || workflowResponseLoss == WorkflowResponseLoss.Save && workflowSaving;
        if (point == StandSaveFaultPoint.ImageDeleteAfterPublish && workflowResponseLoss == WorkflowResponseLoss.Delete &&
            workflowDeletingOperation == operationId && Interlocked.Exchange(ref responseLost, 1) == 0)
            throw new IOException("Injected standalone lost deletion response.");
        if (point == StandSaveFaultPoint.CatalogPublished && selected && Interlocked.Exchange(ref responseLost, 1) == 0)
            throw new IOException("Injected standalone lost response.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable || recoveryWindow is not null || original.OperationId == Guid.Empty || original.Backend != DocumentSaveBackend.SimulatorArchive)
            throw new InvalidOperationException("Exact standalone recovery is unavailable.");
        var current = runtime!;
        DocumentSaveRecoveryWindow? window = null;
        var interaction = new DocumentSaveCompletionInteraction(owner.Dispatcher, () => window ?? throw new InvalidOperationException("Recovery view unavailable."));
        var model = new DocumentSaveCompletionViewModel(original.OperationId, current.Saves, interaction,
            logging.CreateLogger<DocumentSaveCompletionViewModel>(), original);
        try
        {
            window = new(model, logging) { Owner = owner }; recoveryWindow = window;
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            var observed = model.HasCurrentResult ? model.Result : null;
            ObserveSubsetRecovery(original, observed);
            if (observed?.IsComplete == true) await RefreshCommittedContentAsync(observed, token);
            return observed;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            var observed = model.HasCurrentResult ? model.Result : null;
            ObserveSubsetRecovery(original, observed); return observed;
        }
        finally
        {
            // Фиксируем фактическое восстановление первого, локального сохранения и факса до того, как ошибка закрытия помешает возврату.
            // Закреплённая вторая операция принадлежит владельцу остатка и не должна подменять первый дескриптор корня.
            try
            {
                var observed = model.HasCurrentResult ? model.Result : null;
                ObserveSubsetRecovery(original, observed);
                if (saveObservation?.OperationId == original.OperationId && observed is not null) saveObservation = observed;
            }
            finally
            {
                if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync();
                recoveryWindow = null;
            }
        }
    }

    /// <inheritdoc />
    public async Task<bool> ReopenAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (disposed || capturedOptions is null) throw new InvalidOperationException("Original runtime options unavailable.");
        var decision = await PrepareShutdownAsync(token);
        if (!decision.Allowed) return false;
        stopping = true; Changed?.Invoke(this, EventArgs.Empty);
        try { await DrainRuntimeAsync(); }
        catch
        {
            // Ранний отказ проверки или владения должен сохранять восстановление точного результата, не оставляя действующий координатор недоступным за флагом интерфейса.
            stopping = runtime?.IsOperational != true;
            if (!stopping && host is null) host = CreateEditingHost(runtime!);
            Changed?.Invoke(this, EventArgs.Empty); throw;
        }
        stopping = false;
        await InitializeAsync(token);
        return true;
    }

    /// <summary>Закрывает фактические представления и завершает потребителей заимствованных служб до их владельцев; неудачное освобождение можно явно повторить.</summary>
    private async Task DrainRuntimeAsync()
    {
        await DrainImageWorkflowViewsAsync();
        if (renditionWindow is not null) { await renditionWindow.CloseOwnedAsync(); renditionWindow = null; }
        await DrainSubsetViewsAsync();
        if (recoveryWindow is not null) { await recoveryWindow.CloseOwnedAsync(); recoveryWindow = null; }
        foreach (var window in saveWindows.ToArray()) { await window.CloseOwnedAsync(); saveWindows.Remove(window); }
        if (faxEditor is not null) { await faxEditor.CloseOwnedAsync(); faxEditor = null; }
        foreach (var editor in pendingEditors.ToArray()) { await editor.DisposeAsync(); pendingEditors.Remove(editor); }
        if (host is not null) { await host.DisposeAsync(); host = null; }
        if (runtime is not null) { await runtime.DisposeAsync(); runtime = null; }
    }
}
