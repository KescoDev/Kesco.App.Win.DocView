using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Exact-content signature composition and an owned normal message composer after confirmed signing.</summary>
internal sealed partial class MainWindow
{
    private readonly Func<PreviewViewModel, Window, DocumentSignaturePanelViewModel>? signaturePanelFactory;
    /// <summary>Source curEmpID is independent of the employee-for chosen for signing.</summary>
    internal int? SignatureWorkspaceEmployeeId => model.SelectedFolder?.Key.EmployeeId ?? OwnEmployeeId;
    /// <summary>Publishes an invalidation into the root's existing bounded queue; no direct or parallel refresh.</summary>
    internal void PublishDocumentMutation(int documentId) => notifications.Publish(new(DatabaseNotificationKind.Document, DocumentId: documentId));
    /// <summary>Opens explicit recipients for the captured signed ID even when sign-and-remove already removed its work membership.</summary>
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
