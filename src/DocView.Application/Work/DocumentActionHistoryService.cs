using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>One whole confirmed metadata/person action, with a new expected revision after every successful replay.</summary>
public sealed record DocumentPropertyHistoryEntry(DocumentReadContext Context, DocumentPropertySnapshot Before,
    DocumentPropertySnapshot After, DocumentPropertySnapshot Expected) : ArchiveHistoryEntry(Before.DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"Реквизиты и лица: документ {DocumentId}";
}

/// <summary>Bounded signature history token; content/financial bodies are reduced to fingerprints instead of retained in history.</summary>
/// <remarks>Full provider tokens are reread for each replay and compared before its conditional write. Fingerprints are
/// concurrency evidence, never authority. Neither token bodies nor fingerprints are displayed or operationally logged.</remarks>
public sealed record DocumentSignatureHistoryRevision(DocumentPropertySnapshot Properties, string ContentHash, string FinancialHash);

/// <summary>One own-actor signature action; redo uses actual new server identity/date and never repeats post-commit messaging/work.</summary>
public sealed record DocumentSignatureHistoryEntry(DocumentSignatureScope Scope, bool WasAdded, bool Present,
    DocumentPropertySignature Signature, DocumentSignatureHistoryRevision Expected) : ArchiveHistoryEntry(Scope.DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"{(WasAdded ? "Подпись" : "Снятие подписи")}: документ {DocumentId}";
}

/// <summary>One general relation add/delete; current actual identity is replaced after a fresh authorized recreation.</summary>
public sealed record DocumentLinkHistoryEntry(DocumentLinkProposal Proposal, bool WasAdded, bool Present,
    DocumentLinkRelation Relation) : ArchiveHistoryEntry(Proposal.Root.DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"{(WasAdded ? "Создание связи" : "Удаление связи")}: документ {DocumentId}";
}

/// <summary>One atomic two-row order exchange; captures exact post-trigger revisions and the source popup group.</summary>
public sealed record DocumentLinkOrderHistoryEntry(DocumentLinkScope Scope, DocumentLinkNodeKey? Group,
    ImmutableArray<DocumentLinkRelation> Expected) : ArchiveHistoryEntry(Scope.DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"Порядок связей: документ {DocumentId}";
}

/// <summary>Explicit UI port for fresh history warnings; null cancels replay without changing the stack or database.</summary>
public interface IDocumentHistoryConfirmation
{
    /// <summary>Approves only named warnings from this immutable review; no-number/input editing requires a separate editor.</summary>
    /// <remarks>Application may call from a non-UI context. The UI adapter must dispatch asynchronously and own/cancel its prompt.</remarks>
    Task<ImmutableArray<DocumentPropertyIssue>?> ConfirmAsync(DocumentPropertyReview review, CancellationToken token);
}

