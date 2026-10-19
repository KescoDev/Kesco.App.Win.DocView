using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class WorkHistoryViewModel
{
    // A document command holds the same exclusion as replay until its final confirmed receipt/follow-up is registered.
    private DocumentHistoryLease? documentLease;
    private TaskCompletionSource? documentCompletion;
    private WorkHistory DocumentHistory => history;

    /// <summary>Резервирует общую историю до запросов и ввода-вывода; занятый, неопределённый или закрывающийся владелец не может начать другое изменение документа.</summary>
    /// <remarks>Called on the presentation context. The command disposes the lease in finally, after observing every write
    /// and registering its receipts. Shutdown cancels Token and awaits this lease; no polling or timer discovers completion.</remarks>
    public DocumentHistoryLease? TryBeginDocumentAction()
    {
        if (disposed || IsBusy || IsUncertain) return null;
        documentCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        documentLease = new(this, lifetime.Token); IsBusy = true;
        try { Changed(); return documentLease; }
        catch { documentLease.Dispose(); throw; }
    }

    /// <summary>Резервирование владельца, используемое только командой документа; обычная регистрация и воспроизведение запрещены, пока оно активно.</summary>
    public sealed class DocumentHistoryLease : IDisposable
    {
        private readonly WorkHistoryViewModel owner;
        private bool released;
        internal DocumentHistoryLease(WorkHistoryViewModel owner, CancellationToken token) { this.owner = owner; Token = token; }
        /// <summary>Отмена общего времени жизни владельца; команды связывают её с собственным признаком закрытия.</summary>
        public CancellationToken Token { get; }
        /// <summary>Регистрирует полное атомарное действие метаданных и лиц до другой отменяемой операции.</summary>
        public void RecordProperties(DocumentReadContext context, DocumentPropertySnapshot before, DocumentPropertyWrite receipt)
        { EnsureOwner(); owner.DocumentHistory.RecordProperties(context, before, receipt); owner.Changed(); }
        /// <summary>Регистрирует подтверждение подписи той же транзакции; удаление финансовой или чужой подписи очищает небезопасный повтор.</summary>
        public void RecordSignature(DocumentSignatureSnapshot before, DocumentSignatureReceipt receipt, bool added)
        { EnsureOwner(); owner.DocumentHistory.RecordSignature(before, receipt, added); owner.Changed(); }
        /// <summary>Регистрирует подтверждённый кортеж сообщения во время последовательных действий после подписи.</summary>
        public void RecordRead(MessageReadReceipt receipt) { EnsureOwner(); owner.DocumentHistory.RecordRead(receipt); owner.Changed(); }
        /// <summary>Регистрирует фактическое подтверждение задания до следующего ожидания или отмены после подписания.</summary>
        public void RecordBatch(WorkBatchReceipt receipt) { EnsureOwner(); owner.DocumentHistory.RecordBatch(receipt); owner.Changed(); }
        /// <summary>Регистрирует точные подтверждения изменения связей до любого отменяемого обновления всплывающего окна.</summary>
        public void RecordLinks(DocumentLinkScope scope, DocumentLinkReceipt receipt, DocumentLinkProposal? creation = null, DocumentLinkNodeKey? group = null)
        { EnsureOwner(); owner.DocumentHistory.RecordLinks(scope, receipt, creation, group); owner.Changed(); }
        /// <summary>Потерянное подтверждение записи блокирует любое воспроизведение до явного согласования или очистки истории.</summary>
        public void MarkUncertain() { EnsureOwner(); owner.IsUncertain = true; owner.Changed(); }
        private void EnsureOwner()
        { if (released || owner.documentLease != this) throw new InvalidOperationException("Document history lease is not active."); }
        /// <summary>Освобождает исключительный доступ ровно один раз и завершает ожидание остановки, даже при ошибке уведомления представления.</summary>
        public void Dispose()
        {
            if (released) return; released = true;
            if (owner.documentLease != this) return;
            owner.documentLease = null; owner.IsBusy = false;
            owner.documentCompletion!.TrySetResult(); owner.Changed();
        }
    }
}
