using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>B11 relation port; DataAccess retains every connection/transaction and original server rules own side effects.</summary>
public interface IDocumentLinkStore
{
    /// <summary>Uses the provider's original graph contract under captured origins, returning no hidden path metadata.</summary>
    Task<DocumentLinkCheck> CheckAsync(DocumentLinkProposal proposal, CancellationToken token);
    /// <summary>Reads one exact visible relation attached to the authorized source card; unknown IDs yield null.</summary>
    Task<DocumentLinkRelation?> ReadAsync(DocumentLinkScope scope, int linkId, CancellationToken token);
    /// <summary>Rechecks captured revisions and invokes the original procedure with its own effect/transaction boundaries.</summary>
    Task<DocumentLinkReceipt> AddAsync(DocumentLinkReview expected, CancellationToken token);
    /// <summary>Conditionally deletes only the exact general relation through the original writable view.</summary>
    Task<DocumentLinkReceipt> DeleteAsync(DocumentLinkSnapshot expected, CancellationToken token);
    /// <summary>Atomically exchanges the original order field of two exact relations in one captured direction/group.</summary>
    Task<DocumentLinkReceipt> SwapAsync(DocumentLinkSnapshot first, DocumentLinkSnapshot second, CancellationToken token);
}

/// <summary>Safe failure contract; uncertain writes require explicit reload rather than an automatic second mutation.</summary>
public sealed class DocumentLinkException(string operationId, bool mayHaveCommitted)
    : Exception($"Document link operation failed ({operationId}).")
{
    /// <summary>Whether a lost receipt/transport failure requires reconciliation before another write.</summary>
    public bool MayHaveCommitted { get; } = mayHaveCommitted;
}

/// <summary>Application orchestration for source link picker and popup add/delete/order commands.</summary>
/// <remarks>Caller owns returned tasks and serializes a card's commands. Reads/reviews are detached; the provider closes
/// rechecks current facts without promising that separate native observations are atomic. Finite deadline, cancellation, structured safe-ID
/// logging, no UI context, implicit retry, message send or history mutation. Views never implement graph rules.</remarks>
public sealed class DocumentLinkService(IDocumentLinkStore store, DocumentPropertyService properties, ILogger<DocumentLinkService> logger)
{
    /// <summary>Captures both visible endpoint revisions and a safe graph category for explicit confirmation.</summary>
    public Task<DocumentLinkReview?> ReviewAsync(DocumentLinkProposal proposal, CancellationToken token) =>
        Run("Links.Review", proposal.Root, false, async ct =>
        {
            DocumentLinkRules.Validate(proposal);
            var root = await properties.ReadAsync(proposal.Root.Origin, proposal.Root.DocumentId, ct).ConfigureAwait(false);
            var target = await properties.ReadAsync(proposal.Target.Origin, proposal.Target.DocumentId, ct).ConfigureAwait(false);
            if (root is null || target is null) return null;
            var check = proposal.ParentId == proposal.ChildId ? DocumentLinkCheck.Self :
                root.AllowedFields != DocumentPropertyFields.All || target.AllowedFields != DocumentPropertyFields.All ? DocumentLinkCheck.Denied :
                proposal.FieldId is null && !DocumentLinkRules.CanChooseDirection(root, target, proposal.Direction) ? DocumentLinkCheck.DateOrder :
                await store.CheckAsync(proposal, ct).ConfigureAwait(false);
            if (!Enum.IsDefined(check)) throw new InvalidDataException("Invalid link check result.");
            return new DocumentLinkReview(proposal, root, target, check);
        }, token);

