using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private OwnedWindowLifetime? documentWorkLifetime;
    private Task documentWorkObservation = Task.CompletedTask;
    private bool ownedWorkRefreshRequired;

    /// <summary>Сохраняет намерение обновления при ошибках очистки и чтения; снимает его только успешное чтение достоверных данных.</summary>
    private async Task RefreshOwnedWorkAsync()
    {
        if (closing || !ownedWorkRefreshRequired) return;
        long refusal = workspace.NavigationRefusalVersion;
        await workspace.RefreshAsync();
        // Чтения рабочего пространства могут сообщать встроенную ошибку или отказывать в переходе без исключения.
        ownedWorkRefreshRequired = workspace.Error.Length != 0 || workspace.NavigationRefusalVersion != refusal;
    }

    /// <summary>Обычное закрытие пользователем наблюдается без обработчика Closed async-void и повторного освобождения контроллера.</summary>
    private async Task ObserveDocumentWorkAsync(OwnedWindowLifetime lifetime)
    {
        try { await lifetime.Completion; }
        catch (Exception error)
        {
            logger.LogError("Document work lifetime failed: {ExceptionType}", error.GetType().Name);
            if (closing) ShutdownExitCode = 1;
            else model.ShowInteractionFailure();
        }
    }

    /// <summary>Завершение владельца ожидает того же удержанного наблюдателя, однократно сообщающего ошибочный результат.</summary>
    private async Task CloseDocumentWorkAsync(OwnedWindowLifetime lifetime)
    {
        _ = lifetime.CloseAsync();
        await documentWorkObservation;
    }
}
