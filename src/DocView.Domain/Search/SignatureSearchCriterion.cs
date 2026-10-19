namespace DocView.Domain;

/// <summary>Прежний поисковый смысл записи подписи или штампа, отдельный от классификации завершения содержимого.</summary>
public enum SignatureSearchKind
{
    /// <summary>Любой тип подписи, включая штампы и ограничивающие отметки, как в поиске подписей формы.</summary>
    Any,
    /// <summary>Любой тип, кроме ограничивающей отметки 101.</summary>
    ExceptRestriction,
    /// <summary>Подпись завершения типа 1 на уровне документа.</summary>
    Completion,
    /// <summary>Аннулирование изображения типа 2, при необходимости совместно с завершением документа.</summary>
    Annulment,
    /// <summary>Запись типа 100, фильтруемая по идентификатору штампа, а не автору.</summary>
    Stamp,
    /// <summary>Ограничивающая отметка типа 101, фильтруемая только по фактическому автору.</summary>
    Restriction,
    /// <summary>Прежнее независимое отрицательное правило аннулирования с необязательной подстановкой формы.</summary>
    NotAnnulled,
    /// <summary>Хотя бы одно разрешённое изображение без собственной отметки типа 101.</summary>
    UnrestrictedImage
}

/// <summary>Область ссылок изображений, принимаемая общим условием подписи.</summary>
public enum SignatureSearchScope
{
    /// <summary>Подписи и документов, и изображений.</summary>
    Any,
    /// <summary>Только ссылки изображений, отличные от null.</summary>
    Image,
    /// <summary>Только ссылки изображений со значением null.</summary>
    Document
}

/// <summary>Ограниченное условие подписи с сохранением авторства, замещения, идентичности штампа и прежних правил «каждый» и «любой».</summary>
/// <remarks>Application search passes this to its neutral persistence port. Most employee AND searches allow
/// different signatures; completion/annulment groups require all selected authors on one signature row.
/// Negative list searches negate the positive aggregate, preserving legacy inverted list conjunction.
/// Integrity violations remain visible and are reported independently by the found-set workflow.</remarks>
public sealed class SignatureSearchCriterion : DocumentCriterion
{
    /// <summary>Предметный выбор записей либо независимое отрицательное правило.</summary>
    public SignatureSearchKind Kind { get; }
    /// <summary>Область ссылок изображения или документа для общего поиска подписей.</summary>
    public SignatureSearchScope Scope { get; }
    /// <summary>True требует совпадающую совокупность, false отрицает её.</summary>
    public bool Exists { get; }
    /// <summary>Необязательные идентификаторы сотрудников или штампов, скопированные без дубликатов.</summary>
    public IReadOnlyList<int> Ids { get; }
    /// <summary>Требовать каждый выбранный идентификатор, а не любой.</summary>
    public bool RequireAll { get; }
    /// <summary>Необязательная дата подписи; отсутствие условия отличается от поиска отсутствующей даты.</summary>
    public DocumentDateCriterion? Date { get; }
    /// <summary>Сохраняет прежнюю предпосылку указателя основного изображения Image.NoSign.</summary>
    public bool RequireMainImage { get; }
    /// <summary>Включает прежнюю ветвь завершения электронной формы в поиск аннулированного и неаннулированного.</summary>
    public bool IncludeFormCompletion { get; }
    /// <summary>Все выбранные исполнители должны совпасть в одной строке фактического или представленного автора, а не в отдельных подписях.</summary>
    public bool OneSignature { get; }

    /// <summary>Фиксирует неизменный ограниченный ввод без SQL, WPF и системных ресурсов подписи.</summary>
    public SignatureSearchCriterion(SignatureSearchKind kind, SignatureSearchScope scope = SignatureSearchScope.Any,
        bool exists = true, IReadOnlyList<int>? ids = null, bool requireAll = false, DocumentDateCriterion? date = null,
        bool requireMainImage = false, bool includeFormCompletion = false, bool oneSignature = false)
    {
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (kind is SignatureSearchKind.NotAnnulled or SignatureSearchKind.UnrestrictedImage &&
            (!exists || ids is { Count: > 0 } || date is not null)) throw new ArgumentException("Independent signature rule has no list/date negation.");
        Kind = kind; Scope = scope; Exists = exists;
        Ids = ids is { Count: > 0 } ? new DocumentIdsCriterion(ids).Ids : Array.Empty<int>();
        RequireAll = requireAll; Date = date; RequireMainImage = requireMainImage;
        IncludeFormCompletion = includeFormCompletion; OneSignature = oneSignature;
    }
}
