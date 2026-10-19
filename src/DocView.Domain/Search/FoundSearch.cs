namespace DocView.Domain;

/// <summary>Прежние операции над сохранённым множеством найденных документов текущего оператора.</summary>
public enum FoundSearchMode
{
    /// <summary>Заменить прежний результат после успешного нового поиска; замена атомарна.</summary>
    Replace,
    /// <summary>Сохранить только прежние результаты, соответствующие новым критериям.</summary>
    Intersect,
    /// <summary>Добавить совпадающие документы без дублирования существующих результатов.</summary>
    Add
}

/// <summary>Проверенные явные идентификаторы документов поиска без SQL и учётных данных сотрудников.</summary>
/// <remarks>Future criteria have separate typed contracts. A 10000-ID input limit bounds payload memory,
/// not the total size of persisted found results. Inaccessible or absent IDs simply do not match.</remarks>
public sealed class FoundIdSearch
{
    /// <summary>Зафиксированные положительные идентификаторы без дубликатов и без удержания изменяемого набора вызывающей стороны.</summary>
    public IReadOnlyList<int> DocumentIds { get; }
    /// <summary>Запрошенная операция над найденным текущего оператора.</summary>
    public FoundSearchMode Mode { get; }
    /// <summary>Отклоняет неверные типизированные запросы до сохранения любых изменений.</summary>
    public FoundIdSearch(IReadOnlyList<int> documentIds, FoundSearchMode mode)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        if (documentIds.Count is < 1 or > 10000 || documentIds.Any(id => id <= 0)) throw new ArgumentException("Expected 1–10000 positive document IDs.", nameof(documentIds));
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        DocumentIds = Array.AsReadOnly(documentIds.Distinct().ToArray()); Mode = mode;
    }
}

/// <summary>Подтверждённое число результатов одного зафиксированного изменения найденного; содержимое документов не попадает в диагностику.</summary>
/// <param name="Count">Size of the resulting authorized found set.</param>
/// <param name="MissingContentCount">Rows in that set lacking both kinds of content; reported without changing legacy membership.</param>
/// <param name="SignatureWithoutFormCount">Rows with a completion signature but no electronic form; may overlap MissingContentCount.</param>
public sealed record FoundSearchReceipt(int Count, int MissingContentCount = 0, int SignatureWithoutFormCount = 0);

/// <summary>Разрешённая строка метаданных сохранённого найденного; не подразумевает рабочую принадлежность и не отмечает сообщения прочитанными.</summary>
public sealed record FoundDocument(int DocumentId, string Title, string TypeName, string Number, DateTime? DocumentDate)
{
    /// <summary>Описание исходной таблицы с прежним форматированием переводов строки поставщиком.</summary>
    public string Description { get; init; } = "";
    /// <summary>Наблюдаемое прочтение для владельца выбранного узла; не разрешает изменение отметки прочтения.</summary>
    public bool IsRead { get; init; } = true;
    /// <summary>Разрешённый идентификатор основного изображения, перепроверяемый до открытия содержимого.</summary>
    public int? MainImageId { get; init; }
    /// <summary>Бухгалтерские отметки выбранной организации, а не фильтр принадлежности результату.</summary>
    public string AccountingMarks { get; init; } = "";
    /// <summary>Подтверждённое отсутствие и электронной формы, и изображения; не удаляет прежнюю строку результата.</summary>
    /// <remarks>Checked by persistence for an authorized document. False means no reported violation,
    /// not proof of accessible files or a completed business status. Simulators supply this explicitly.</remarks>
    public bool ContentMissing { get; init; }
    /// <summary>Есть подпись завершения электронной формы, хотя сама физическая форма отсутствует.</summary>
    /// <remarks>This diagnosis does not alter legacy search membership or repair signatures.</remarks>
    public bool SignatureWithoutForm { get; init; }
}

/// <summary>Ограниченная страница результатов с одной дополнительной серверной строкой; постоянный порядок источника определяет читатель.</summary>
public sealed record FoundDocumentPage(IReadOnlyList<FoundDocument> Items, bool HasMore);
