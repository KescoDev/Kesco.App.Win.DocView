namespace DocView.Domain;

/// <summary>Legacy set operations on the current operator's persisted found-document list.</summary>
public enum FoundSearchMode
{
    /// <summary>Replace the former result after the new search succeeds; DIV-007 makes replacement atomic.</summary>
    Replace,
    /// <summary>Keep only former results matching the new criteria.</summary>
    Intersect,
    /// <summary>Add matching documents without duplicating existing results.</summary>
    Add
}

/// <summary>Validated explicit document identities for the first B08 search slice; never contains SQL or employee credentials.</summary>
/// <remarks>Future criteria have separate typed contracts. A 10000-ID input limit bounds payload memory,
/// not the total size of persisted found results. Inaccessible or absent IDs simply do not match.</remarks>
public sealed class FoundIdSearch
{
    /// <summary>Captured positive identities, deduplicated without retaining the caller's mutable collection.</summary>
    public IReadOnlyList<int> DocumentIds { get; }
    /// <summary>Requested operation on the current operator's found set.</summary>
    public FoundSearchMode Mode { get; }
    /// <summary>Rejects invalid typed requests before any persistence side effect.</summary>
    public FoundIdSearch(IReadOnlyList<int> documentIds, FoundSearchMode mode)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        if (documentIds.Count is < 1 or > 10000 || documentIds.Any(id => id <= 0)) throw new ArgumentException("Expected 1–10000 positive document IDs.", nameof(documentIds));
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        DocumentIds = Array.AsReadOnly(documentIds.Distinct().ToArray()); Mode = mode;
    }
}

/// <summary>Confirmed result count for one committed found-set mutation; no document contents enter diagnostics.</summary>
/// <param name="Count">Size of the resulting authorized found set.</param>
/// <param name="MissingContentCount">Rows in that set lacking both kinds of content; reported without changing legacy membership.</param>
/// <param name="SignatureWithoutFormCount">Rows with a completion signature but no electronic form; may overlap MissingContentCount.</param>
public sealed record FoundSearchReceipt(int Count, int MissingContentCount = 0, int SignatureWithoutFormCount = 0);

/// <summary>Authorized metadata row in the persisted found list; does not imply work membership or mark messages read.</summary>
public sealed record FoundDocument(int DocumentId, string Title, string TypeName, string Number, DateTime? DocumentDate)
{
    /// <summary>Source-grid description with the provider's legacy newline formatting.</summary>
    public string Description { get; init; } = "";
    /// <summary>Observed read state for the selected node's owner; does not authorize a read-mark mutation.</summary>
    public bool IsRead { get; init; } = true;
    /// <summary>Authorized main-image identity, rechecked before opening its content.</summary>
    public int? MainImageId { get; init; }
    /// <summary>Accounting marks scoped to the chosen organization; not a filter on result membership.</summary>
    public string AccountingMarks { get; init; } = "";
    /// <summary>Positive diagnosis of missing both electronic form and image; does not remove this legacy result row.</summary>
    /// <remarks>Checked by persistence for an authorized document. False means no reported violation,
    /// not proof of accessible files or a completed business status. Simulators supply this explicitly.</remarks>
    public bool ContentMissing { get; init; }
    /// <summary>DIV-014: an electronic-form completion signature exists although the physical form is absent.</summary>
    /// <remarks>This diagnosis does not alter legacy search membership or repair signatures.</remarks>
    public bool SignatureWithoutForm { get; init; }
}

/// <summary>Bounded result page with one server-side look-ahead row; the reader defines its stable source order.</summary>
public sealed record FoundDocumentPage(IReadOnlyList<FoundDocument> Items, bool HasMore);
