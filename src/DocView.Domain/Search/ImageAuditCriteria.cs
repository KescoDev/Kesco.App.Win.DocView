namespace DocView.Domain;

/// <summary>Зарегистрированные роли исполнителей одного сохранённого изображения, а не авторы подписей документа.</summary>
public enum ImageActorRole
{
    /// <summary>Сотрудник, поместивший изображение в архив.</summary>
    Creator,
    /// <summary>Сотрудник, последним изменивший изображение.</summary>
    Editor,
    /// <summary>Сотрудник, последним изменивший назначение хранения изображения.</summary>
    StorageEditor
}
/// <summary>Зарегистрированные даты жизненного цикла изображения; календарные границы следуют прежнему контракту поиска дат.</summary>
public enum ImageDateRole
{
    /// <summary>Зарегистрированная дата архивирования.</summary>
    Archived,
    /// <summary>Зарегистрированное последнее изменение изображения.</summary>
    Modified,
    /// <summary>Зарегистрированное последнее изменение назначения хранения.</summary>
    StorageModified
}

/// <summary>Совпадает с любым явным исполнителем зарегистрированной роли изображения; прежние списки исполнителей изображений всегда используют OR.</summary>
/// <remarks>Participates in the same-image metadata group with dates, measurements, format and positive storage.</remarks>
public sealed class ImageActorCriterion : DocumentCriterion
{
    /// <summary>Фильтруемая зарегистрированная роль.</summary>
    public ImageActorRole Role { get; }
    /// <summary>Неизменные явные идентификаторы исполнителей.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Фиксирует непустые идентификаторы; пустой необязательный XML исполнителя хранения трактуется разбором как наличие изображения.</summary>
    public ImageActorCriterion(ImageActorRole role,IReadOnlyList<int> employees)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        Role=role; Employees=new DocumentIdsCriterion(employees).Ids;
    }
}

/// <summary>Фильтрует дату жизненного цикла изображения с включительной нижней и исключительной верхней границей следующего дня.</summary>
public sealed class ImageDateCriterion : DocumentCriterion
{
    /// <summary>Фильтруемая роль даты.</summary>
    public ImageDateRole Role { get; }
    /// <summary>Зафиксированные календарные границы; оба null означают отсутствие зарегистрированной даты.</summary>
    public DocumentDateCriterion Bounds { get; }
    /// <summary>Сохраняет проверенные календарные границы без зависимостей от интерфейса и поставщика.</summary>
    public ImageDateCriterion(ImageDateRole role,DocumentDateCriterion bounds)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        ArgumentNullException.ThrowIfNull(bounds); Role=role; Bounds=bounds;
    }
}
