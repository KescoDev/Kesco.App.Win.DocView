namespace DocView.Domain;

/// <summary>Категория сохранённого содержимого архивного поиска, независимая от доступности локального файла и отрисовки.</summary>
public enum DocumentContentKind
{
    /// <summary>Структурированные данные электронной формы документа.</summary>
    ElectronicForm,
    /// <summary>Любая связанная запись изображения документа, включая неосновные изображения.</summary>
    Image
}

/// <summary>Наличие или отсутствие разрешённого содержимого документа по прежним поисковым представлениям.</summary>
/// <remarks>Does not classify completion, inspect disk files, repair broken documents or suppress integrity errors.
/// Used by XML found searches; providers evaluate their authorized content records within the found transaction.</remarks>
public sealed class DocumentContentCriterion : DocumentCriterion
{
    /// <summary>Категория содержимого для проверки наличия.</summary>
    public DocumentContentKind Kind { get; }
    /// <summary>True требует хотя бы одну запись, false — отсутствие записей.</summary>
    public bool Exists { get; }
    /// <summary>Фиксирует одно явное независимое от БД условие наличия.</summary>
    public DocumentContentCriterion(DocumentContentKind kind, bool exists)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Kind = kind; Exists = exists;
    }
}