    /// <summary>Reads one selected relation and captures endpoint baselines; revoked roots/targets never produce an editable item.</summary>
    public Task<DocumentLinkSnapshot?> ReadAsync(DocumentLinkScope scope, int linkId, CancellationToken token, DocumentLinkNodeKey? group = null) =>
        Run("Links.Read", scope, false, async ct =>
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(linkId);
            var relation = await store.ReadAsync(scope, linkId, ct).ConfigureAwait(false);
            if (relation is null) return null;
            Validate(relation);
            if (relation.Id != linkId || relation.ParentId != scope.DocumentId && relation.ChildId != scope.DocumentId)
                throw new InvalidDataException("Relation belongs to another card.");
            int targetId = relation.ParentId == scope.DocumentId ? relation.ChildId : relation.ParentId;
            var direction = relation.ParentId == scope.DocumentId ? CatalogLinkDirection.Results : CatalogLinkDirection.Bases;
            var root = await properties.ReadAsync(scope.Origin, scope.DocumentId, ct).ConfigureAwait(false);
            var target = await properties.ReadAsync(new DocumentNodeContext(scope.DocumentId, direction), targetId, ct).ConfigureAwait(false);
            if (root is null || target is null) return null;
            var snapshot = new DocumentLinkSnapshot(scope, relation, root, target) { Group = group };
            if (group is not null && !DocumentLinkRules.MatchesGroup(snapshot)) return null;
            return snapshot;
        }, token);

    /// <summary>Writes exactly the confirmed review; changed endpoint state is a conflict, never an implicit overwrite.</summary>
    public Task<DocumentLinkReceipt> AddAsync(DocumentLinkReview expected, CancellationToken token) =>
        Run("Links.Add", expected.Proposal.Root, true, async ct =>
        {
            DocumentLinkRules.Validate(expected.Proposal);
            DocumentPropertyService.Validate(expected.Root, expected.Proposal.Root.DocumentId);
            DocumentPropertyService.Validate(expected.Target, expected.Proposal.Target.DocumentId);
            if (expected.Check != DocumentLinkCheck.Available || expected.Proposal.ParentId == expected.Proposal.ChildId ||
                expected.Root.AllowedFields != DocumentPropertyFields.All || expected.Target.AllowedFields != DocumentPropertyFields.All)
                return Empty(DocumentLinkOutcome.Denied);
            if (expected.Proposal.FieldId is null && !DocumentLinkRules.CanChooseDirection(expected.Root, expected.Target, expected.Proposal.Direction))
                return Empty(DocumentLinkOutcome.Obstructed, DocumentLinkCheck.DateOrder);
            var receipt = await store.AddAsync(expected, ct).ConfigureAwait(false); Validate(receipt);
            if (receipt.Outcome == DocumentLinkOutcome.Committed && (receipt.Changes.Count(x => x.After is not null) != 1 ||
                receipt.Changes.Any(x => (x.After ?? x.Before) is not { } row || row.ParentId != expected.Proposal.ParentId || row.ChildId != expected.Proposal.ChildId) ||
                receipt.Changes.Any(x => x.Before is not null && (expected.Proposal.FieldId is null || x.Before.FieldId is not null))))
                throw new InvalidDataException("Invalid added relation receipt.");
            return receipt;
        }, token);

    /// <summary>Deletes a general link after explicit UI confirmation; server signed-field rules are never bypassed.</summary>
    public Task<DocumentLinkReceipt> DeleteAsync(DocumentLinkSnapshot expected, CancellationToken token) =>
        Run("Links.Delete", expected.Scope, true, async ct =>
        {
            Validate(expected); if (!DocumentLinkRules.CanDelete(expected)) return Empty(DocumentLinkOutcome.Denied);
            var receipt = await store.DeleteAsync(expected, ct).ConfigureAwait(false); Validate(receipt);
            if (receipt.Outcome == DocumentLinkOutcome.Committed && (receipt.Changes.Length != 1 ||
                receipt.Changes[0] != new DocumentLinkChange(expected.Relation, null)))
                throw new InvalidDataException("Invalid deleted relation receipt.");
            return receipt;
        }, token);

    /// <summary>Exchanges the captured pair's order, keeping both endpoint and relation revisions conditional through commit.</summary>
    public Task<DocumentLinkReceipt> SwapAsync(DocumentLinkSnapshot first, DocumentLinkSnapshot second, CancellationToken token) =>
        Run("Links.Swap", first.Scope, true, async ct =>
        {
            Validate(first); Validate(second); if (!DocumentLinkRules.CanSwap(first, second)) return Empty(DocumentLinkOutcome.Denied);
            var receipt = await store.SwapAsync(first, second, ct).ConfigureAwait(false); Validate(receipt);
            if (receipt.Outcome == DocumentLinkOutcome.Committed)
            {
                var baselines = new[] { first.Relation, second.Relation }.ToDictionary(x => x.Id);
                if (receipt.Changes.Length != 2 || receipt.Changes.Select(x => x.Before?.Id).Distinct().Count() != 2 ||
                    receipt.Changes.Any(x => x.Before is null || !baselines.TryGetValue(x.Before.Id, out var before) || before != x.Before ||
                        x.After is not { } after || after.Id != before.Id || after.ParentId != before.ParentId || after.ChildId != before.ChildId || after.FieldId != before.FieldId ||
                        (first.Direction == CatalogLinkDirection.Bases ? after.ParentOrder != (before.Id == first.Relation.Id ? second.Relation.ParentOrder : first.Relation.ParentOrder) || after.ChildOrder != before.ChildOrder :
                            after.ChildOrder != (before.Id == first.Relation.Id ? second.Relation.ChildOrder : first.Relation.ChildOrder) || after.ParentOrder != before.ParentOrder)))
                    throw new InvalidDataException("Invalid reordered relation receipt.");
            }
            return receipt;
        }, token);

    internal static DocumentLinkReceipt Empty(DocumentLinkOutcome outcome, DocumentLinkCheck check = DocumentLinkCheck.Available) => new(outcome, [], check);
    private static void Validate(DocumentLinkRelation row)
    {
        if (row.Id <= 0 || row.ParentId <= 0 || row.ChildId <= 0 || row.ParentId == row.ChildId || row.FieldId is <= 0 || row.ModifiedBy <= 0)
            throw new InvalidDataException("Invalid persisted relation.");
    }
    private static void Validate(DocumentLinkSnapshot value)
    {
        DocumentLinkRules.Validate(value.Scope); Validate(value.Relation);
        if (value.Relation.ParentId != value.Scope.DocumentId && value.Relation.ChildId != value.Scope.DocumentId)
            throw new ArgumentException("Unrelated link baseline.");
        DocumentPropertyService.Validate(value.Root, value.Scope.DocumentId);
        DocumentPropertyService.Validate(value.Target, value.Relation.ParentId == value.Scope.DocumentId ? value.Relation.ChildId : value.Relation.ParentId);
    }
    private static void Validate(DocumentLinkReceipt receipt)
    {
        if (!Enum.IsDefined(receipt.Outcome) || !Enum.IsDefined(receipt.Check) || receipt.Changes.IsDefault || receipt.Changes.Length > 3 ||
            receipt.Outcome == DocumentLinkOutcome.Committed && receipt.Changes.IsEmpty || receipt.Outcome != DocumentLinkOutcome.Committed && !receipt.Changes.IsEmpty ||
            receipt.Outcome == DocumentLinkOutcome.Obstructed && receipt.Check is DocumentLinkCheck.Available or DocumentLinkCheck.Denied)
            throw new InvalidDataException("Invalid relation outcome.");
        foreach (var change in receipt.Changes)
        {
            if (change.Before is null && change.After is null) throw new InvalidDataException("Empty relation change.");
            if (change.Before is not null) Validate(change.Before); if (change.After is not null) Validate(change.After);
        }
    }
    private async Task<T> Run<T>(string operation, DocumentLinkScope target, bool write, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        DocumentLinkRules.Validate(target);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        string id = Guid.NewGuid().ToString("N"), outcome = "Failed"; var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = id,
            ["Operation"] = operation,
            ["DocumentId"] = target.DocumentId,
            ["Provider"] = store.GetType().Name
        });
        logger.LogInformation("Relation operation started");
        try
        {
            linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false);
            if (!write) linked.Token.ThrowIfCancellationRequested();
            outcome = result is DocumentLinkReceipt receipt ? receipt.Outcome.ToString() : result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = write ? "CancelledReconcile" : "Cancelled"; throw; }
        catch (DocumentLinkException error) { outcome = error.MayHaveCommitted ? "Uncertain" : "FailedBeforeCommit"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentLinkException(id, write); }
        catch (Exception error) { logger.LogError(error, "Relation operation failed: {ExceptionType}", error.GetType().Name); throw new DocumentLinkException(id, write); }
        finally { logger.LogInformation("Relation operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
