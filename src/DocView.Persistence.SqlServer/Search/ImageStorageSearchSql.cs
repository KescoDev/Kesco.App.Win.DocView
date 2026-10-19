using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует выбор хранилища через разрешённые представления изображений и существующий каталог вложенных множеств.</summary>
/// <remarks>Called by the found compiler inside its DataAccess transaction. Values are parameters;
/// SQL2008R2-compatible relational expansion keeps missing roots empty (DIV-022), without client ID lists.
/// Negative selection retains legacy document-wide absence plus existence of at least one image.</remarks>
internal static class ImageStorageSearchSql
{
    /// <summary>Строит одно замкнутое условие без выполнения SQL и изменения схемы и данных каталога.</summary>
    internal static string Compile(ImageStorageCriterion criterion, string key, IDictionary<string,object?> parameters)
    {
        parameters[key] = criterion.StorageId;
        const string source = "FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента";
        if (criterion.Excluded)
        {
            string excluded = criterion.StorageId == 0 ? "image.КодХранилища<>0" : $"image.КодХранилища=@{key}";
            return $"(EXISTS(SELECT 1 {source}) AND NOT EXISTS(SELECT 1 {source} AND {excluded}))";
        }
        return $"EXISTS(SELECT 1 {source} AND {PositiveCondition(criterion, key, parameters)})";
    }

    /// <summary>Формирует положительное размещение для общего условия метаданных одного изображения.</summary>
    internal static string PositiveCondition(ImageStorageCriterion criterion, string key, IDictionary<string,object?> parameters)
    {
        if (criterion.Excluded) throw new ArgumentException("Exclusion applies to the whole document.", nameof(criterion));
        parameters[key] = criterion.StorageId;
        return criterion.StorageId == 0 ? "image.КодХранилища>0" : criterion.Descendants
            ? $"EXISTS(SELECT 1 FROM dbo.Хранилища root INNER JOIN dbo.Хранилища child ON root.L<=child.L AND child.R<=root.R WHERE root.КодХранилища=@{key} AND child.КодХранилища=image.КодХранилища)"
            : $"image.КодХранилища=@{key}";
    }
}
