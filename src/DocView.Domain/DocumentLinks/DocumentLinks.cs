using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Immutable card authority for a link operation; changing the active card never changes an in-flight action.</summary>
public sealed record DocumentLinkScope(DocumentReadContext Origin, int DocumentId);

/// <summary>One explicit picker choice and direction; field links always refer to the resulting child document.</summary>
public sealed record DocumentLinkProposal(DocumentLinkScope Root, DocumentLinkScope Target, CatalogLinkDirection Direction, int? FieldId = null)
{
    /// <summary>The basis endpoint derived from the captured direction, never from a displayed caption.</summary>
    public int ParentId => Direction == CatalogLinkDirection.Bases ? Target.DocumentId : Root.DocumentId;
    /// <summary>The derived endpoint, whose form owns any selected field.</summary>
    public int ChildId => Direction == CatalogLinkDirection.Bases ? Root.DocumentId : Target.DocumentId;
}

/// <summary>Safe cycle/duplicate outcome; no hidden path identities or document metadata are exposed.</summary>
public enum DocumentLinkCheck
{
    /// <summary>No graph obstruction was observed; cardinality is still decided by the original server procedure at write.</summary>
    Available,
    /// <summary>A direct relation already exists under the original field-aware duplicate rule.</summary>
    Duplicate,
    /// <summary>A direct relation in the opposite direction already exists.</summary>
    Reverse,
    /// <summary>A reverse path would create a cycle.</summary>
    Cycle,
    /// <summary>The captured endpoint authority is unavailable or read-only.</summary>
    Denied,
    /// <summary>The bounded graph could not be fully checked; this is never permission to insert.</summary>
    TooComplex,
    /// <summary>A document cannot be related to itself.</summary>
    Self,
    /// <summary>Source general-link role chooser forbids a later basis for an earlier derived document.</summary>
    DateOrder
}

/// <summary>Complete persisted relation revision, including both source order fields and server audit.</summary>
public sealed record DocumentLinkRelation(int Id, int ParentId, int ChildId, int? FieldId,
    int ParentOrder, int ChildOrder, int ModifiedBy, DateTime ModifiedAt);

/// <summary>Detached creation review; full endpoint revisions invalidate a previously confirmed picker action.</summary>
public sealed record DocumentLinkReview(DocumentLinkProposal Proposal, DocumentPropertySnapshot Root,
    DocumentPropertySnapshot Target, DocumentLinkCheck Check);

/// <summary>One authorized exact relation and its endpoint baselines, used by delete and order commands.</summary>
public sealed record DocumentLinkSnapshot(DocumentLinkScope Scope, DocumentLinkRelation Relation,
    DocumentPropertySnapshot Root, DocumentPropertySnapshot Target)
{
    /// <summary>Captured popup field/type group; null denotes the ungrouped general-link section.</summary>
    public DocumentLinkNodeKey? Group { get; init; }
    /// <summary>Direction relative to the captured card, not whichever tree happens to be selected later.</summary>
    public CatalogLinkDirection Direction => Relation.ChildId == Scope.DocumentId ? CatalogLinkDirection.Bases : CatalogLinkDirection.Results;
    /// <summary>Direct related-document authority used for repeat checks; it never grants permission through a hidden root.</summary>
    public DocumentLinkScope TargetScope => new(new DocumentNodeContext(Scope.DocumentId, Direction), Target.DocumentId);
}

/// <summary>Actual relation mutation result; post-trigger receipts distinguish no-op/conflict/denial from commit.</summary>
public enum DocumentLinkOutcome
{
    /// <summary>The action committed with its actual relation changes.</summary>
    Committed,
    /// <summary>Expected endpoints or relation revisions changed.</summary>
    Conflict,
    /// <summary>Current authority or server write capability is unavailable.</summary>
    Denied,
    /// <summary>A rechecked graph obstruction prevents creating the relation.</summary>
    Obstructed,
    /// <summary>The requested order exchange changes nothing.</summary>
    Unchanged
}

/// <summary>One actually changed relation; null represents absence before creation or after deletion.</summary>
public sealed record DocumentLinkChange(DocumentLinkRelation? Before, DocumentLinkRelation? After);

/// <summary>Bounded confirmed changes; incidental rights/autodate updates remain owned by original server rules.</summary>
public sealed record DocumentLinkReceipt(DocumentLinkOutcome Outcome, ImmutableArray<DocumentLinkChange> Changes,
    DocumentLinkCheck Check = DocumentLinkCheck.Available);

/// <summary>Provider-neutral input rules shared by Application and the SQL adapter.</summary>
public static class DocumentLinkRules
{
    /// <summary>Preserves LinkTypeDialog's disabled chronological role; unknown/equal dates permit either direction.</summary>
    public static bool CanChooseDirection(DocumentPropertySnapshot root, DocumentPropertySnapshot target, CatalogLinkDirection direction)
    {
        if (direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results)) return false;
        var rootDate = root.PersistedDate; var targetDate = target.PersistedDate;
        return rootDate is null || targetDate is null || (direction == CatalogLinkDirection.Results ? rootDate <= targetDate : targetDate <= rootDate);
    }
    /// <summary>Validates the two captured endpoints and explicit basis/result direction.</summary>
    public static void Validate(DocumentLinkProposal proposal)
    {
        Validate(proposal.Root); Validate(proposal.Target);
        if (proposal.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || proposal.FieldId is <= 0)
            throw new ArgumentException("Invalid relation direction/field.", nameof(proposal));
    }
    /// <summary>Validates a real document and non-null captured authorization context.</summary>
    public static void Validate(DocumentLinkScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(scope.Origin);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scope.DocumentId);
    }
    /// <summary>General popup deletion preserves the source ban on deleting a form-owned field relation.</summary>
    public static bool CanDelete(DocumentLinkSnapshot snapshot) => snapshot.Relation.FieldId is null && CanWrite(snapshot);
    /// <summary>One exchange stays in the same direction/group and cannot use a stale unrelated tree item.</summary>
    public static bool CanSwap(DocumentLinkSnapshot first, DocumentLinkSnapshot second) => first.Scope == second.Scope &&
        first.Relation.Id != second.Relation.Id && first.Direction == second.Direction && first.Group == second.Group &&
        CanWrite(first) && CanWrite(second) && MatchesGroup(first) && MatchesGroup(second);
    /// <summary>Group identity must match persisted field/type facts; a stale group cannot reorder unrelated rows.</summary>
    public static bool MatchesGroup(DocumentLinkSnapshot snapshot) => snapshot.Group switch
    {
        null => snapshot.Relation.FieldId is null,
        { Kind: DocumentLinkNodeKind.Field, Id: > 0 } field => snapshot.Relation.FieldId == field.Id,
        { Kind: DocumentLinkNodeKind.Type, Id: > 0 } type => snapshot.Relation.FieldId is null && snapshot.Target.Values.TypeId == type.Id,
        _ => false
    };
    /// <summary>Both explicit origins must permit mutations; visibility alone does not upgrade a read-only shared folder.</summary>
    public static bool CanWrite(DocumentLinkSnapshot snapshot) => snapshot.Root.AllowedFields == DocumentPropertyFields.All &&
        snapshot.Target.AllowedFields == DocumentPropertyFields.All;
}
