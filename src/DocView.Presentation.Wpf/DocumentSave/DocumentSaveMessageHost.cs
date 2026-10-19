using System.ComponentModel;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное исходное взаимодействие сообщения после сохранения через существующий редактор и фактическую квитанцию отправки.</summary>
/// <remarks>Composition calls this on the owner's Dispatcher after native current-actor checks. One active
/// composer, two-minute deadline, no modal wait or polling. A confirmed send closes/drains the composer;
/// user close without a send returns Cancelled. Owner close, deadline or failed/uncertain send cannot trigger
/// the source forced-message Work fallback. Caller observes the task; finally joins every started close.</remarks>
internal sealed class DocumentSaveMessageHost(Window owner, Func<WorkFolderKey, int[], MessageSendViewModel> create,
    Func<MailingListViewModel> mailing, Func<bool> available)
{
    // Prevents overlapping owned composers; all accesses are confined to the owner's Dispatcher.
    private MessageSendWindow? active;

    /// <summary>Возвращается после фактического закрытия дочернего окна и редактора списка, сохраняя подтверждённую отправку при поздней отмене.</summary>
    internal async Task<DocumentSaveMessageResult> ComposeAsync(int actorId, DocumentSaveIdentities identities,
        bool forced, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); identities.Validate(); token.ThrowIfCancellationRequested();
        if (active is not null || !available()) return new(DocumentSaveMessageOutcome.Failed, DocumentSaveIssue.CapabilityUnavailable);
        var operation = create(new(actorId, null), [identities.DocumentId]);
        MessageSendWindow window;
        try { window = new(operation, mailing) { Owner = owner }; }
        catch { await operation.DisposeAsync(); throw; }
        active = window;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? observedClose = null;
        using var cancellation = request.Token.Register(() => cancelled.TrySetResult());
        void OwnerClosed(object? sender, EventArgs args) => request.Cancel();
        void Closed(object? sender, EventArgs args) => closed.TrySetResult();
        void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (observedClose is null && (operation.Result?.Status == MessageSendStatus.Completed ||
                operation.CurrentEmployeeId > 0 && operation.CurrentEmployeeId != actorId))
            { observedClose = window.CloseOwnedAsync(); closeStarted.TrySetResult(); }
        }
        owner.Closed += OwnerClosed; window.Closed += Closed; operation.PropertyChanged += Changed;
        try
        {
            // Forced — правило продолжения в Application; само окно никогда не добавляет задания и не отправляет неявно.
            window.Show();
            await Task.WhenAny(closed.Task, cancelled.Task, closeStarted.Task);
            await (observedClose ?? window.CloseOwnedAsync());
            await closed.Task;
            if (operation.CurrentEmployeeId != actorId) return new(DocumentSaveMessageOutcome.Failed, DocumentSaveIssue.Denied);
            if (operation.Result?.Status == MessageSendStatus.Completed) return new(DocumentSaveMessageOutcome.Accepted);
            if (request.IsCancellationRequested)
                return new(DocumentSaveMessageOutcome.Failed, token.IsCancellationRequested ? DocumentSaveIssue.Cancelled :
                    deadline.IsCancellationRequested ? DocumentSaveIssue.TimedOut : DocumentSaveIssue.CapabilityUnavailable);
            if (window.UserCloseRequested && operation.Result is null && !operation.RequiresOwnerRefresh && !operation.RequiresReconciliation)
                return new(DocumentSaveMessageOutcome.Cancelled, DocumentSaveIssue.Cancelled);
            return new(DocumentSaveMessageOutcome.Failed, operation.RequiresReconciliation
                ? DocumentSaveIssue.ReconciliationRequired : DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            operation.PropertyChanged -= Changed; owner.Closed -= OwnerClosed; window.Closed -= Closed;
            try { await (observedClose ?? window.CloseOwnedAsync()); }
            finally { active = null; }
        }
    }
}
