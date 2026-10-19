using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Explicit native save capability gate for a stand without the proven original master/file implementation.</summary>
/// <remarks>Used instead of trial SQL execution or silently falling back to a simulator. No dependencies, IO,
/// transaction, file mutation, background task or retry. Admission rejects before preparation/staging. Even a
/// miswired direct dispatch proves no effects because this boundary has no side-effect implementation.
/// Readable existing SQL metadata does not make the unavailable native save/probe/finalization contract usable.</remarks>
public sealed class UnavailableNativeDocumentSaveBoundary : IDocumentSaveAdmission, IDocumentSaveServer, IDocumentSaveFinalization
{
    /// <summary>Rejects unavailable native capability for a structurally valid captured action without touching its source.</summary>
    public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); token.ThrowIfCancellationRequested();
        return Task.FromResult(new DocumentSaveAdmission(DocumentSaveIssue.CapabilityUnavailable, false, false,
            ImmutableArray<DocumentPropertyIssue>.Empty, DocumentSaveBackend.NativeArchive));
    }

    /// <summary>Rejects direct dispatch without guessed identities; no effects are proven by the absence of all mutation code.</summary>
    public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(stage); request.Validate(); token.ThrowIfCancellationRequested();
        return Task.FromResult(new DocumentSaveDispatchResult(null, ProvenNoEffects: true));
    }

    /// <summary>Does not invent a physical/native receipt from an ID or archive metadata row.</summary>
    public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry); token.ThrowIfCancellationRequested();
        return Task.FromException<DocumentSaveProbe?>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    }

    /// <summary>Forbids finalization when native content cannot be established; no earlier violating SQL adapter is reused.</summary>
    public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(content); token.ThrowIfCancellationRequested();
        return Task.FromException<DocumentSaveRequiredSteps>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    }
}