/// <summary>B11 replay orchestration shared by the main Application history; no UI, provider or synchronous waits.</summary>
/// <remarks>WorkHistory serializes and owns these tasks. Each replay reauthorizes, checks a full expected revision and
/// performs at most one conditional transaction; new warnings use an explicit port. No retry/overwrite. Confirmed receipts
/// survive late cancellation and replace the next stack entry before another await. Work/Shared origins remain captured;
/// Catalog/Search become currently visible individual cards for own edits leaving navigation filters (DIV-076).
/// Read marks/messages/end-work are separate entries/workflows, never replayed as a signature side effect (DIV-077).</remarks>
public sealed class DocumentActionHistoryService(DocumentPropertyService properties, DocumentSignatureService signatures,
    ILogger<DocumentActionHistoryService> logger, IDocumentHistoryConfirmation? confirmation = null, DocumentLinkService? links = null,
    IDocumentStampHistoryRestorer? stamps = null)
{
    /// <summary>Captures exact general-link/order changes; form-owned field mutations have no generic popup undo.</summary>
    public ArchiveHistoryEntry? Capture(DocumentLinkScope scope, DocumentLinkReceipt receipt, DocumentLinkProposal? creation, DocumentLinkNodeKey? group)
    {
        if (receipt.Outcome != DocumentLinkOutcome.Committed) return null;
        if (links is null) throw new InvalidOperationException("Link history service is not configured.");
        var root = scope with { Origin = HistoryContext(scope.Origin, scope.DocumentId) };
        if (receipt.Changes.Length == 2 && receipt.Changes.All(x => x.Before is not null && x.After is not null))
            return new DocumentLinkOrderHistoryEntry(root, group, receipt.Changes.Select(x => x.After!).ToImmutableArray());
        if (receipt.Changes.Length != 1 || creation?.FieldId is not null) return null;
        var change = receipt.Changes[0]; var row = change.After ?? change.Before!;
        if (row.FieldId is not null || change.Before is not null && change.After is not null) return null;
        var direction = row.ParentId == scope.DocumentId ? CatalogLinkDirection.Results : CatalogLinkDirection.Bases;
        int targetId = row.ParentId == scope.DocumentId ? row.ChildId : row.ParentId;
        var target = creation?.Target ?? new DocumentLinkScope(new DocumentNodeContext(targetId), targetId);
        if (target.DocumentId != targetId || creation is not null && creation.Root != scope)
            throw new ArgumentException("Link history endpoints differ from receipt.");
        target = target with { Origin = HistoryContext(target.Origin, target.DocumentId) };
        bool added = change.Before is null;
        return new DocumentLinkHistoryEntry(new(root, target, direction), added, added, row);
    }

    /// <summary>Replays only the exact general relation; fresh duplicate/cycle/visibility checks precede each recreation.</summary>
    public async Task<DocumentLinkHistoryEntry?> ReplayAsync(DocumentLinkHistoryEntry entry, bool forward, CancellationToken token)
    {
        bool desired = forward ? entry.WasAdded : !entry.WasAdded;
        if (desired == entry.Present) throw new InvalidOperationException("Link history direction invariant.");
        DocumentLinkReceipt receipt;
        if (desired)
        {
            var review = await links!.ReviewAsync(entry.Proposal, token).ConfigureAwait(false);
            if (review?.Check != DocumentLinkCheck.Available) return null;
            receipt = await links.AddAsync(review, token).ConfigureAwait(false);
        }
        else
        {
            var snapshot = await links!.ReadAsync(entry.Proposal.Root, entry.Relation.Id, token).ConfigureAwait(false);
            if (snapshot is null || snapshot.Relation != entry.Relation) return null;
            receipt = await links.DeleteAsync(snapshot, token).ConfigureAwait(false);
        }
        return receipt.Outcome == DocumentLinkOutcome.Committed && receipt.Changes.Length == 1
            ? entry with { Present = desired, Relation = receipt.Changes[0].After ?? receipt.Changes[0].Before! } : null;
    }

    /// <summary>The same conditional two-row swap is its own inverse; external row changes stop without popping history.</summary>
    public async Task<DocumentLinkOrderHistoryEntry?> ReplayAsync(DocumentLinkOrderHistoryEntry entry, CancellationToken token)
    {
        if (entry.Expected.IsDefault || entry.Expected.Length != 2) throw new ArgumentException("Invalid link order history.");
        var first = await links!.ReadAsync(entry.Scope, entry.Expected[0].Id, token, entry.Group).ConfigureAwait(false);
        var second = await links.ReadAsync(entry.Scope, entry.Expected[1].Id, token, entry.Group).ConfigureAwait(false);
        if (first is null || second is null || first.Relation != entry.Expected[0] || second.Relation != entry.Expected[1]) return null;
        var receipt = await links.SwapAsync(first, second, token).ConfigureAwait(false);
        return receipt.Outcome == DocumentLinkOutcome.Committed && receipt.Changes.Length == 2
            ? entry with { Expected = receipt.Changes.Select(x => x.After!).ToImmutableArray() } : null;
    }

    /// <summary>Captures an actual whole property commit; no-op/denied/conflict receipts must not clear redo or create an entry.</summary>
    public DocumentPropertyHistoryEntry? Capture(DocumentReadContext context, DocumentPropertySnapshot before, DocumentPropertyWrite receipt)
    {
        if (receipt.Outcome != DocumentPropertyWriteOutcome.Saved) return null;
        var after = DocumentPropertyService.Validate(receipt.Snapshot, before.DocumentId) ?? throw new ArgumentException("Missing property history receipt.");
        DocumentPropertyService.Validate(before, before.DocumentId);
        if (before.ActorId != after.ActorId || before.AllowedFields != DocumentPropertyFields.All)
            throw new ArgumentException("Invalid property history authority.");
        return new(HistoryContext(context, before.DocumentId), before, after, after);
    }

    /// <summary>Captures own-actor signature changes only; financial/foreign deletion requires explicit non-undoable UI disclosure.</summary>
    public DocumentSignatureHistoryEntry? Capture(DocumentSignatureSnapshot before, DocumentSignatureReceipt receipt, bool added)
    {
        if (receipt.Outcome != DocumentSignatureOutcome.Committed) return null;
        if (receipt.Scope != before.Scope || receipt.Signature is not { } actual || receipt.Snapshot is not { } after)
            throw new ArgumentException("Missing signature history receipt.");
        if (receipt.RemovedConfirmationTransactions > 0 || actual.ActorId != before.Properties.ActorId)
        {
            logger.LogInformation("Confirmed signature action has no safe undo; document {DocumentId}, financial rows {Count}, own actor {OwnActor}",
                before.Scope.DocumentId, receipt.RemovedConfirmationTransactions, actual.ActorId == before.Properties.ActorId);
            return null;
        }
        var scope = before.Scope with { Origin = HistoryContext(before.Scope.Origin, before.Scope.DocumentId) };
        return new(scope, added, added, actual, Revision(after));
    }

    /// <summary>Returns an updated entry only after confirmed replay; unavailable/conflict/cancelled warning leaves the original stack intact.</summary>
    public async Task<DocumentPropertyHistoryEntry?> ReplayAsync(DocumentPropertyHistoryEntry entry, bool forward, CancellationToken token)
    {
        var current = await properties.ReadAsync(entry.Context, entry.DocumentId, token).ConfigureAwait(false);
        if (current is null || current.AllowedFields != DocumentPropertyFields.All ||
            !current.HasSameRevision(entry.Expected with { AllowedFields = current.AllowedFields })) return null;
        var target = forward ? entry.After : entry.Before;
        var review = await properties.ReviewAsync(entry.Context, current, Draft(target), token).ConfigureAwait(false);
        if (review is null || !review.Validation.IsValid) return null;
        ImmutableArray<DocumentPropertyIssue> accepted = [];
        if (!review.Validation.Confirmations.IsEmpty)
        {
            if (confirmation is null || await confirmation.ConfirmAsync(review, token).ConfigureAwait(false) is not { } choices) return null;
            accepted = choices;
        }
        token.ThrowIfCancellationRequested();
        var receipt = await properties.SaveAsync(review, accepted, token).ConfigureAwait(false);
        return receipt.Outcome is DocumentPropertyWriteOutcome.Saved or DocumentPropertyWriteOutcome.Unchanged && receipt.Snapshot is { } next
            ? entry with { Expected = next } : null;
    }

    /// <summary>Restores/removes one own signature using current server rights, geometry and fresh actual IDs/dates.</summary>
    public async Task<DocumentSignatureHistoryEntry?> ReplayAsync(DocumentSignatureHistoryEntry entry, bool forward, CancellationToken token)
    {
        var current = await signatures.ReadAsync(entry.Scope, token).ConfigureAwait(false);
        if (current is null || current.Properties.ActorId != entry.Signature.ActorId ||
            current.Properties.AllowedFields != DocumentPropertyFields.All ||
            !current.Properties.HasSameRevision(entry.Expected.Properties with { AllowedFields = current.Properties.AllowedFields }) ||
            Hash(current.ContentRevision) != entry.Expected.ContentHash || Hash(current.FinancialRevision) != entry.Expected.FinancialHash) return null;
        bool desiredPresence = forward ? entry.WasAdded : !entry.WasAdded;
        if (entry.Present == desiredPresence) throw new InvalidOperationException("Signature history direction invariant.");
        DocumentSignatureReceipt receipt;
        if (desiredPresence)
        {
            var intent = Intent(entry.Signature);
            if (!DocumentSignatureRules.CanAdd(current, intent)) return null;
            token.ThrowIfCancellationRequested();
            if (intent.Kind is DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal)
            {
                if (stamps is null) throw new DocumentContentException("Восстановление штампов требует подключённого защищённого редактора штампов.");
                var restored = await stamps.RestoreAsync(current, entry.Signature, token).ConfigureAwait(false);
                if (restored.Outcome == DocumentStampCommitOutcome.Unknown) throw new DocumentSignatureException("StampHistory", true);
                if (restored.Outcome != DocumentStampCommitOutcome.Committed) return null;
                receipt = restored.Receipt ?? throw new DocumentSignatureException("StampHistoryReceipt", true);
            }
            else receipt = await signatures.AddAsync(current, intent, token).ConfigureAwait(false);
        }
        else
        {
            if (!DocumentSignatureRules.CanRemove(current, entry.Signature.Id, false)) return null;
            token.ThrowIfCancellationRequested(); receipt = await signatures.RemoveAsync(current, entry.Signature.Id, false, token).ConfigureAwait(false);
        }
        return receipt.Outcome == DocumentSignatureOutcome.Committed && receipt.Snapshot is { } next && receipt.Signature is { } actual
            ? entry with { Present = desiredPresence, Signature = actual, Expected = Revision(next) } : null;
    }

    /// <summary>Retains physical Work/Shared grants; catalog/query constraints are navigation, not history authorization grants.</summary>
    private static DocumentReadContext HistoryContext(DocumentReadContext context, int documentId) => context switch
    {
        WorkDocumentContext or SharedDocumentContext => context,
        CatalogDocumentContext or SearchResultsContext => new DocumentNodeContext(documentId),
        DocumentNodeContext => new DocumentNodeContext(documentId),
        _ => throw new ArgumentException("Unsupported history origin.", nameof(context))
    };
    private static DocumentPropertyDraft Draft(DocumentPropertySnapshot snapshot)
    {
        var retained = snapshot.Persons.Where(x => x.Position != 0 || x.SignatureProtected).Select(x => x.PersonId).ToHashSet();
        return new(snapshot.Values, snapshot.Values.Name.Length > 0, snapshot.Values.Number.Length == 0,
            snapshot.Persons.Where(x => x.Position == 0 && !retained.Contains(x.PersonId)).Select(x => x.PersonId).Distinct().Order().ToImmutableArray());
    }
    private static DocumentSignatureIntent Intent(DocumentPropertySignature row)
    {
        var kind = (DocumentSignatureKind)row.Kind;
        var geometry = kind is DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal
            ? new DocumentSignatureGeometry(row.StampId, row.Page ?? 0, row.X ?? 0, row.Y ?? 0, row.Zoom ?? 0, row.Rotation ?? 0) : null;
        return new(kind, row.EmployeeForId, false, false, geometry);
    }
    private static DocumentSignatureHistoryRevision Revision(DocumentSignatureSnapshot value) => new(value.Properties, Hash(value.ContentRevision), Hash(value.FinancialRevision));
    // Provider tokens are SQL nvarchar; fingerprint their exact UTF-16 bytes, never a normalized/display copy.
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(value)));
}
