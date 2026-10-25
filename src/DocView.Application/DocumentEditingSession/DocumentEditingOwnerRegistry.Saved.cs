using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    private sealed record SavedTicket(Entry Entry, EditingDocumentSaveSource Source, int ActorId, int ArchiveId,
        DocumentSaveRequiredSteps Required, DocumentSaveArtifact Artifact);
    private readonly Dictionary<Guid, SavedTicket> savedTickets = [];

    /// <summary>Creates a completion adapter which independently reads durable evidence; scalar callbacks grant no authority.</summary>
    public IDocumentSaveEditorCompletion CreateSaveCompletion(IDocumentSaveJournal journal,
        Func<DocumentSaveJournalEntry, CancellationToken, Task<DocumentSaveProbe?>>? verify = null)
    {
        ArgumentNullException.ThrowIfNull(journal);
        return new SavedCompletion(this, journal, verify);
    }

    private sealed class SavedCompletion(DocumentEditingOwnerRegistry registry, IDocumentSaveJournal journal,
        Func<DocumentSaveJournalEntry, CancellationToken, Task<DocumentSaveProbe?>>? verify) : IDocumentSaveEditorCompletion
    {
        public async Task CompleteAsync(DocumentSaveJournalEntry completed, CancellationToken token)
        {
            if (verify is null || completed.Backend != DocumentSaveBackend.NativeArchive || completed.Mode != DocumentSaveMode.ReplaceImage) return;
            var durable = await journal.ReadAsync(completed.OperationId, token).ConfigureAwait(false);
            if (durable is null || durable.Revision != completed.Revision || durable.ActorId != completed.ActorId ||
                durable.Artifact != completed.Artifact || durable.Identities != completed.Identities ||
                durable.TargetDocumentId != completed.TargetDocumentId || durable.TargetImageId != completed.TargetImageId ||
                durable.Phase != DocumentSavePhase.Completed ||
                durable.Backend != DocumentSaveBackend.NativeArchive || durable.Mode != DocumentSaveMode.ReplaceImage ||
                (durable.Completed & durable.Required) != durable.Required || durable.Artifact is null || durable.Identities is null) return;
            await registry.CompleteSavedAsync(durable, verify, token).ConfigureAwait(false);
        }
    }

    private async Task CompleteSavedAsync(DocumentSaveJournalEntry completed,
        Func<DocumentSaveJournalEntry, CancellationToken, Task<DocumentSaveProbe?>> verify, CancellationToken token)
    {
        SavedTicket ticket;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (!savedTickets.TryGetValue(completed.OperationId, out ticket!) || disposed || Volatile.Read(ref closing) != 0) return;
            var source = ticket.Source;
            if (source.Baseline.Origin is SimulatorDocumentContext || ticket.ActorId != completed.ActorId || ticket.ArchiveId != completed.ArchiveId || ticket.Required != completed.Required || ticket.Artifact != completed.Artifact ||
                completed.TargetDocumentId != source.Baseline.Image.DocumentId || completed.TargetImageId != source.Baseline.Image.ImageId ||
                completed.Identities!.DocumentId != source.Baseline.Image.DocumentId || completed.Identities.ImageId != source.Baseline.Image.ImageId ||
                owners.GetValueOrDefault(source.Baseline.Image.ImageId) != ticket.Entry || ticket.Entry.Retiring is not null) return;
            ticket.Entry.Waiters++;
        }
        finally { gate.Release(); }
        try
        {
            var opened = await ticket.Entry.Opening!.WaitAsync(token).ConfigureAwait(false);
            if (opened.Session is not { } session || session.DraftId != ticket.Source.DraftId) return;
            if (!DocumentSaveJournalRules.ConfirmsContent(completed, await verify(completed, token).ConfigureAwait(false)))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var result = await session.ExecuteAsync(new AdoptSavedArchiveBaseline(completed.OperationId, ticket.Source.DraftId,
                ticket.Source.GraphRevision, ticket.Source.Baseline, ticket.Artifact, completed,
                ct => verify(completed, ct)), token).ConfigureAwait(false);
            if (result.Outcome != EditingRequestOutcome.Applied)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            await gate.WaitAsync().ConfigureAwait(false);
            try { savedTickets.Remove(completed.OperationId); }
            finally { gate.Release(); }
        }
        finally { await ReleaseWaiterAsync(ticket.Entry).ConfigureAwait(false); }
    }
}
