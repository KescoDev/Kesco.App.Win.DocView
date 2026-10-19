using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Сохраняет прежнюю связь Image.Image: все положительные условия метаданных относятся к одному изображению.</summary>
/// <remarks>Used only by SqlFoundSearchStore inside its existing transaction. Uses SQL2008R2 EXISTS,
/// fixed identifiers and integer parameters; catalog expansion is server-side, with no image-file access.</remarks>
internal static class ImageMetadataSearchSql
{
    /// <summary>Определяет условия группы одного изображения; исключение и распространение остаются условиями документа.</summary>
    internal static bool IsMember(DocumentCriterion criterion) => criterion is ImageRangeCriterion or ImageFormatCriterion or ImageActorCriterion or ImageDateCriterion or ImageStorageCriterion { Excluded: false };

    /// <summary>Формирует непустую замкнутую группу; каждая граница и формат передаются отдельным параметром.</summary>
    internal static string Compile(IReadOnlyList<DocumentCriterion> criteria, IDictionary<string,object?> parameters)
    {
        var conditions = new List<string>();
        for (int i = 0; i < criteria.Count; i++)
        {
            string key = "Image" + i;
            switch (criteria[i])
            {
                case ImageActorCriterion actor:
                    string actorColumn=actor.Role switch { ImageActorRole.Creator=>"Сохранил",ImageActorRole.Editor=>"Изменил",_=>"ИзменилХранилище" };
                    parameters[key]=new System.Xml.Linq.XElement("ids",actor.Employees.Select(id=>new System.Xml.Linq.XElement("id",id))).ToString();
                    conditions.Add($"image.{actorColumn} IN (SELECT n.x.value('.','int') FROM (SELECT CONVERT(xml,@{key}) AS ids) a CROSS APPLY a.ids.nodes('/ids/id') n(x))");
                    break;
                case ImageDateCriterion date:
                    string dateColumn=date.Role switch { ImageDateRole.Archived=>"Сохранено",ImageDateRole.Modified=>"Изменено",_=>"ИзмененоХранилище" };
                    if(date.Bounds.Missing) conditions.Add($"image.{dateColumn} IS NULL");
                    if(date.Bounds.From is {} from){parameters[key+"From"]=from;conditions.Add($"image.{dateColumn}>=@{key}From");}
                    if(date.Bounds.Until is {} until){parameters[key+"Until"]=until;conditions.Add($"image.{dateColumn}<@{key}Until");}
                    break;
                case ImageStorageCriterion storage:
                    conditions.Add(ImageStorageSearchSql.PositiveCondition(storage,key,parameters)); break;
                case ImageRangeCriterion range:
                    string column = range.Measurement == ImageMeasurement.SizeBytes ? "Размер" : "Страниц";
                    if (range.Minimum is { } min) { parameters[key+"Min"] = min; conditions.Add($"image.{column}>=@{key}Min"); }
                    if (range.Maximum is { } max) { parameters[key+"Max"] = max; conditions.Add($"image.{column}<=@{key}Max"); }
                    break;
                case ImageFormatCriterion format:
                    if (format.Selection != StoredImageFormatSelection.Any)
                    {
                        parameters[key] = format.Selection == StoredImageFormatSelection.Tiff ? "TIF" : "PDF";
                        conditions.Add($"image.ТипИзображения=@{key}");
                    }
                    break;
                default: throw new ArgumentException("Unsupported image metadata predicate.", nameof(criteria));
            }
        }
        return "EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента" +
            (conditions.Count == 0 ? "" : " AND " + string.Join(" AND ",conditions)) + ")";
    }
}
