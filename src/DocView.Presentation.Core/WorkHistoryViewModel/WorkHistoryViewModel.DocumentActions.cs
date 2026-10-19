using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class WorkHistoryViewModel
{
    // A document command holds the same exclusion as replay until its final confirmed receipt/follow-up is registered.
    private DocumentHistoryLease? documentLease;
    private TaskCompletionSource? documentCompletion;
    private WorkHistory DocumentHistory => history;

    /// <summary>Reserves the shared history before prompts/I/O; a busy/uncertain/closing owner cannot start another document mutation.</summary>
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

    /// <summary>Owned reservation used only by a document command; regular registration/replay remains disabled while it is active.</summary>
    public sealed class DocumentHistoryLease : IDisposable
    {
        private readonly WorkHistoryViewModel owner;
        private bool released;
        internal DocumentHistoryLease(WorkHistoryViewModel owner, CancellationToken token) { this.owner = owner; Token = token; }
        /// <summary>Cancellation of the shared owner lifetime; commands link it with their own close token.</summary>
        public CancellationToken Token { get; }
        /// <summary>Registers the full atomic metadata/person action before another cancellable operation.</summary>
        public void RecordProperties(DocumentReadContext context, DocumentPropertySnapshot before, DocumentPropertyWrite receipt)
        { EnsureOwner(); owner.DocumentHistory.RecordProperties(context, before, receipt); owner.Changed(); }
        /// <summary>Registers a same-transaction signature receipt; financial/foreign removal clears unsafe redo.</summary>
        public void RecordSignature(DocumentSignatureSnapshot before, DocumentSignatureReceipt receipt, bool added)
        { EnsureOwner(); owner.DocumentHistory.RecordSignature(before, receipt, added); owner.Changed(); }
        /// <summary>Registers a confirmed message tuple during the signature follow-up stream.</summary>
        public void RecordRead(MessageReadReceipt receipt) { EnsureOwner(); owner.DocumentHistory.RecordRead(receipt); owner.Changed(); }
        /// <summary>Registers an actual work receipt before the next post-signing await/cancellation.</summary>
        public void RecordBatch(WorkBatchReceipt receipt) { EnsureOwner(); owner.DocumentHistory.RecordBatch(receipt); owner.Changed(); }
        /// <summary>Registers exact link mutation receipts before any cancellable popup refresh.</summary>
        public void RecordLinks(DocumentLinkScope scope, DocumentLinkReceipt receipt, DocumentLinkProposal? creation = null, DocumentLinkNodeKey? group = null)
        { EnsureOwner(); owner.DocumentHistory.RecordLinks(scope, receipt, creation, group); owner.Changed(); }
        /// <summary>A lost write receipt blocks all replay until explicit reconciliation/history clearing.</summary>
        public void MarkUncertain() { EnsureOwner(); owner.IsUncertain = true; owner.Changed(); }
        private void EnsureOwner()
        { if (released || owner.documentLease != this) throw new InvalidOperationException("Document history lease is not active."); }
        /// <summary>Releases exclusion exactly once and completes the shutdown wait, even if a view notification fails.</summary>
        public void Dispose()
        {
            if (released) return; released = true;
            if (owner.documentLease != this) return;
            owner.documentLease = null; owner.IsBusy = false;
            owner.documentCompletion!.TrySetResult(); owner.Changed();
        }
    }
}
