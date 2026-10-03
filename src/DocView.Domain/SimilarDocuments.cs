using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Source SimilarDocs buttons tighten the type's configured matching rule; they do not execute merges.</summary>
public enum SimilarDocumentMode
{
    /// <summary>Use the type's original similarity policy.</summary>
    TypeDefault,
    /// <summary>Request the source person/date comparison (its subset/superset semantics are preserved).</summary>
    PersonsAndDate,
    /// <summary>Request date comparison without the source person condition where the type allows it.</summary>
    Date
}

/// <summary>Detached similarity lookup for an existing authorized property editor; number remains original Unicode input.</summary>
/// <remarks>No-number/date/person/type values come from one review candidate. B13 new-file creation has a separate
/// draft authority and must not invent an existing document/read origin merely to reuse this contract.</remarks>
public sealed record SimilarDocumentQuery(DocumentReadContext Origin, int CurrentDocumentId, int TypeId, string Number,
    DateOnly? Date, ImmutableArray<int> PersonIds, SimilarDocumentMode Mode = SimilarDocumentMode.TypeDefault);

/// <summary>Visible match only; absence of hidden records is intentional DIV-070 policy, not a claim of global uniqueness.</summary>
public sealed record SimilarDocument(int DocumentId, int TypeId, string Name, string TypeName, string Number,
    DateOnly? Date, string Description, bool HasElectronicData);

/// <summary>One bounded authorized page; no hidden IDs/counts or raw procedure rows enter presentation.</summary>
public sealed record SimilarDocumentPage(ImmutableArray<SimilarDocument> Items, bool HasMore);
