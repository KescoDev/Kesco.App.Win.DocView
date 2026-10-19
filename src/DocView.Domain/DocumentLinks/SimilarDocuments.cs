using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Исходные кнопки SimilarDocs ужесточают настроенное сопоставление типа; объединение не выполняют.</summary>
public enum SimilarDocumentMode
{
    /// <summary>Использовать исходные правила похожести типа.</summary>
    TypeDefault,
    /// <summary>Запросить исходное сравнение лица и даты с сохранением правил подмножества и надмножества.</summary>
    PersonsAndDate,
    /// <summary>Запросить сравнение даты без исходного условия лица, если тип разрешает.</summary>
    Date
}

/// <summary>Отделённый поиск похожих документов существующего разрешённого редактора свойств; номер остаётся исходным вводом Unicode.</summary>
/// <remarks>No-number/date/person/type values come from one review candidate. B13 new-file creation has a separate
/// draft authority and must not invent an existing document/read origin merely to reuse this contract.</remarks>
public sealed record SimilarDocumentQuery(DocumentReadContext Origin, int CurrentDocumentId, int TypeId, string Number,
    DateOnly? Date, ImmutableArray<int> PersonIds, SimilarDocumentMode Mode = SimilarDocumentMode.TypeDefault);

/// <summary>Только видимое совпадение; отсутствие скрытых записей является намеренным ограничением видимости, а не утверждением о глобальной уникальности.</summary>
public sealed record SimilarDocument(int DocumentId, int TypeId, string Name, string TypeName, string Number,
    DateOnly? Date, string Description, bool HasElectronicData);

/// <summary>Одна ограниченная разрешённая страница; скрытые идентификаторы, количества и исходные строки процедуры не попадают в представление.</summary>
public sealed record SimilarDocumentPage(ImmutableArray<SimilarDocument> Items, bool HasMore);
