using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Native save admission/RPC/probe composition; physical evidence is independently verified in the owned worker.</summary>
/// <remarks>Dependencies are borrowed by one native coordinator. No simulator, JSON catalog, second journal,
/// server-file substitute, automatic replay, metadata repair or grant occurs. Late errors preserve original
/// uncertain state. Caller owns awaited finite tasks and the existing durable journal/artifact owner.</remarks>
public sealed class NativeDocumentSaveBoundary(INativeDocumentSaveRepository repository,
    NativeDocumentSaveStaging staging, int actorId) : IDocumentSaveAdmission, IDocumentSaveServer
{
    /// <inheritdoc />
    public async Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); token.ThrowIfCancellationRequested();
        if (request.ActorId != actorId) return new(DocumentSaveIssue.Denied, false, false, [], DocumentSaveBackend.NativeArchive);
        var admission = await repository.CheckAsync(request, token).ConfigureAwait(false);
        if (admission.Issue != DocumentSaveIssue.None) return admission;
        var archive = await repository.ReadArchiveAsync(request.Intent.ArchiveId, actorId, token).ConfigureAwait(false);
        if (archive is null) return new(DocumentSaveIssue.Denied, false, false, [], DocumentSaveBackend.NativeArchive);
        try { _ = NativeDocumentSaveStaging.Root(archive); }
        catch (ArgumentException) { return new(DocumentSaveIssue.CapabilityUnavailable, false, false, [], DocumentSaveBackend.NativeArchive); }
        return admission;
    }

    /// <inheritdoc />
    public async Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
    {
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage || request.PrintedReplacementInventory is not null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        if (request.ActorId != actorId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        await staging.VerifyAsync(request.OperationId, stage, token).ConfigureAwait(false);
        string basename = PrivateArchiveStageProtocol.Basename(stage.Token, NativeDocumentSaveStaging.Describe(stage.Artifact));
        return await repository.DispatchAsync(request, stage, basename, token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        DocumentSaveJournalEntry expected, CancellationToken token)
    {
        DocumentSaveJournalRules.RequireNativeDispatch(request, stage, expected);
        if (request.ActorId != actorId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        await staging.VerifyAsync(request.OperationId, stage, token).ConfigureAwait(false);
        string basename = PrivateArchiveStageProtocol.Basename(stage.Token, NativeDocumentSaveStaging.Describe(stage.Artifact));
        return await repository.DispatchAsync(request, stage, basename, expected, token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry); DocumentSaveJournalRules.Validate(entry);
        if (entry.ActorId != actorId || entry.Backend != DocumentSaveBackend.NativeArchive)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (entry.Identities is null || entry.Artifact is null || entry.StageToken is null) return null;
        var before = await repository.ReadCommittedAsync(entry, token).ConfigureAwait(false);
        if (before is null || before.Image.Format != (entry.Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF")) return null;
        await staging.InspectAsync(entry, before.Archive, token).ConfigureAwait(false);
        var after = await repository.ReadCommittedAsync(entry, token).ConfigureAwait(false);
        if (after is null || before.Archive != after.Archive || before.Image != after.Image ||
            before.MainImageId != after.MainImageId || !before.Properties.HasSameRevision(after.Properties))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        // Completed groups come solely from the trusted original journal, never inference from arbitrary server rows.
        return new(entry.Identities, entry.ArchiveId, entry.Artifact, true, entry.Completed,
            DocumentSaveBackend.NativeArchive, after.Image, after.MainImageId, after.Properties);
    }
}
