using System.ComponentModel;
using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentSaveWindow
{
    /// <summary>Observed owner/cancellation close; durable save outcomes remain owned by the coordinator.</summary>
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

    /// <summary>Drains initialization and all owned commands/prompts before the actual HWND closes; failure allows retry.</summary>
    private async Task CloseCoreAsync()
    {
        try
        {
            directoryLifetime.Cancel();
            personHintsPopup.IsOpen = false;
            if (personEditor is not null) await personEditor.DisposeAsync();
            if (directoryPicker is not null) await directoryPicker.DisposeAsync();
            await personInteraction;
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
