using System.Windows;

namespace DocView.Presentation.Wpf;

/// <summary>Создаёт собственный диалог сохранения только при явном экспорте без приложения WPF и предметной среды.</summary>
internal static class ManagementReportFilePicker
{
    internal static Task<string?> SelectAsync(CancellationToken token)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Window? owner = null;
            string? path = null;
            Exception? failure = null;
            try
            {
                token.ThrowIfCancellationRequested();
                owner = new Window { ShowInTaskbar = false, Title = "DocView — экспорт отчёта" };
                path = CancellableEditorFilePicker.SaveReport(owner, token);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                try
                {
                    owner?.Close();
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
                catch (Exception error) { failure ??= error; }
                if (failure is OperationCanceledException && token.IsCancellationRequested) result.TrySetCanceled(token);
                else if (failure is not null) result.TrySetException(failure);
                else result.TrySetResult(path);
            }
        }) { IsBackground = true, Name = "DocView report file choice" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        return result.Task;
    }
}
