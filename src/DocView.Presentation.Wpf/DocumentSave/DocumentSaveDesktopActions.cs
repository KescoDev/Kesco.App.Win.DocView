using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Адаптер Dispatcher для продолжений реального сохранения и существующего собственного редактора сообщений.</summary>
/// <remarks>Root composition supplies captured current-context navigation/form/window handoffs; no SQL or
/// save business rules live here. Callbacks return after registered ownership transfer, not an unbounded
/// window lifetime, and honor the Application follow-up deadline. Message completion waits for actual send
/// or close and drains its children. Composition must keep this adapter out of SimulatorArchive runtime.</remarks>
internal sealed class DocumentSaveDesktopActions : IDocumentSaveDesktopActions
{
    private readonly Window owner;
    private readonly Func<bool> available;
    private readonly DocumentSaveMessageHost messages;
    private readonly Func<DocumentSaveIdentities, CancellationToken, Task<DocumentSaveIssue>> open;
    private readonly Func<DocumentSaveIdentities, bool, CancellationToken, Task<DocumentSaveIssue>> navigate, form;

    /// <summary>Связывает управляемые передачи интерфейсу; вызывающая сторона явно задаёт существующие корневые операции без запасных заглушек.</summary>
    internal DocumentSaveDesktopActions(Window owner, Func<bool> available,
        Func<WorkFolderKey, int[], MessageSendViewModel> createMessage, Func<MailingListViewModel> mailing,
        Func<DocumentSaveIdentities, CancellationToken, Task<DocumentSaveIssue>> open,
        Func<DocumentSaveIdentities, bool, CancellationToken, Task<DocumentSaveIssue>> navigate,
        Func<DocumentSaveIdentities, bool, CancellationToken, Task<DocumentSaveIssue>> form)
    {
        this.owner = owner ?? throw new ArgumentNullException(nameof(owner)); owner.Dispatcher.VerifyAccess();
        this.available = available ?? throw new ArgumentNullException(nameof(available));
        ArgumentNullException.ThrowIfNull(createMessage); ArgumentNullException.ThrowIfNull(mailing);
        messages = new(owner, createMessage, mailing, available);
        this.open = open ?? throw new ArgumentNullException(nameof(open));
        this.navigate = navigate ?? throw new ArgumentNullException(nameof(navigate));
        this.form = form ?? throw new ArgumentNullException(nameof(form));
    }

    /// <inheritdoc />
    public Task<DocumentSaveIssue> OpenWindowAsync(DocumentSaveIdentities identities, CancellationToken token) =>
        OnUiAsync(() => available() && owner.IsLoaded ? open(identities, token) : Task.FromResult(DocumentSaveIssue.CapabilityUnavailable), token);

    /// <inheritdoc />
    public Task<DocumentSaveMessageResult> ComposeMessageAsync(int actorId, DocumentSaveIdentities identities, bool forced, CancellationToken token) =>
        OnUiAsync(() => owner.IsLoaded ? messages.ComposeAsync(actorId, identities, forced, token) :
            Task.FromResult(new DocumentSaveMessageResult(DocumentSaveMessageOutcome.Failed, DocumentSaveIssue.CapabilityUnavailable)), token);

    /// <inheritdoc />
    public Task<DocumentSaveIssue> RefreshAndNavigateAsync(DocumentSaveIdentities identities, bool navigate, CancellationToken token) =>
        OnUiAsync(() => available() && owner.IsLoaded ? this.navigate(identities, navigate, token) : Task.FromResult(DocumentSaveIssue.CapabilityUnavailable), token);

    /// <inheritdoc />
    public Task<DocumentSaveIssue> OpenFormAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token) =>
        OnUiAsync(() => available() && owner.IsLoaded ? form(identities, slave, token) : Task.FromResult(DocumentSaveIssue.CapabilityUnavailable), token);

    /// <summary>Асинхронно передаёт работу Dispatcher владельца и наблюдает фактическую задачу обработчика без блокировки обоих потоков.</summary>
    private async Task<T> OnUiAsync<T>(Func<Task<T>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (owner.Dispatcher.CheckAccess()) return await action();
        var observation = await owner.Dispatcher.InvokeAsync(action, System.Windows.Threading.DispatcherPriority.Normal, token);
        return await observation.ConfigureAwait(false);
    }
}
