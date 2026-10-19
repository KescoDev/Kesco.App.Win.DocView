using System.ComponentModel;
using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentSaveWindow
{
    /// <summary>Наблюдаемое закрытие владельцем и отменой; устойчивые результаты сохранения остаются у координатора.</summary>
    public async Task CloseOwnedAsync()
    {
        Dispatcher.VerifyAccess();
        if (allowClose) { await closed.Task; return; }
        if (!closing) Close();
        if (shutdown is { } task) await task;
        if (!allowClose) throw new DocumentContentException("Закрытие окна сохранения не завершено. Повторите действие.");
        await closed.Task;
    }

    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true;
        if (closing) return;
        closing = true; IsEnabled = false;
        shutdown = CloseCoreAsync(); await shutdown;
    }

    /// <summary>Завершает инициализацию и все собственные команды и предупреждения до фактического закрытия HWND; ошибка допускает повтор.</summary>
    private async Task CloseCoreAsync()
    {
        try
        {
            directoryLifetime.Cancel();
            if (directoryPicker is not null) await directoryPicker.DisposeAsync();
            model.CancelCurrent(); await model.DisposeAsync(); await initialization;
            directoryLifetime.Dispose();
            model.PropertyChanged -= ModelChanged;
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch (Exception failure)
        {
            try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), failure, "Save window close failed with {ExceptionType}", failure.GetType().Name); } catch { }
            status.Text = "Окно не удалось закрыть. Повторите закрытие после завершения операции.";
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
