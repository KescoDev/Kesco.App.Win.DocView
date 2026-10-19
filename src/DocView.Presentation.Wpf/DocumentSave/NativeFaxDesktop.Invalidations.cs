using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeFaxDesktop
{
    private readonly CancellationTokenSource invalidationLifetime = new();
    private FaxNotificationSession? faxHints;
    private NotificationSubscriptionSession? subscriptions;
    private NotificationQueue? reloads;
    private IIncomingFileSource? watcherSource;
    private Task? watching;
    private bool invalidationsClosing;
    private bool invalidationsDisposed;

    private void StartInvalidations(FaxViewModel model, Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscribe)
    {
        faxHints = new(folder);
        reloads = new(async (_, token) =>
        {
            token.ThrowIfCancellationRequested();
            await parent.Dispatcher.InvokeAsync(async () =>
            {
                if (!invalidationsClosing) await model.RefreshAsync();
            }, DispatcherPriority.Background, token).Task.Unwrap().ConfigureAwait(false);
        }, logging.CreateLogger<NotificationQueue>());
        faxHints.Invalidated += () => reloads.RequestReconciliation();
        if (subscribe is not null)
        {
            subscriptions = subscribe(hint =>
            {
                if (hint.Kind == DatabaseNotificationKind.Fax) faxHints.Notify(12, hint.FolderId);
            });
            subscriptions.SelectFaxFolders([folder]);
        }
        // Здесь создаётся только сигнал сброса. Перечитывание SQL с проверкой доступа остаётся в модели и службе.
        watching = Task.Run(async () =>
        {
            var token = invalidationLifetime.Token;
            try
            {
                if (await access.ReadFolderPathAsync(actor, folder, direction, token).ConfigureAwait(false) != root)
                    throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                var identity = Guid.NewGuid();
                watcherSource = root.StartsWith("\\\\", StringComparison.Ordinal)
                    ? new IsolatedNetworkIncomingFileSource(Environment.ProcessPath!, root, IncomingFolderKind.SystemFolder, identity)
                    : new DirectoryIncomingFileSource(root, IncomingFolderKind.SystemFolder, identity, logger: logging.CreateLogger<DirectoryIncomingFileSource>());
                await foreach (var change in watcherSource.ChangesAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    reloads.RequestReconciliation();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception failure)
            {
                try { diagnostics.LogWarning(new EventId(2450, "FaxWatcherStopped"), "Fax folder {FolderId} watcher stopped with {ExceptionType}; explicit refresh remains available", folder, failure.GetType().Name); } catch { }
                if (!token.IsCancellationRequested) reloads.RequestReconciliation();
            }
        });
    }

    private async ValueTask StopInvalidationsAsync()
    {
        if (invalidationsDisposed) return;
        invalidationsClosing = true;
        faxHints?.Dispose();
        await invalidationLifetime.CancelAsync();
        if (subscriptions is not null) { await subscriptions.DisposeAsync(); subscriptions = null; }
        if (watching is not null) { await watching; watching = null; }
        if (watcherSource is not null) { await watcherSource.DisposeAsync(); watcherSource = null; }
        if (reloads is not null) { await reloads.DisposeAsync(); reloads = null; }
        invalidationLifetime.Dispose(); invalidationsDisposed = true;
    }
}
