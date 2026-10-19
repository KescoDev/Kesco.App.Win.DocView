namespace DocView.Domain;

/// <summary>Разрешённые общие поля DocGrid; поставщики преобразуют идентификаторы в собственные выражения.</summary>
public enum DocumentSortField
{
    /// <summary>Архивный идентификатор документа, независимый от принадлежности Work.</summary>
    DocumentId,
    /// <summary>Отображаемый заголовок, включая исходную подстановку типа.</summary>
    Title,
    /// <summary>Локализованное название типа документа.</summary>
    TypeName,
    /// <summary>Исходный номер документа без поисковой нормализации.</summary>
    Number,
    /// <summary>Предметная дата документа с допустимым null.</summary>
    DocumentDate,
    /// <summary>Время последнего сообщения Work с допустимым null; вне Work отсутствует.</summary>
    MessageAt,
    /// <summary>Наблюдаемое прочтение, а не полномочие доступа.</summary>
    IsRead,
    /// <summary>Отображаемые бухгалтерские отметки в области зафиксированной организации.</summary>
    AccountingMarks,
    /// <summary>Отображаемые описательные метаданные.</summary>
    Description
}

/// <summary>Один приоритетный ключ сортировки. Ascending=false означает убывание, как при первом прежнем щелчке заголовка.</summary>
public sealed record DocumentSortTerm(DocumentSortField Field, bool Ascending);

/// <summary>Неизменная ограниченная сортировка всего разрешённого списка до разбиения на страницы.</summary>
/// <remarks>Used by workspace controllers and document providers. No SQL/text fragments cross this contract.
/// Empty means the source's default. Providers append their stable row identity; see DIV-053.</remarks>
public sealed class DocumentSort : IEquatable<DocumentSort>
{
    /// <summary>Исходная сортировка по умолчанию без выбранных пользователем полей.</summary>
    public static DocumentSort Default { get; } = new([]);
    /// <summary>Порядок приоритетов только для чтения, начиная с первого ключа.</summary>
    public IReadOnlyList<DocumentSortTerm> Terms { get; }
    /// <summary>Копирует не более пяти уникальных определённых полей; неверные профили не превращаются в SQL.</summary>
    public DocumentSort(IEnumerable<DocumentSortTerm> terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var values = terms.Take(6).ToArray();
        if (values.Length > 5 || values.Any(x => x is null || !Enum.IsDefined(x.Field)) ||
            values.Select(x => x.Field).Distinct().Count() != values.Length)
            throw new ArgumentException("Invalid document ordering.", nameof(terms));
        Terms = Array.AsReadOnly(values);
    }
    /// <summary>Сохраняет прежние правила SelectDataGrid: сначала DESC, переключение основного ключа, повышение дополнительного и предел пяти ключей.</summary>
    public DocumentSort Click(DocumentSortField field)
    {
        if (!Enum.IsDefined(field)) throw new ArgumentOutOfRangeException(nameof(field));
        var previous = Terms.FirstOrDefault(x => x.Field == field);
        bool ascending = previous is not null && (Terms[0].Field == field ? !previous.Ascending : previous.Ascending);
        return new(new[] { new DocumentSortTerm(field, ascending) }.Concat(Terms.Where(x => x.Field != field)).Take(5));
    }
    /// <inheritdoc />
    public bool Equals(DocumentSort? other) => other is not null && Terms.SequenceEqual(other.Terms);
    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is DocumentSort other && Equals(other);
    /// <inheritdoc />
    public override int GetHashCode() { var hash = new HashCode(); foreach (var term in Terms) hash.Add(term); return hash.ToHashCode(); }
}
