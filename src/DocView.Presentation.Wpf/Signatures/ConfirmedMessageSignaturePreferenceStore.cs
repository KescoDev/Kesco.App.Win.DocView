using System.Windows.Threading;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Один подтверждённый владелец настроек Documents, общий с настройками сообщений, без подмены локальным профилем.</summary>
internal sealed class ConfirmedMessageSignaturePreferenceStore(Func<MessageSettingsViewModel?> owner, Dispatcher dispatcher) : ISignaturePreferencesStore
{
    public Task<bool> ReadMessageOnEndSignAsync(CancellationToken token) => OnOwnerAsync(async () =>
    {
        token.ThrowIfCancellationRequested();
        var model = owner() ?? throw new InvalidOperationException("Confirmed message settings unavailable.");
        // Занятый ReloadAsync ожидает уже собственную операцию; подтверждённая кэшированная настройка не требует дополнительного чтения SQL.
        // Unknown устраняется только явным перечитыванием настроек сообщений, а не простым открытием другого диалога подписанта.
        if (model.IsBusy || model.Current is null && !model.RequiresReload) await model.ReloadAsync().WaitAsync(token);
        if (model.RequiresReload || model.Current is null) throw new ConfirmationFailure(model.SqlDiagnosticPublished);
        return model.Current.MessageOnEndSign;
    }, token);

    public Task WriteMessageOnEndSignAsync(bool value, CancellationToken token) => OnOwnerAsync(async () =>
    {
        token.ThrowIfCancellationRequested();
        var model = owner() ?? throw new InvalidOperationException("Confirmed message settings unavailable.");
        if (model.IsBusy || model.RequiresReload || model.Current is not { } current)
            throw new InvalidOperationException("Explicit message settings reread required.");
        if (!await model.SaveAsync(current with { MessageOnEndSign = value }).WaitAsync(token))
            throw new ConfirmationFailure(model.SqlDiagnosticPublished);
        return true;
    }, token);

    private Task<T> OnOwnerAsync<T>(Func<Task<T>> action, CancellationToken token) => dispatcher.CheckAccess()
        ? action() : dispatcher.InvokeAsync(action, DispatcherPriority.Normal, token).Task.Unwrap();

    private sealed class ConfirmationFailure(bool published) : Exception("Message preference confirmation unavailable."), ISqlDiagnosticFailure
    { public bool SqlDiagnosticPublished => published; }
}
