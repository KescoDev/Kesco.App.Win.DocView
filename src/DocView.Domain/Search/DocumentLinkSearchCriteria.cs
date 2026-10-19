namespace DocView.Domain;

/// <summary>Ищет основания и результаты выбранного документа напрямую или по всем разрешённым уровням связей.</summary>
public sealed class DocumentRelationCriterion : DocumentCriterion
{
    /// <summary>Положительный идентификатор выбранного документа из прежнего атрибута ID.</summary>
    public int DocumentId { get; }
    /// <summary>Результаты могут быть основаниями выбранного документа.</summary>
    public bool Bases { get; }
    /// <summary>Использовать все предшествующие основания, а не только прямые.</summary>
    public bool AllBases { get; }
    /// <summary>Результаты могут происходить от выбранного документа.</summary>
    public bool Results { get; }
    /// <summary>Использовать все последующие результаты, а не только прямые.</summary>
    public bool AllResults { get; }
    /// <summary>Фиксирует хотя бы одно включённое направление; два направления объединяются через OR.</summary>
    public DocumentRelationCriterion(int documentId, bool bases = true, bool allBases = false,
        bool results = true, bool allResults = false)
    {
        if (documentId <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        if (!bases && !results) throw new ArgumentException("A relation direction must be enabled.");
        DocumentId = documentId; Bases = bases; AllBases = allBases; Results = results; AllResults = allResults;
    }
}

/// <summary>Наличие или отсутствие разрешённого основания или результата с типом из явно выбранного объединения.</summary>
/// <remarks>DIV-025 distinguishes an initially empty selector (any linked type) from missing catalog selections (empty set).</remarks>
public sealed class LinkedDocumentTypeCriterion : DocumentCriterion
{
    /// <summary>True фильтрует документы-основания, false — результирующие документы.</summary>
    public bool Basis { get; }
    /// <summary>True требует разрешённый связанный документ; false применяет точное отрицательное условие.</summary>
    public bool Exists { get; }
    /// <summary>Null означает любой связанный тип; зафиксированный выбор определяется при выполнении.</summary>
    public DocumentTypeCriterion? Types { get; }
    /// <summary>Фиксирует направление и необязательное неизменное объединение выбранных типов.</summary>
    public LinkedDocumentTypeCriterion(bool basis, bool exists, DocumentTypeCriterion? types = null)
    { Basis = basis; Exists = exists; Types = types; }
}
