namespace DocView.Domain;

/// <summary>Stored content category used by archive searches, independent of local file availability or rendering.</summary>
public enum DocumentContentKind
{
    /// <summary>Structured electronic-form data associated with the document.</summary>
    ElectronicForm,
    /// <summary>Any associated document-image record, including non-main images.</summary>
    Image
}

/// <summary>Existence or absence of authorized document content according to legacy search views.</summary>
/// <remarks>Does not classify completion, inspect disk files, repair broken documents or suppress integrity errors.
/// Used by XML found searches; providers evaluate their authorized content records within the found transaction.</remarks>
public sealed class DocumentContentCriterion : DocumentCriterion
{
    /// <summary>Content category whose existence is tested.</summary>
    public DocumentContentKind Kind { get; }
    /// <summary>True requires at least one record; false requires none.</summary>
    public bool Exists { get; }
    /// <summary>Captures one explicit, database-neutral existence predicate.</summary>
    public DocumentContentCriterion(DocumentContentKind kind, bool exists)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Kind = kind; Exists = exists;
    }
}
