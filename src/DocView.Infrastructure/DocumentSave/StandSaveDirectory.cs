using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Явные сведения типов имитатора, независимые от реальных справочников SQL и интеграции электронных форм.</summary>
public sealed record StandSaveType(int TypeId, bool HasCustomName, bool CountryConfirmationRequired, ImmutableArray<int> PrintedFormIds)
{
    /// <summary>Явное тестовое значение перехода к реквизитам; null сохраняет существующую защиту пользователя.</summary>
    public bool? DefaultProtection { get; init; }
}

/// <summary>Неизменные текущие тестовые полномочия проверки отдельного сохранения; числовые идентификаторы реальных полномочий не дают.</summary>
/// <remarks>The fixture controller may replace the whole snapshot to simulate revocation/directory changes.
/// The save owner rechecks it before publication. Persons preserve creation's any-visible semantics; storage IDs
/// describe paper locations, not file paths. No credentials, server URLs or document bodies belong here.</remarks>
public sealed record StandSaveDirectory(bool ActorEnabled, ImmutableArray<StandSaveType> Types,
    ImmutableArray<int> VisiblePersonIds, ImmutableArray<int> OriginalStorageIds)
{
    /// <summary>Явное тестовое авторство новых заметок; null означает отсутствие подтверждённого автора стенда.</summary>
    public string? AnnotationAuthorName { get; init; }
    /// <summary>Отклоняет неполные и чрезмерные тестовые данные до участия в допуске.</summary>
    public void Validate()
    {
        if (AnnotationAuthorName is { } label && (string.IsNullOrWhiteSpace(label) ||
                label.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || label.Contains('\0')) ||
            Types.IsDefault || Types.Length > 4096 || Types.Any(x => x is null || x.TypeId <= 0 || x.PrintedFormIds.IsDefault ||
            x.PrintedFormIds.Length > 1024 || x.PrintedFormIds.Any(id => id <= 0) || x.PrintedFormIds.Distinct().Count() != x.PrintedFormIds.Length) ||
            Types.Select(x => x.TypeId).Distinct().Count() != Types.Length ||
            Types.SelectMany(x => x.PrintedFormIds).Distinct().Count() != Types.Sum(x => x.PrintedFormIds.Length) ||
            VisiblePersonIds.IsDefault || VisiblePersonIds.Length > 8192 ||
            VisiblePersonIds.Any(id => id <= 0) || VisiblePersonIds.Distinct().Count() != VisiblePersonIds.Length ||
            OriginalStorageIds.IsDefault || OriginalStorageIds.Length > 4096 || OriginalStorageIds.Any(id => id <= 0) ||
            OriginalStorageIds.Distinct().Count() != OriginalStorageIds.Length) throw new ArgumentException("Invalid standalone directory fixtures.");
    }
    /// <summary>Предотвращает случайное раскрытие выбора справочников при форматировании записей.</summary>
    public override string ToString() => nameof(StandSaveDirectory);
}

/// <summary>Явные контрольные точки ошибок имитатора после публикации; ошибки не разрешают повтор.</summary>
public enum StandSaveFaultPoint
{
    /// <summary>Фактически выделенные закрытые идентификаторы и зафиксированное намерение устойчиво сохранены.</summary>
    CatalogReserved,
    /// <summary>Неизменный окончательный файл защищён; указатель каталога ещё не опубликован.</summary>
    FilePublished,
    /// <summary>Указатели документа, изображения и основного изображения устойчиво сохранены до ответа отправки.</summary>
    CatalogPublished,
    /// <summary>Точное подтверждение группы лиц устойчиво сохранено.</summary>
    PersonsPublished,
    /// <summary>Точное подтверждение всей группы прямых связей устойчиво сохранено.</summary>
    LinksPublished,
    /// <summary>Точные зарегистрированная связь факса и изображения и подтверждение обязательной группы устойчиво сохранены.</summary>
    FaxPublished,
    /// <summary>Данные удаления проверены до атомарной публикации закрытых метаданных и подтверждения.</summary>
    ImageDeleteBeforePublish,
    /// <summary>Удалённые метаданные и историческое подтверждение устойчиво сохранены до получения результата вызывающей стороной.</summary>
    ImageDeleteAfterPublish,
    /// <summary>Идентификатор и проверка явного продолжения устойчиво сохранены; ни одна недостающая обязательная группа ещё не выполнялась.</summary>
    CompletionAttemptRecorded
}
