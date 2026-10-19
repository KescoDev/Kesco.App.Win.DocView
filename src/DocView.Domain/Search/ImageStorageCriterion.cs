namespace DocView.Domain;

/// <summary>Ищет разрешённые размещения изображений в хранилище с необязательным включением потомков.</summary>
/// <remarks>Zero means any assigned storage. Exclusion requires an image to exist and no image
/// in the specified storage; it is not satisfied by merely finding a different image elsewhere.
/// Legacy exclusion has no descendant expansion. DIV-022 makes a missing descendant root match nothing.</remarks>
public sealed class ImageStorageCriterion : DocumentCriterion
{
    /// <summary>Идентификатор хранилища либо ноль для прежнего выбора любого хранилища.</summary>
    public int StorageId { get; }
    /// <summary>Раскрыть положительный выбор до поддерева с самим выбранным элементом при выполнении.</summary>
    public bool Descendants { get; }
    /// <summary>Исключить документы с любым изображением в указанном хранилище.</summary>
    public bool Excluded { get; }
    /// <summary>Фиксирует правила размещения без обращения к каталогу и файлам изображений.</summary>
    public ImageStorageCriterion(int storageId, bool descendants = false, bool excluded = false)
    {
        if (storageId < 0) throw new ArgumentOutOfRangeException(nameof(storageId));
        if (excluded && descendants) throw new ArgumentException("Legacy storage exclusion does not expand descendants.", nameof(descendants));
        StorageId = storageId; Descendants = descendants; Excluded = excluded;
    }
}
