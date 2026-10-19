namespace DocView.Domain;

/// <summary>Один выбранный тип документа с необязательным расширением на похожие типы и потомков.</summary>
/// <remarks>Similar types use the legacy catalog relationship, not text similarity. Both flags may be combined.
/// Catalog resolution belongs to the provider; this value neither snapshots IDs nor grants document access.</remarks>
public sealed record DocumentTypeSelection
{
    /// <summary>Положительный идентификатор каталога типов документов.</summary>
    public int TypeId { get; }
    /// <summary>Определить похожие типы каталога до раскрытия потомков.</summary>
    public bool Similar { get; }
    /// <summary>Включить каждый определённый тип и его потомков.</summary>
    public bool Descendants { get; }
    /// <summary>Фиксирует явный выбор независимо от интерфейса и синтаксиса поставщика.</summary>
    public DocumentTypeSelection(int typeId, bool similar = false, bool descendants = false)
    {
        if (typeId <= 0) throw new ArgumentOutOfRangeException(nameof(typeId));
        TypeId = typeId; Similar = similar; Descendants = descendants;
    }
}

/// <summary>Объединение выбранных типов документов; более узкие дубликаты не отбрасывают более широкие варианты.</summary>
/// <remarks>Used by XML search and future type pickers. Owns immutable selections, deduplicating only exact
/// ID/flag triples. Resolution occurs at execution against the catalog, within the found-set transaction.</remarks>
public sealed class DocumentTypeCriterion : DocumentCriterion
{
    /// <summary>Каждый выбранный вариант входит в объединение независимо от порядка ввода.</summary>
    public IReadOnlyList<DocumentTypeSelection> Selections { get; }
    /// <summary>Ограничивает и фиксирует выбор до асинхронного выполнения.</summary>
    public DocumentTypeCriterion(IReadOnlyList<DocumentTypeSelection> selections)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count is < 1 or > 10000 || selections.Any(s => s is null))
            throw new ArgumentException("Invalid type selections.", nameof(selections));
        Selections = Array.AsReadOnly(selections.Distinct().ToArray());
    }
}
