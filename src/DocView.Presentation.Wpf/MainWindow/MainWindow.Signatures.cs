using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Подключение подписей точного содержимого и собственного обычного редактора сообщения после подтверждённого подписания.</summary>
internal sealed partial class MainWindow
{
    private readonly Func<PreviewViewModel, Window, DocumentSignaturePanelViewModel>? signaturePanelFactory;
    /// <summary>Исходный curEmpID независим от замещаемого сотрудника, выбранного для подписания.</summary>
    internal int? SignatureWorkspaceEmployeeId => model.SelectedFolder?.Key.EmployeeId ?? OwnEmployeeId;
    /// <summary>Публикует уведомление об устаревании в существующую ограниченную очередь корня без прямого и параллельного обновления.</summary>
    internal void PublishDocumentMutation(int documentId) => notifications.Publish(new(DatabaseNotificationKind.Document, DocumentId: documentId));
    /// <summary>Открывает явных получателей зафиксированного подписанного документа, даже если подписать-и-удалить уже убрало рабочую принадлежность.</summary>
    /// <remarks>The signature owner has released its history reservation. Compose/send providers recheck document
    /// visibility and the captured employee's substitution. No implicit send, pre-compose read or navigation advance.
    /// Cancellation closes/drains the actual editor and all its children before this task returns.</remarks>
    internal async Task OpenSignatureMessageAsync(int employeeId, int documentId, string text, Window owner, CancellationToken token)
    {
        Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (closing || sendFactory is null || mailingFactory is null || workWindow is not null || catalogDialog is not null)
            throw new InvalidOperationException("Message editor is unavailable.");
        var operation = sendFactory(new(employeeId, null), [documentId]); operation.CommonText = text;
        var window = new MessageSendWindow(operation, mailingFactory) { Owner = owner };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult(); workWindow = window; workViewModel = operation; UpdateState();
        try { window.Show(); await OwnedWindowRequest.ObserveAsync(window, closed.Task, token); }
        finally
        {
            await window.CloseOwnedAsync();
            // The editor has joined its send attempt. Retain a confirmed placement receipt before any refresh/cancellation.
            if (operation.Result?.WorkRemoval is { } removal) history?.RecordBatch(removal);
            if (ReferenceEquals(workWindow, window)) { workWindow = null; workViewModel = null; }
            if (!closing) { if (operation.RequiresOwnerRefresh) PublishDocumentMutation(documentId); UpdateState(); }
        }
    }
}
